using QBDL.Web.Models;

namespace QBDL.Web.Services;

/// <summary>
/// Bibliothèque de chaque compte : les albums et playlists dont il a obtenu des pistes, quel que soit
/// le chemin (album, piste seule, discographie, label, favoris, playlist). Séparée de la file :
/// « Effacer les terminés », le retrait d'un élément et la limite des éléments terminés n'y touchent
/// pas. Tirée des téléchargements seuls, jamais du disque : un fichier effacé depuis reste compté,
/// un fichier posé à la main ne l'est pas.
/// </summary>
public sealed class LibraryService
{
    // Enregistrement par rafales, comme la file : un album de vingt pistes ne réécrit pas le fichier
    // vingt fois.
    private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(2);

    private readonly LibraryStore _store;
    private readonly UserStore _users;
    private readonly ILogger<LibraryService> _logger;
    private readonly CancellationTokenSource _appCts = new();

    private sealed class Shelf
    {
        public Shelf(DateTime importedAt) => ImportedAt = importedAt;

        /// <summary>Reprise de la file, ou création de la bibliothèque : les pistes seules de la file
        /// terminées avant cette date restent lues dans la file (voir DownloadService.DoneTracksOf).</summary>
        public DateTime ImportedAt { get; }

        // Insensible à la casse, comme l'était la recherche dans la file : l'identifiant d'un album
        // repris vient de son adresse, celui d'un album téléchargé, de l'API.
        public Dictionary<string, LibraryEntry> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, Shelf> _shelves = new(StringComparer.Ordinal);

    // Comptes dont la bibliothèque a changé depuis le dernier enregistrement. Sous _gate.
    private readonly HashSet<string> _dirty = new(StringComparer.Ordinal);
    private int _saveScheduled;
    // Sérialise instantané et écriture, comme pour la file. Toujours pris avant _gate.
    private readonly object _saveGate = new();

    /// <summary>Bibliothèque d'un compte modifiée. Levé hors verrou, depuis les workers de
    /// téléchargement : les pages repassent sur leur circuit (InvokeAsync).</summary>
    public event Action<string>? Changed;

    public LibraryService(LibraryStore store, UserStore users, IHostApplicationLifetime lifetime, ILogger<LibraryService> logger)
    {
        _store = store;
        _users = users;
        _logger = logger;
        lifetime.ApplicationStopping.Register(() =>
        {
            try { _appCts.Cancel(); } catch { }
            Save();
        });
    }

    // ─── Démarrage ───

    /// <summary>
    /// Bibliothèque de chaque compte existant, appelée une fois au démarrage, après la restauration
    /// de la file (DownloadService). Un compte sans fichier la reprend de sa file, une seule fois :
    /// le fichier est écrit aussitôt, même vide, pour qu'une bibliothèque vidée à la main ne relance
    /// pas la reprise.
    /// </summary>
    public void Restore(IEnumerable<string> ownerIds, Func<string, IReadOnlyList<QueueItem>> queueOf)
    {
        foreach (var owner in ownerIds)
        {
            var file = _store.Load(owner);
            var shelf = new Shelf(file.ImportedAt);
            foreach (var entry in file.Entries) shelf.Entries[entry.Key] = entry;

            if (!file.Exists)
            {
                var imported = ImportFromQueue(queueOf(owner));
                foreach (var entry in imported) shelf.Entries[entry.Key] = entry;
                _store.Write(owner, shelf.ImportedAt, shelf.Entries.Values.Select(LibraryFileEntry.From).ToList());
                _logger.LogInformation("Library created for account {Owner}: {Count} album(s) taken from the queue",
                    owner, imported.Count);
            }

            lock (_gate)
            {
                // Par sûreté : les files ne repartent qu'après cette restauration, mais une piste
                // obtenue avant elle serait réunie à l'entrée lue, pas écrasée par elle.
                if (_shelves.TryGetValue(owner, out var early))
                {
                    foreach (var e in early.Entries.Values)
                        shelf.Entries[e.Key] = shelf.Entries.TryGetValue(e.Key, out var read) ? Merge(read, e) : e;
                    _dirty.Add(owner);
                }
                _shelves[owner] = shelf;
            }
        }
        lock (_gate) if (_dirty.Count > 0) ScheduleSave();
    }

