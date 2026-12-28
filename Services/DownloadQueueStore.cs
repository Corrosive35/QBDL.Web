using System.Text;
using Newtonsoft.Json;

namespace QBDL.Web.Services;

/// <summary>
/// Élément de la file tel qu'il est enregistré dans queue.json. Distinct de <see cref="QueueItem"/> :
/// le format du fichier ne suit pas les changements de la classe en mémoire, et tout champ y est
/// facultatif (absent = valeur par défaut). L'état s'écrit en toutes lettres (« Pending »...).
/// </summary>
public sealed class QueueFileEntry
{
    public string Id { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public string Url { get; set; } = "";
    public string Kind { get; set; } = "";
    public string RefId { get; set; } = "";
    public string Label { get; set; } = "";
    public string? SubLabel { get; set; }
    public string? Thumbnail { get; set; }
    public List<int>? TrackIds { get; set; }
    public int TrackTotal { get; set; }
    /// <summary>Ajoutée après la première version du format : absente des fichiers plus anciens.</summary>
    public List<int>? PendingTrackIds { get; set; }
    /// <summary>Ajoutée ensuite, elle aussi : absente, elle est déduite de l'état (voir ToItem).</summary>
    public List<int>? DoneTrackIds { get; set; }
    /// <summary>Ajouté ensuite : nombre de pistes de l'album entier ; absent tant qu'il n'est pas connu.</summary>
    public int? AlbumTrackCount { get; set; }
    /// <summary>Ajoutée ensuite : pistes en échec. Absente, aucune. Un élément terminé qui en garde est
    /// « incomplet » ; une version antérieure, qui ignore ce champ, y voit un élément terminé.</summary>
    public List<FailedTrackEntry>? FailedTracks { get; set; }
    public string Status { get; set; } = "";
    public string? Error { get; set; }
    public DateTime EnqueuedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    /// <summary>Copie : à prendre sous le verrou de DownloadService, les workers mutant les éléments.</summary>
    public static QueueFileEntry From(QueueItem item) => new()
    {
        Id = item.Id,
        OwnerId = item.OwnerId,
        Url = item.Url,
        Kind = item.Kind,
        RefId = item.RefId,
        Label = item.Label,
        SubLabel = item.SubLabel,
        Thumbnail = item.Thumbnail,
        TrackIds = item.TrackIds?.ToList(),
        TrackTotal = item.TrackTotal,
        PendingTrackIds = item.PendingTrackIds?.ToList(),
        DoneTrackIds = item.DoneTrackIds?.ToList(),
        AlbumTrackCount = item.AlbumTrackCount > 0 ? item.AlbumTrackCount : null,
        FailedTracks = item.FailedTracks.Count > 0 ? item.FailedTracks.Select(FailedTrackEntry.From).ToList() : null,
        Status = item.Status.ToString(),
        Error = item.Error,
        EnqueuedAt = item.EnqueuedAt,
        StartedAt = item.StartedAt,
        FinishedAt = item.FinishedAt
    };

    /// <summary>Null pour une entrée inutilisable (champ requis vide, état inconnu) : elle est écartée
    /// seule, le reste de la file est conservé.</summary>
    public QueueItem? ToItem()
    {
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(OwnerId) || string.IsNullOrWhiteSpace(Url)
            || string.IsNullOrWhiteSpace(Kind) || string.IsNullOrWhiteSpace(RefId))
            return null;
        if (!Enum.TryParse<QueueItemStatus>(Status, ignoreCase: true, out var status)
            || !Enum.IsDefined(typeof(QueueItemStatus), status))
            return null;

        // Une sélection n'a de sens que pour un album, et jamais vide (Enqueue la refuse). Des pistes à
        // reprendre, pour un album ou une playlist.
        var selection = Kind == "album" && TrackIds is { Count: > 0 } ? TrackIds.Distinct().ToList() : null;
        var pending = Kind is "album" or "playlist" && PendingTrackIds is { Count: > 0 } ? PendingTrackIds.Distinct().ToList() : null;

        // Pistes acquises : un album ou une piste seule seulement. Absentes d'une entrée enregistrée
        // avant ce champ, elles sont déduites de l'état : un album terminé vaut sa sélection, ou
        // toutes ses pistes (null) sans sélection ; une piste seule terminée vaut elle-même ; un
        // élément en attente, en échec ou annulé ne vaut rien.
        IReadOnlyList<int>? done = null;
        if (Kind is "album" or "track")
        {
            if (DoneTrackIds != null)
                done = DoneTrackIds.Distinct().ToList();
            else if (status != QueueItemStatus.Completed)
                done = Array.Empty<int>();
            else if (Kind == "album")
                done = selection?.ToList();
            else
                done = int.TryParse(RefId, out var trackId) ? new[] { trackId } : Array.Empty<int>();
        }

        return new QueueItem
        {
            Id = Id,
            OwnerId = OwnerId,
            Url = Url,
            Kind = Kind,
            RefId = RefId,
            Label = string.IsNullOrWhiteSpace(Label) ? Url : Label,
            SubLabel = SubLabel,
            Thumbnail = Thumbnail,
            TrackIds = selection,
            TrackTotal = selection == null ? 0 : TrackTotal,
            PendingTrackIds = pending,
            DoneTrackIds = done,
            AlbumTrackCount = Kind == "album" && AlbumTrackCount is > 0 ? AlbumTrackCount.Value : 0,
            FailedTracks = FailedTracks?.Where(f => f != null).Select(f => f.ToFailedTrack()).ToList()
                           ?? (IReadOnlyList<FailedTrack>)Array.Empty<FailedTrack>(),
            Status = status,
            Error = Error,
            EnqueuedAt = EnqueuedAt == default ? DateTime.UtcNow : EnqueuedAt,
            StartedAt = StartedAt,
            FinishedAt = FinishedAt
        };
    }
}

