using System.Globalization;
using System.Text;
using Newtonsoft.Json;

namespace QBDL.Web.Services;

/// <summary>
/// Album ou playlist de la bibliothèque d'un compte, en mémoire. Jamais modifié en place : remplacé
/// d'un bloc (with) sous le verrou de <see cref="LibraryService"/>, il peut donc être lu hors verrou
/// une fois pris dans un instantané.
/// </summary>
public sealed record LibraryEntry
{
    public const string AlbumKind = "album";
    public const string PlaylistKind = "playlist";

    public string Kind { get; init; } = AlbumKind;

    /// <summary>Identifiant Qobuz de l'album ou de la playlist.</summary>
    public string Id { get; init; } = "";

    /// <summary>Titre, version comprise pour un album (« Titre (Live) »).</summary>
    public string Title { get; init; } = "";

    /// <summary>Artiste principal d'un album ; null pour une playlist.</summary>
    public string? Artist { get; init; }

    /// <summary>Pochette « small » (230 px) d'un album, image de la playlist.</summary>
    public string? Image { get; init; }

    /// <summary>Pistes obtenues : fichier écrit, ou déjà présent en mode « ignorer ».</summary>
    public IReadOnlyList<int> TrackIds { get; init; } = Array.Empty<int>();

    /// <summary>Album entier repris de la file, terminé avant que la file ne retienne ses pistes :
    /// toutes ses pistes comptent, sans que leurs identifiants soient connus.</summary>
    public bool AllTracks { get; init; }

    /// <summary>Nombre de pistes de l'album ou de la playlist ; 0 tant qu'il n'est pas connu.</summary>
    public int TrackTotal { get; init; }

    /// <summary>Première et dernière acquisition d'une piste (UTC).</summary>
    public DateTime FirstAt { get; init; }
    public DateTime LastAt { get; init; }

    public string Key => KeyOf(Kind, Id);

    /// <summary>Pistes obtenues, pour « 3 sur 12 » ou « 3 pistes ».</summary>
    public int Obtained => AllTracks ? Math.Max(TrackTotal, TrackIds.Count) : TrackIds.Count;

    /// <summary>Toutes les pistes obtenues. Un total inconnu ne permet pas de l'annoncer.</summary>
    public bool IsComplete => AllTracks || (TrackTotal > 0 && TrackIds.Count >= TrackTotal);

    /// <summary>Moins de pistes obtenues que le total connu. Ni complet ni incomplet tant que le total
    /// n'est pas connu.</summary>
    public bool IsIncomplete => !AllTracks && TrackTotal > 0 && TrackIds.Count < TrackTotal;

    /// <summary>Titre et artiste sans accents ni casse, pour le filtre de la page.</summary>
    public string SearchText { get; init; } = "";

    public static string KeyOf(string kind, string id) => kind + ":" + id;

    /// <summary>Forme comparable d'un texte : minuscules, sans accents (é → e, ø reste ø).</summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    /// <summary>Recalcule le texte du filtre après un changement de titre ou d'artiste.</summary>
    public LibraryEntry WithSearchText() => this with { SearchText = Fold(Title) + "\n" + Fold(Artist) };
}

/// <summary>
/// Entrée telle qu'elle est enregistrée dans library/&lt;compte&gt;.json. Distincte de
/// <see cref="LibraryEntry"/> : le format du fichier ne suit pas les changements de la classe en
/// mémoire, et tout champ y est facultatif (absent = valeur par défaut).
/// </summary>
public sealed class LibraryFileEntry
{
    public string Kind { get; set; } = "";
    public string Id { get; set; } = "";
    public string? Title { get; set; }
    public string? Artist { get; set; }
    public string? Image { get; set; }
    public List<int>? TrackIds { get; set; }
    public bool? AllTracks { get; set; }
    public int? TrackTotal { get; set; }
    public DateTime? FirstAt { get; set; }
    public DateTime? LastAt { get; set; }

    public static LibraryFileEntry From(LibraryEntry e) => new()
    {
        Kind = e.Kind,
        Id = e.Id,
        Title = e.Title,
        Artist = e.Artist,
        Image = e.Image,
        TrackIds = e.TrackIds.Count > 0 ? e.TrackIds.ToList() : null,
        AllTracks = e.AllTracks ? true : null,
        TrackTotal = e.TrackTotal > 0 ? e.TrackTotal : null,
        FirstAt = e.FirstAt,
        LastAt = e.LastAt
    };