    private static LibraryEntry Merge(LibraryEntry read, LibraryEntry recent) => (recent with
    {
        TrackIds = read.TrackIds.Union(recent.TrackIds).ToList(),
        AllTracks = read.AllTracks || recent.AllTracks,
        TrackTotal = recent.TrackTotal > 0 ? recent.TrackTotal : read.TrackTotal,
        FirstAt = read.FirstAt < recent.FirstAt ? read.FirstAt : recent.FirstAt
    }).WithSearchText();

    /// <summary>
    /// Albums de la file qui ont obtenu des pistes. Un album entier terminé avant que la file ne
    /// retienne ses pistes (DoneTrackIds null) compte comme complet. Le total n'est connu que pour une
    /// sélection (« 3 pistes sur 12 ») : pour un album entier, il se remplit à l'ouverture dans la
    /// bibliothèque ou au prochain téléchargement. Les pistes seules ne sont pas reprises : la file
    /// ne connaît pas leur album. Les playlists non plus : la file ne retient pas leurs pistes.
    /// </summary>
    private static List<LibraryEntry> ImportFromQueue(IReadOnlyList<QueueItem> items)
    {
        var entries = new Dictionary<string, LibraryEntry>(StringComparer.Ordinal);
        foreach (var it in items)
        {
            if (it.Kind != "album" || string.IsNullOrWhiteSpace(it.RefId)) continue;

            var all = it.DoneTrackIds == null;
            var done = it.DoneTrackIds ?? Array.Empty<int>();
            if (!all && done.Count == 0) continue;

            var last = it.FinishedAt ?? it.StartedAt ?? it.EnqueuedAt;
            var first = it.StartedAt ?? last;
            var entry = new LibraryEntry
            {
                Kind = LibraryEntry.AlbumKind,
                Id = it.RefId,
                // Un ajout depuis le champ libre a l'adresse pour libellé : l'identifiant la remplace,
                // jusqu'à ce que l'ouverture de l'album donne son vrai titre.
                Title = string.IsNullOrWhiteSpace(it.Label) || it.Label == it.Url ? it.RefId : it.Label,
                Artist = string.IsNullOrWhiteSpace(it.SubLabel) ? null : it.SubLabel,
                Image = SmallCover(it.Thumbnail),
                TrackIds = done.Distinct().ToList(),
                AllTracks = all,
                TrackTotal = it.TrackIds != null ? it.TrackTotal : 0,
                FirstAt = first < last ? first : last,
                LastAt = last
            }.WithSearchText();
            entries[entry.Key] = entry;
        }
        return entries.Values.ToList();
    }

    /// <summary>La file garde la miniature (50 px) ; la bibliothèque affiche la pochette de 230 px,
    /// dont l'adresse Qobuz ne diffère que par ce suffixe. Toute autre adresse est gardée telle quelle.</summary>
    private static string? SmallCover(string? thumbnail)
    {
        if (string.IsNullOrWhiteSpace(thumbnail)) return null;
        return thumbnail.EndsWith("_50.jpg", StringComparison.OrdinalIgnoreCase)
            ? thumbnail[..^"_50.jpg".Length] + "_230.jpg"
            : thumbnail;
    }

    // ─── Lecture ───

    /// <summary>Instantané des entrées du compte, dans un ordre quelconque.</summary>
    public IReadOnlyList<LibraryEntry> Entries(string ownerId)
    {
        lock (_gate) return _shelves.TryGetValue(ownerId, out var shelf) ? shelf.Entries.Values.ToList() : new List<LibraryEntry>();
    }

    public LibraryEntry? Find(string ownerId, string kind, string id)
    {
        lock (_gate)
            return _shelves.TryGetValue(ownerId, out var shelf) && shelf.Entries.TryGetValue(LibraryEntry.KeyOf(kind, id), out var e)
                ? e : null;
    }

    public LibraryEntry? FindAlbum(string ownerId, string albumId) => Find(ownerId, LibraryEntry.AlbumKind, albumId);

    /// <summary>Date de la reprise de la file pour ce compte ; DateTime.MinValue s'il n'en a pas eu
    /// (compte créé depuis le démarrage : rien d'ancien à lire dans la file).</summary>
    public DateTime ImportedAt(string ownerId)
    {
        lock (_gate) return _shelves.TryGetValue(ownerId, out var shelf) ? shelf.ImportedAt : DateTime.MinValue;
    }