/// <summary>Piste en échec telle qu'elle est enregistrée. La raison s'écrit en toutes lettres
/// (« Interrupted »...) ; inconnue à la relecture, elle devient une raison générale.</summary>
public sealed class FailedTrackEntry
{
    public int Id { get; set; }
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Reason { get; set; } = "";

    public static FailedTrackEntry From(FailedTrack f) => new()
    {
        Id = f.TrackId,
        Number = f.Number,
        Title = f.Title,
        Reason = f.Reason.ToString()
    };

    public FailedTrack ToFailedTrack()
    {
        var reason = Enum.TryParse<FailureReason>(Reason, ignoreCase: true, out var r) && Enum.IsDefined(typeof(FailureReason), r)
            ? r
            : FailureReason.Error;
        return new FailedTrack(Math.Max(0, Id), Math.Max(0, Number), Title ?? "", reason);
    }
}

/// <summary>
/// File d'attente de chaque compte, conservée d'un redémarrage à l'autre dans
/// CONFIG_PATH/queue/&lt;identifiant du compte&gt;.json, dans l'ordre de la file. Le nom suit la clé
/// stable du compte (UserAccount.Id), comme le journal : un renommage n'y change rien. Un fichier par
/// compte : un changement ne réécrit que la file de ce compte. L'écriture est atomique (fichier
/// temporaire puis remplacement) : un arrêt pendant l'écriture laisse l'ancien fichier intact. Un
/// fichier absent ou illisible donne une file vide, sans exception.
/// </summary>
public sealed class DownloadQueueStore
{
    private const int FormatVersion = 1;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        NullValueHandling = NullValueHandling.Ignore,
        DateTimeZoneHandling = DateTimeZoneHandling.Utc
    };

    private sealed class QueueFile
    {
        public int Version { get; set; } = FormatVersion;
        public List<QueueFileEntry>? Items { get; set; }
    }

    private readonly string _dir;
    private readonly ILogger<DownloadQueueStore> _logger;

    public DownloadQueueStore(ILogger<DownloadQueueStore> logger)
    {
        _logger = logger;
        var configPath = Environment.GetEnvironmentVariable("CONFIG_PATH") ?? "/config";
        _dir = Path.Combine(configPath, "queue");
    }

    private string PathFor(string ownerId) => Path.Combine(_dir, DownloadLogStore.FileStemFor(ownerId) + ".json");

    /// <summary>File enregistrée d'un compte, dans l'ordre. Une entrée inutilisable, ou d'un autre
    /// compte, est écartée seule. Ne lève jamais d'exception.</summary>
    public List<QueueItem> Load(string ownerId)
    {
        var items = new List<QueueItem>();
        var path = PathFor(ownerId);
        try
        {
            if (!File.Exists(path)) return items;

            var file = JsonConvert.DeserializeObject<QueueFile>(File.ReadAllText(path, Utf8), JsonSettings);
            var skipped = 0;
            foreach (var entry in file?.Items ?? new List<QueueFileEntry>())
            {
                var item = entry != null && entry.OwnerId == ownerId ? entry.ToItem() : null;
                if (item == null) { skipped++; continue; }
                items.Add(item);
            }
            if (skipped > 0)
                _logger.LogWarning("Download queue: {Count} unreadable item(s) skipped in {Path}", skipped, path);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Download queue unreadable, starting with an empty queue: {Path}", path);
            items.Clear();
        }
        return items;
    }

    /// <summary>Remplace le fichier du compte par ces éléments ; aucun élément : le fichier est supprimé.
    /// Les échecs sont consignés, jamais levés : la file en mémoire reste juste, seul son
    /// enregistrement est manqué jusqu'au suivant.</summary>
    public void Write(string ownerId, IReadOnlyList<QueueFileEntry> entries)
    {
        var path = PathFor(ownerId);
        try
        {
            if (entries.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }

            // Sans indentation : quelques milliers d'éléments par compte.
            var json = JsonConvert.SerializeObject(new QueueFile { Items = entries.ToList() }, Formatting.None, JsonSettings);
            Directory.CreateDirectory(_dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, json, Utf8);
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save the download queue to {Path}", path);
        }
    }
}