    /// <summary>Null pour une entrée inutilisable (sorte inconnue, identifiant vide) : elle est
    /// écartée seule, le reste de la bibliothèque est conservé.</summary>
    public LibraryEntry? ToEntry()
    {
        if (Kind is not (LibraryEntry.AlbumKind or LibraryEntry.PlaylistKind) || string.IsNullOrWhiteSpace(Id))
            return null;

        var first = FirstAt ?? LastAt ?? DateTime.UtcNow;
        var last = LastAt ?? first;
        return new LibraryEntry
        {
            Kind = Kind,
            Id = Id,
            Title = string.IsNullOrWhiteSpace(Title) ? Id : Title,
            Artist = string.IsNullOrWhiteSpace(Artist) ? null : Artist,
            Image = string.IsNullOrWhiteSpace(Image) ? null : Image,
            TrackIds = TrackIds?.Distinct().ToList() ?? new List<int>(),
            AllTracks = AllTracks == true,
            TrackTotal = Math.Max(0, TrackTotal ?? 0),
            FirstAt = first,
            LastAt = last < first ? first : last
        }.WithSearchText();
    }
}

/// <summary>Contenu lu du fichier d'un compte.</summary>
/// <param name="Exists">Fichier présent et lisible. Absent ou illisible : la bibliothèque est
/// reprise de la file, une fois.</param>
/// <param name="ImportedAt">Date de cette reprise, ou de la création du fichier.</param>
public sealed record LibraryFile(bool Exists, DateTime ImportedAt, List<LibraryEntry> Entries);

/// <summary>
/// Bibliothèque de chaque compte, dans CONFIG_PATH/library/&lt;identifiant du compte&gt;.json, sur le
/// modèle de la file (DownloadQueueStore) : clé stable du compte, écriture atomique (fichier
/// temporaire puis remplacement), entrée illisible écartée seule. Une bibliothèque vide garde son
/// fichier : son absence signifie « jamais reprise de la file ».
/// </summary>
public sealed class LibraryStore
{
    private const int FormatVersion = 1;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        NullValueHandling = NullValueHandling.Ignore,
        DateTimeZoneHandling = DateTimeZoneHandling.Utc
    };

    private sealed class FileContent
    {
        public int Version { get; set; } = FormatVersion;
        public DateTime? ImportedAt { get; set; }
        public List<LibraryFileEntry>? Items { get; set; }
    }

    private readonly string _dir;
    private readonly ILogger<LibraryStore> _logger;

    public LibraryStore(ILogger<LibraryStore> logger)
    {
        _logger = logger;
        var configPath = Environment.GetEnvironmentVariable("CONFIG_PATH") ?? "/config";
        _dir = Path.Combine(configPath, "library");
    }

    private string PathFor(string ownerId) => Path.Combine(_dir, DownloadLogStore.FileStemFor(ownerId) + ".json");

    /// <summary>Bibliothèque enregistrée d'un compte. Ne lève jamais d'exception. Un fichier
    /// illisible est mis de côté (« .unreadable ») plutôt qu'écrasé au prochain enregistrement.</summary>
    public LibraryFile Load(string ownerId)
    {
        var path = PathFor(ownerId);
        var entries = new List<LibraryEntry>();
        try
        {
            if (!File.Exists(path)) return new LibraryFile(false, DateTime.UtcNow, entries);

            var file = JsonConvert.DeserializeObject<FileContent>(File.ReadAllText(path, Utf8), JsonSettings)
                       ?? throw new JsonException("empty file");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var skipped = 0;
            foreach (var raw in file.Items ?? new List<LibraryFileEntry>())
            {
                var entry = raw?.ToEntry();
                if (entry == null || !seen.Add(entry.Key)) { skipped++; continue; }
                entries.Add(entry);
            }
            if (skipped > 0)
                _logger.LogWarning("Library: {Count} unreadable item(s) skipped in {Path}", skipped, path);
            return new LibraryFile(true, file.ImportedAt ?? DateTime.UtcNow, entries);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Library unreadable, set aside and rebuilt from the queue: {Path}", path);
            try { File.Move(path, path + ".unreadable", overwrite: true); }
            catch (Exception moveEx) { _logger.LogWarning(moveEx, "Could not set aside {Path}", path); }
            return new LibraryFile(false, DateTime.UtcNow, new List<LibraryEntry>());
        }
    }

    /// <summary>Remplace le fichier du compte, même vide. Les échecs sont consignés, jamais levés : la
    /// bibliothèque en mémoire reste juste, seul son enregistrement est manqué jusqu'au suivant.</summary>
    public void Write(string ownerId, DateTime importedAt, IReadOnlyList<LibraryFileEntry> entries)
    {
        var path = PathFor(ownerId);
        try
        {
            var json = JsonConvert.SerializeObject(
                new FileContent { ImportedAt = importedAt, Items = entries.ToList() }, Formatting.None, JsonSettings);
            Directory.CreateDirectory(_dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, json, Utf8);
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save the library to {Path}", path);
        }
    }

    /// <summary>À la suppression du compte.</summary>
    public void Delete(string ownerId)
    {
        var path = PathFor(ownerId);
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { _logger.LogWarning(ex, "Could not delete the library {Path}", path); }
    }
}