    // ─── Acquisitions ───

    /// <summary>Piste obtenue pour cet album : téléchargement d'album, de piste seule, de discographie,
    /// de label ou de favoris. Le total, le titre, l'artiste et la pochette sont rafraîchis au passage.</summary>
    public void RecordAlbumTrack(string ownerId, QobuzAlbum album, int trackId)
    {
        if (string.IsNullOrWhiteSpace(album.Id)) return;
        var total = album.TracksCount > 0 ? album.TracksCount : album.Tracks?.Items.Count ?? 0;
        Record(ownerId, LibraryEntry.AlbumKind, album.Id, trackId, total,
            album.Title + (album.Version != null ? $" ({album.Version})" : ""),
            album.Artist?.Name,
            NonEmpty(album.Image?.Small) ?? NonEmpty(album.Image?.Thumbnail));
    }

    /// <summary>Piste obtenue pour cette playlist : elle est rangée dans le dossier de la playlist, et
    /// compte pour la playlist, pas pour son album.</summary>
    public void RecordPlaylistTrack(string ownerId, QobuzPlaylist playlist, int trackId)
    {
        if (playlist.Id <= 0) return;
        // Pistes distinctes de la playlist chargée : une piste présente deux fois n'entre qu'une fois
        // dans TrackIds, alors que tracks_count la compte deux fois ; la playlist resterait
        // incomplète pour toujours.
        var items = playlist.Tracks?.Items;
        var total = items is { Count: > 0 } ? items.Select(t => t.Id).Distinct().Count() : playlist.TracksCount;
        Record(ownerId, LibraryEntry.PlaylistKind, playlist.Id.ToString(), trackId, total,
            playlist.Name, null,
            NonEmpty(playlist.Images150?.FirstOrDefault()) ?? NonEmpty(playlist.ImageRectangle?.FirstOrDefault()));
    }

    private void Record(string ownerId, string kind, string id, int trackId, int total, string title, string? artist, string? image)
    {
        // Compte supprimé pendant que sa dernière piste finissait : sa bibliothèque ne doit pas renaître.
        if (_users.Find(ownerId) == null) return;

        var now = DateTime.UtcNow;
        lock (_gate)
        {
            var shelf = ShelfLocked(ownerId);
            var key = LibraryEntry.KeyOf(kind, id);
            shelf.Entries.TryGetValue(key, out var old);
            var entry = old ?? new LibraryEntry { Kind = kind, Id = id, FirstAt = now };

            entry = entry with
            {
                Title = string.IsNullOrWhiteSpace(title) ? entry.Title : title,
                Artist = string.IsNullOrWhiteSpace(artist) ? entry.Artist : artist,
                Image = image ?? entry.Image,
                TrackIds = entry.AllTracks || entry.TrackIds.Contains(trackId)
                    ? entry.TrackIds
                    : entry.TrackIds.Append(trackId).ToList(),
                TrackTotal = total > 0 ? total : entry.TrackTotal,
                LastAt = now
            };
            if (string.IsNullOrWhiteSpace(entry.Title)) entry = entry with { Title = id };
            shelf.Entries[key] = entry.WithSearchText();
            MarkDirtyLocked(ownerId);
        }
        RaiseChanged(ownerId);
    }

    /// <summary>
    /// Fiche complète d'un album ouvert dans la bibliothèque : total, titre, artiste et pochette sont
    /// remplis ou corrigés (album repris de la file avec un total inconnu, ou ajouté par son adresse).
    /// Un album repris entier (toutes ses pistes, identifiants inconnus) reçoit leurs identifiants.
    /// Sans effet si l'album n'est pas dans la bibliothèque.
    /// </summary>
    public void UpdateAlbum(string ownerId, QobuzAlbum full)
    {
        var ids = full.Tracks?.Items.Select(t => t.Id).Distinct().ToList() ?? new List<int>();
        var total = full.TracksCount > 0 ? full.TracksCount : ids.Count;
        var changed = false;
        lock (_gate)
        {
            if (!_shelves.TryGetValue(ownerId, out var shelf)) return;
            var key = LibraryEntry.KeyOf(LibraryEntry.AlbumKind, full.Id);
            if (!shelf.Entries.TryGetValue(key, out var old)) return;

            var title = full.Title + (full.Version != null ? $" ({full.Version})" : "");
            var entry = old with
            {
                Title = string.IsNullOrWhiteSpace(full.Title) ? old.Title : title,
                Artist = NonEmpty(full.Artist?.Name) ?? old.Artist,
                Image = NonEmpty(full.Image?.Small) ?? old.Image,
                TrackTotal = total > 0 ? total : old.TrackTotal
            };
            if (entry.AllTracks && ids.Count > 0)
                entry = entry with { AllTracks = false, TrackIds = ids.Union(entry.TrackIds).ToList(), TrackTotal = Math.Max(total, ids.Count) };
            entry = entry.WithSearchText();

            if (entry != old)
            {
                shelf.Entries[key] = entry;
                MarkDirtyLocked(ownerId);
                changed = true;
            }
        }
        if (changed) RaiseChanged(ownerId);
    }

    // ─── Retraits ───

    /// <summary>Retire un album ou une playlist de la bibliothèque. Les fichiers restent sur le disque,
    /// et la file n'est pas touchée.</summary>
    public bool Remove(string ownerId, string kind, string id)
    {
        bool removed;
        lock (_gate)
        {
            removed = _shelves.TryGetValue(ownerId, out var shelf) && shelf.Entries.Remove(LibraryEntry.KeyOf(kind, id));
            if (removed) MarkDirtyLocked(ownerId);
        }
        if (removed) RaiseChanged(ownerId);
        return removed;
    }

    /// <summary>À la suppression d'un compte : sa bibliothèque et son fichier disparaissent. Les
    /// fichiers téléchargés ne sont pas touchés.</summary>
    public void RemoveAllFor(string ownerId)
    {
        lock (_saveGate)
        {
            lock (_gate)
            {
                _shelves.Remove(ownerId);
                _dirty.Remove(ownerId);
            }
            _store.Delete(ownerId);
        }
        RaiseChanged(ownerId);
    }

    // ─── Mécanique interne ───

    /// <summary>Compte créé depuis le démarrage : sa bibliothèque commence vide, sans reprise (sa file
    /// ne contient rien d'antérieur). Sous _gate.</summary>
    private Shelf ShelfLocked(string ownerId)
    {
        if (!_shelves.TryGetValue(ownerId, out var shelf))
        {
            shelf = new Shelf(DateTime.UtcNow);
            _shelves[ownerId] = shelf;
        }
        return shelf;
    }

    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private void RaiseChanged(string ownerId)
    {
        var handler = Changed;
        if (handler == null) return;
        foreach (Action<string> h in handler.GetInvocationList())
        {
            try { h(ownerId); }
            catch (Exception ex) { _logger.LogWarning(ex, "Library change handler failed"); }
        }
    }

    private void MarkDirtyLocked(string ownerId)
    {
        _dirty.Add(ownerId);
        ScheduleSave();
    }

    /// <summary>Un seul enregistrement programmé à la fois ; les changements survenus d'ici là partent
    /// avec lui. Sans verrou : peut être appelé sous _gate.</summary>
    private void ScheduleSave()
    {
        if (Interlocked.Exchange(ref _saveScheduled, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(SaveDelay, _appCts.Token); }
            catch (OperationCanceledException) { }
            Interlocked.Exchange(ref _saveScheduled, 0);
            Save();
        });
    }

    /// <summary>Écrit la bibliothèque des comptes qui ont changé : instantané sous _gate, écriture
    /// hors de lui.</summary>
    private void Save()
    {
        lock (_saveGate)
        {
            List<(string Owner, DateTime ImportedAt, List<LibraryFileEntry> Entries)> snapshots;
            lock (_gate)
            {
                snapshots = _dirty
                    .Where(_shelves.ContainsKey)
                    .Select(o => (o, _shelves[o].ImportedAt, _shelves[o].Entries.Values.Select(LibraryFileEntry.From).ToList()))
                    .ToList();
                _dirty.Clear();
            }
            foreach (var (owner, importedAt, entries) in snapshots)
                _store.Write(owner, importedAt, entries);
        }
    }
}
