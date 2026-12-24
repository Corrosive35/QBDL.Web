using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using QBDL.Web.Models;

namespace QBDL.Web.Services;

public enum QueueItemStatus { Pending, Running, Completed, Failed, Cancelled }

/// <summary>Updated : album déjà en attente, dont la sélection de pistes a été remplacée, à la même
/// place dans la file.</summary>
public enum EnqueueResult { Added, Requeued, Updated, AlreadyQueued, InvalidUrl }

public class QueueItem
{
    /// <summary>Sert de @key et de cible aux actions ; l'unicité repose sur <see cref="Url"/>.</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    /// <summary>Compte qui a ajouté l'élément : ses réglages, son dossier et sa langue s'appliquent,
    /// et lui seul le voit.</summary>
    public string OwnerId { get; init; } = "";

    /// <summary>URL canonique play.qobuz.com/{kind}/{refId}, sans requête ni fragment : porte
    /// l'unicité (par propriétaire), le grisage des boutons et la marque « déjà téléchargé ».</summary>
    public string Url { get; init; } = "";

    public string Kind { get; init; } = "";   // album | track | artist | playlist | label | user
    public string RefId { get; init; } = "";

    // Fournis par la page Recherche ; repli sur l'URL pour un ajout depuis le champ libre.
    public string Label { get; set; } = "";
    public string? SubLabel { get; set; }
    public string? Thumbnail { get; set; }

    /// <summary>Album seulement : pistes demandées depuis la Recherche, cumulées d'une demande à
    /// l'autre (celles qu'affiche « 3 pistes sur 12 »), null pour l'album entier. Jamais modifiée en
    /// place : remplacée d'un bloc, sous le verrou du service, et jamais pendant un passage.</summary>
    public IReadOnlyList<int>? TrackIds { get; set; }

    /// <summary>Album seulement : pistes à prendre au prochain passage, null pour toute la sélection
    /// (<see cref="TrackIds"/>). Renseignée quand un album déjà traité est redemandé avec d'autres
    /// pistes : seules celles-ci partent, les autres l'ont déjà été. Remise à null à la fin du
    /// passage et par « Relancer ». Mêmes règles de modification que TrackIds.</summary>
    public IReadOnlyList<int>? PendingTrackIds { get; set; }

    /// <summary>Album ou piste seule : pistes acquises, cumulées d'un passage à l'autre. Une piste
    /// compte dès que son fichier est écrit, ou qu'il existait déjà en mode « ignorer » ; une piste
    /// en échec n'y entre pas. Gardée par « Relancer » et par une nouvelle demande, puisque les
    /// fichiers restent sur le disque. Reprise par la bibliothèque à sa création (LibraryService),
    /// qui porte depuis la marque « Déjà téléchargé » ; seules les pistes seules terminées avant
    /// cette reprise la portent encore d'ici (<see cref="DownloadService.DoneTracksOf"/>). Vide pour
    /// un élément qui n'a encore rien acquis ;
    /// null pour un album entier terminé repris d'un fichier antérieur à ce champ (toutes ses pistes,
    /// voir QueueFileEntry), et pour les autres sortes d'éléments. Jamais modifiée en place :
    /// remplacée d'un bloc, sous le verrou du service, par le worker pendant le passage.</summary>
    public IReadOnlyList<int>? DoneTrackIds { get; set; }

    /// <summary>Nombre de pistes de l'album au moment de la sélection, pour « 3 pistes sur 12 ».
    /// 0 pour l'album entier.</summary>
    public int TrackTotal { get; set; }

    public QueueItemStatus Status { get; set; } = QueueItemStatus.Pending;
    public string? Error { get; set; }

    public DateTime EnqueuedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    public bool IsFinished =>
        Status is QueueItemStatus.Completed or QueueItemStatus.Failed or QueueItemStatus.Cancelled;
}

public class DownloadProgress
{
    public int Percent { get; set; }
    public string Status { get; set; } = "";
    public string CurrentItem { get; set; } = "";
    public string Speed { get; set; } = "";

    public bool IsRunning { get; set; }

    /// <summary>La file a été drainée au moins une fois et est au repos.</summary>
    public bool IsComplete { get; set; }

    public QobuzAlbum? CurrentAlbum { get; set; }

    /// <summary>Piste en cours (base 0) et nombre de pistes d'un album ou d'une playlist, pour les
    /// segments de la page Téléchargement. Steps vaut 0 ailleurs : la page affiche une barre.</summary>
    public int Step { get; set; }
    public int Steps { get; set; }

    /// <summary>Identifiant de l'élément en cours, pour surligner sa ligne sans comparer de libellé.</summary>
    public string? CurrentQueueItemId { get; set; }
}

/// <summary>File d'un compte pour la page Téléchargement : tous les éléments en cours et en attente,
/// dans l'ordre de la file, puis les terminés, en échec ou annulés les plus récents d'abord, limités
/// à ce que la page affiche. Les autres restent gardés, et comptés dans FinishedTotal.</summary>
public sealed record QueueView(IReadOnlyList<QueueItem> Active, IReadOnlyList<QueueItem> Finished, int FinishedTotal)
{
    public int Total => Active.Count + FinishedTotal;
}

/// <summary>Les champs d'affichage, comme la sélection de pistes d'un album, ne sont connus que
/// depuis la page Recherche.</summary>
public record QueueRequest(string Url, string? Label = null, string? SubLabel = null, string? Thumbnail = null,
    IReadOnlyList<int>? TrackIds = null, int TrackTotal = 0);

/// <summary>
/// Droits de streaming insuffisants. Qobuz ne renvoie pas d'erreur : il sert un extrait MP3 de
/// 30 s, qui finirait étiqueté comme un FLAC. Cette exception traverse les filets des pistes
/// (réessayer ou baisser la qualité n'y change rien) et arrête toutes les files : le compte
/// Qobuz est partagé.
/// </summary>
public class SubscriptionRequiredException : Exception
{
    public SubscriptionRequiredException(string message) : base(message) { }
}

public class DownloadService
{
    private readonly QobuzApiService _api;
    private readonly SettingsService _settings;
    private readonly UserStore _users;
    private readonly TemplateService _templates;
    private readonly TaggingService _tagging;
    private readonly LocalizationService _loc;
    private readonly ILogger<DownloadService> _logger;
    private readonly DownloadLogStore _logStore;
    private readonly DownloadQueueStore _queueStore;
    private readonly LibraryService _library;

    // ─── État partagé ───
    // Un seul verrou pour la file, les Lane et les index dérivés. Le rendu ne lit que des
    // instantanés (QueueSnapshot, LogSnapshot) : les workers tournent hors du circuit Blazor, et
    // énumérer la collection vive lèverait « Collection was modified ».
    private readonly object _gate = new();
    private readonly List<QueueItem> _queue = new();
    private readonly Dictionary<string, Lane> _lanes = new();

    // Index dérivés de _queue, pour griser les boutons de recherche sans balayage. Clés
    // « propriétaire|url » : deux utilisateurs peuvent demander le même album.
    private readonly HashSet<string> _activeUrls = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _doneUrls = new(StringComparer.OrdinalIgnoreCase);
    // Pistes seules de la file, par compte, terminées avant la création de sa bibliothèque : la
    // reprise ne les a pas rangées, leur album étant inconnu, elles restent donc lues ici. Sous _gate.
    private readonly Dictionary<string, HashSet<int>> _legacyTracks = new(StringComparer.Ordinal);

    // Trois portées d'annulation, trois gestes distincts :
    //   _appCts           → l'application s'arrête (docker stop) : on abandonne tout, immédiatement
    //   Lane.ItemCts      → « ANNULER » : l'élément courant de cet utilisateur est abandonné
    //   Lane.SkipCurrent  → « PASSER » : saute l'album courant, reste dans le même élément
    private readonly CancellationTokenSource _appCts = new();
    private readonly CancellationToken _appCt;

    // Droits de streaming manquants : aucune file ne prend de nouvel élément, sinon toute la file
    // passerait en échec avant qu'on ait lu la cause. Global (le compte Qobuz est partagé), sous
    // _gate ; levé par un worker, abaissé par tout ajout ou « relancer ».
    private bool _subscriptionBlocked;

    // Limite du journal de chaque compte, en mémoire comme sur le disque (DownloadLogStore) : au-delà
    // de 1 200 lignes, les 400 plus anciennes partent ; il en reste donc entre 800 et 1 200.
    private const int LogMaxLines = 1200;
    private const int LogTrimLines = 400;

    // Éléments terminés, en échec ou annulés gardés par compte, en mémoire comme dans son fichier
    // (DownloadQueueStore) : au-delà, les plus anciens (FinishedAt) sont retirés. Aucune limite sur
    // les éléments en attente : un travail demandé n'est jamais jeté.
    public const int QueueMaxFinished = 5000;

    // Les changements de la file sont enregistrés par rafales : un fichier de quelques milliers
    // d'éléments n'est pas réécrit à chaque changement d'état.
    private static readonly TimeSpan QueueSaveDelay = TimeSpan.FromSeconds(2);

    // Comptes dont la file a changé depuis le dernier enregistrement. Sous _gate.
    private readonly HashSet<string> _dirtyQueues = new(StringComparer.Ordinal);
    private int _queueSaveScheduled;
    // Sérialise instantané et écriture : un enregistrement plus récent ne peut pas être écrasé par
    // un plus ancien. Toujours pris avant _gate, jamais sous lui.
    private readonly object _queueSaveGate = new();

    // Progression d'un utilisateur qui n'a encore rien lancé. Jamais mutée.
    private static readonly DownloadProgress IdleProgress = new();

    /// <summary>Haute fréquence (pourcentage, vitesse), étranglé à 200 ms par file. Porte l'identifiant
    /// du propriétaire : chaque page ne se redessine que pour le sien.</summary>
    public event Action<string?>? OnProgressChanged;

    /// <summary>Basse fréquence (ajout, fin, réordonnancement, piste acquise), jamais étranglé : c'est
    /// lui qu'écoutent la pastille, le grisage des boutons et les marques de la Recherche, pas
    /// OnProgressChanged. Identifiant du propriétaire, ou null pour un changement qui concerne tout le
    /// monde (levée du blocage d'abonnement).</summary>
    public event Action<string?>? OnQueueChanged;

    private static readonly Regex QobuzStoreLinkRegex = new(
        @"https://(?:.*?).qobuz.com/(?<region>.*?)/(?<type>.*?)/(?<name>.*?)/(?<id>.*?)$", RegexOptions.Compiled);
    private static readonly Regex QobuzLinkIdGrabRegex = new(
        @"https://(?:.*?).qobuz.com/(?<type>.*?)/(?<id>.*?)$", RegexOptions.Compiled);
    private static readonly Regex QobuzUrlRegex = new(
        @"^https?://(?!.*https?://)(?:[\w\-]+\.)?qobuz\.com/[^\s]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>File d'un utilisateur, avec sa progression, ses gestes « ANNULER »/« PASSER » et son
    /// journal. Les files tournent en parallèle ; dans une file, un élément à la fois.</summary>
    private sealed class Lane
    {
        public Lane(string ownerId) => OwnerId = ownerId;

        public string OwnerId { get; }
        public DownloadProgress Progress { get; } = new();

        /// <summary>Sous _gate.</summary>
        public List<string> Log { get; } = new();

        /// <summary>Sous _gate. Non nul tant que le worker de cette file tourne : il démarre à la
        /// demande et se retire, sous ce même verrou, quand il ne trouve plus rien à faire.</summary>
        public Task? Worker;

        public CancellationTokenSource? ItemCts;
        public volatile bool SkipCurrent;
        public long LastProgressTick;
    }

    /// <summary>Contexte d'un élément en cours, passé à toute la chaîne de téléchargement : plusieurs
    /// éléments (un par utilisateur) peuvent tourner en même temps.</summary>
    private sealed class ItemRun
    {
        public ItemRun(Lane lane, UserSettings settings, LocalizationService.Translator l, CancellationToken ct)
        {
            Lane = lane;
            Settings = settings;
            L = l;
            Ct = ct;
        }

        public Lane Lane { get; }
        public DownloadProgress Progress => Lane.Progress;

        /// <summary>Référence vive : une modification faite dans les Paramètres pendant un téléchargement
        /// s'applique aux pistes suivantes.</summary>
        public UserSettings Settings { get; }

        /// <summary>Traductions dans la langue du propriétaire, pour son journal.</summary>
        public LocalizationService.Translator L { get; }

        public CancellationToken Ct { get; }

        /// <summary>Distingue les fichiers temporaires de deux éléments qui tourneraient en même
        /// temps sur la même piste ou le même album.</summary>
        public string SessionId { get; } = Guid.NewGuid().ToString("N")[..8];
    }

    public DownloadService(QobuzApiService api, SettingsService settings, UserStore users, TemplateService templates, TaggingService tagging, LocalizationService loc, DownloadLogStore logStore, DownloadQueueStore queueStore, LibraryService library, IHostApplicationLifetime lifetime, ILogger<DownloadService> logger)
    {
        _api = api;
        _settings = settings;
        _users = users;
        _templates = templates;
        _tagging = tagging;
        _loc = loc;
        _logger = logger;
        _logStore = logStore;
        _queueStore = queueStore;
        _library = library;

        _appCt = _appCts.Token;
        // Sans cela, `docker stop` attendrait le délai de grâce complet pendant qu'un téléchargement
        // continue dans le vide.
        // Puis la file est enregistrée telle quelle : l'élément en cours y figure « en cours », et
        // repassera en attente au démarrage suivant.
        lifetime.ApplicationStopping.Register(() =>
        {
            try { _appCts.Cancel(); } catch { }
            SaveQueues();
        });

        MigrateTempFolder();
        RestoreLogs();
        RestoreQueue();

        // Bibliothèque après la file, dont elle est reprise au premier démarrage, et avant que les
        // files ne repartent : une piste obtenue tout de suite trouve sa bibliothèque chargée. Les
        // index sont refaits ensuite, les anciennes pistes seules dépendant de la date de reprise.
        _library.Restore(_users.All().Select(a => a.Id), QueueSnapshot);
        lock (_gate)
        {
            RebuildIndexesLocked();
            if (_api.IsLoggedIn) StartPendingLanesLocked();
        }

        // Connexion Qobuz établie ou rétablie (démarrage, page de connexion, connexion du compte) :
        // les files qui attendaient repartent.
        _api.CredentialsChanged += OnQobuzCredentialsChanged;
    }

    /// <summary>
    /// File de chaque compte telle qu'elle était à l'arrêt précédent. Un élément resté « en cours »
    /// repasse en attente et reprendra depuis le début ; les éléments d'un compte supprimé entre-temps
    /// ne sont pas chargés. Les files repartent ensuite, dans le constructeur, une fois la
    /// bibliothèque chargée, et seulement si le compte Qobuz est connecté : sinon chaque élément
    /// échouerait. Program.cs rétablit cette connexion avant de construire ce service.
    /// </summary>
    private void RestoreQueue()
    {
        var restored = new List<(string Owner, List<QueueItem> Items)>();
        foreach (var account in _users.All())
        {
            var items = _queueStore.Load(account.Id);
            if (items.Count > 0) restored.Add((account.Id, items));
        }

        lock (_gate)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (owner, items) in restored)
            {
                foreach (var item in items)
                {
                    // L'unicité par URL tient aussi pour un fichier modifié à la main.
                    if (!seen.Add(Key(owner, item.Url))) continue;
                    if (item.Status == QueueItemStatus.Running)
                    {
                        item.Status = QueueItemStatus.Pending;
                        item.StartedAt = null;
                    }
                    _queue.Add(item);
                }
                TrimFinishedLocked(owner);
                // Réécrit au premier enregistrement : le fichier reflète la file nettoyée.
                _dirtyQueues.Add(owner);
            }
            RebuildIndexesLocked();
        }
        if (restored.Count > 0) ScheduleQueueSave();
    }

    private void OnQobuzCredentialsChanged()
    {
        if (!_api.IsLoggedIn) return;
        lock (_gate) StartPendingLanesLocked();
    }

    /// <summary>Démarre le worker de chaque compte qui a des éléments en attente. Le blocage
    /// d'abonnement est respecté : un worker bloqué se retire sans rien prendre.</summary>
    private void StartPendingLanesLocked()
    {
        var owners = _queue.Where(i => i.Status == QueueItemStatus.Pending)
                           .Select(i => i.OwnerId)
                           .Distinct()
                           .ToList();
        foreach (var owner in owners) StartLaneLocked(owner);
    }

    /// <summary>
    /// Journal de chaque compte tel qu'il était à l'arrêt précédent. Lecture des fichiers hors du
    /// verrou ; seuls les comptes existants sont lus.
    /// </summary>
    private void RestoreLogs()
    {
        foreach (var account in _users.All())
        {
            var lines = _logStore.Load(account.Id, LogMaxLines);
            if (lines.Count == 0) continue;
            lock (_gate) LaneLocked(account.Id).Log.AddRange(lines);
        }
    }

    /// <summary>Déplace qbdlx-temp de /downloads vers /config (installations existantes).</summary>
    private void MigrateTempFolder()
    {
        try
        {
            // Les installations concernées sont antérieures aux comptes : leur dossier de
            // téléchargement est devenu celui du premier administrateur.
            var oldTempDir = Path.Combine(_users.LegacyDownloadLocation, "qbdlx-temp");
            var configPath = Environment.GetEnvironmentVariable("CONFIG_PATH") ?? "/config";
            var newTempDir = Path.Combine(configPath, "qbdlx-temp");

            if (Directory.Exists(oldTempDir) && oldTempDir != newTempDir)
            {
                if (Directory.Exists(newTempDir))
                    Directory.Delete(newTempDir, true);

                Directory.Move(oldTempDir, newTempDir);
                _logger.LogInformation("Migrated temp folder from {Old} to {New}", oldTempDir, newTempDir);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to migrate temp folder, it will be recreated in /config");
        }
    }

    // ─── Lecture pour l'interface ───

    public bool IsRunning(string ownerId) => ProgressFor(ownerId).IsRunning;

    /// <summary>Mutée par le worker : à relire à chaque rendu.</summary>
    public DownloadProgress ProgressFor(string ownerId)
    {
        lock (_gate) return _lanes.TryGetValue(ownerId, out var lane) ? lane.Progress : IdleProgress;
    }

    /// <summary>Copie sous verrou. Les champs des QueueItem retournés sont mutés par les workers sous
    /// ce même verrou ; la barrière mémoire prise ici garantit donc qu'on les lit à jour, et les
    /// relire hors verrou après l'instantané est sûr. Ne pas « optimiser » en retournant _queue.</summary>
    public IReadOnlyList<QueueItem> QueueSnapshot(string ownerId)
    {
        lock (_gate) return _queue.Where(i => i.OwnerId == ownerId).ToList();
    }

    /// <summary>Même garantie que <see cref="QueueSnapshot"/>, sans recopier les milliers d'éléments
    /// terminés que la page n'affiche pas.</summary>
    public QueueView QueueViewFor(string ownerId, int finishedLimit)
    {
        lock (_gate)
        {
            var active = new List<QueueItem>();
            var finished = new List<QueueItem>();
            foreach (var it in _queue)
            {
                if (it.OwnerId != ownerId) continue;
                (it.IsFinished ? finished : active).Add(it);
            }
            var shown = finished.OrderByDescending(i => i.FinishedAt ?? i.EnqueuedAt)
                                .Take(Math.Max(0, finishedLimit))
                                .ToList();
            return new QueueView(active, shown, finished.Count);
        }
    }

    /// <summary>Élément en cours de ce compte, ou null : pour la pastille « En cours », rafraîchie à
    /// chaque progression, sans recopier la file.</summary>
    public QueueItem? RunningItem(string ownerId)
    {
        lock (_gate) return _queue.FirstOrDefault(i => i.OwnerId == ownerId && i.Status == QueueItemStatus.Running);
    }

    public IReadOnlyList<string> LogSnapshot(string ownerId)
    {
        lock (_gate) return _lanes.TryGetValue(ownerId, out var lane) ? lane.Log.ToList() : new List<string>();
    }

    /// <summary>Pour détecter l'arrivée de nouvelles lignes sans recopier tout le journal.</summary>
    public int LogCount(string ownerId)
    {
        lock (_gate) return _lanes.TryGetValue(ownerId, out var lane) ? lane.Log.Count : 0;
    }

    /// <summary>En attente + en cours : ce qu'affiche la pastille du menu.</summary>
    public int RemainingCount(string ownerId)
    {
        lock (_gate) return _queue.Count(i => i.OwnerId == ownerId && !i.IsFinished);
    }

    /// <summary>Déjà en file (en attente ou en cours) : le bouton correspondant est grisé.</summary>
    public bool IsQueued(string ownerId, string url)
    {
        if (!TryParseQobuzUrl(url, out var canonical, out _, out _)) return false;
        lock (_gate) return _activeUrls.Contains(Key(ownerId, canonical));
    }

    /// <summary>Terminé avec succès : le bouton reste cliquable, avec une marque ✓.</summary>
    public bool IsDone(string ownerId, string url)
    {
        if (!TryParseQobuzUrl(url, out var canonical, out _, out _)) return false;
        lock (_gate) return _doneUrls.Contains(Key(ownerId, canonical));
    }

    /// <summary>
    /// Pistes de cet album déjà acquises par ce compte, parmi <paramref name="trackIds"/> (celles de sa
    /// liste dans la Recherche ou la Bibliothèque). Source : la bibliothèque, pour que les deux pages
    /// ne se contredisent pas, et qu'« Effacer les terminés » n'efface pas les marques ; un album
    /// retiré de la bibliothèque perd les siennes. S'y ajoutent les pistes seules de la file
    /// terminées avant la création de la bibliothèque, que la reprise n'a pas pu ranger.
    /// </summary>
    public IReadOnlySet<int> DoneTracksOf(string ownerId, string albumId, IReadOnlyCollection<int> trackIds)
    {
        var done = new HashSet<int>();
        if (trackIds.Count == 0) return done;
        var wanted = trackIds.ToHashSet();

        if (_library.FindAlbum(ownerId, albumId) is { } entry)
        {
            // Album repris entier : toutes ses pistes, identifiants inconnus.
            if (entry.AllTracks) return wanted;
            foreach (var id in entry.TrackIds)
                if (wanted.Contains(id)) done.Add(id);
        }

        lock (_gate)
        {
            if (_legacyTracks.TryGetValue(ownerId, out var legacy))
                foreach (var id in wanted)
                    if (legacy.Contains(id)) done.Add(id);
        }
        return done;
    }

    /// <summary>Piste déjà acquise, pour la mention des résultats de pistes de la Recherche : mêmes
    /// sources que <see cref="DoneTracksOf"/>. <paramref name="albumId"/> peut manquer.</summary>
    public bool IsTrackDone(string ownerId, string? albumId, int trackId)
    {
        if (!string.IsNullOrEmpty(albumId) && _library.FindAlbum(ownerId, albumId) is { } entry
            && (entry.AllTracks || entry.TrackIds.Contains(trackId)))
            return true;
        lock (_gate) return _legacyTracks.TryGetValue(ownerId, out var legacy) && legacy.Contains(trackId);
    }

    private static string Key(string ownerId, string url) => $"{ownerId}|{url}";

    // ─── Analyse d'URL ───

    /// <summary>Valide une URL Qobuz et la ramène à play.qobuz.com/{kind}/{refId}. Appelée à l'ajout :
    /// deux écritures de la même adresse (avec ou sans ?utm_source=…) donnent un seul élément.</summary>
    public static bool TryParseQobuzUrl(string? input, out string canonicalUrl, out string kind, out string refId)
    {
        canonicalUrl = ""; kind = ""; refId = "";
        if (string.IsNullOrWhiteSpace(input)) return false;

        var url = input.Trim();

        // Couper requête et fragment AVANT toute chose : QobuzUrlRegex se termine par [^\s]+$ et
        // les laisserait passer jusque dans l'identifiant, créant un doublon invisible.
        var cut = url.IndexOfAny(new[] { '?', '#' });
        if (cut >= 0) url = url[..cut];

        url = url.TrimEnd('/');
        if (url.EndsWith("/releases", StringComparison.OrdinalIgnoreCase))
            url = url[..^"/releases".Length];

        if (!QobuzUrlRegex.IsMatch(url)) return false;

        // Lien boutique (qobuz.com/fr-fr/album/nom/id) → lien lecteur
        var storeMatch = QobuzStoreLinkRegex.Match(url);
        if (storeMatch.Success)
        {
            var storeType = storeMatch.Groups["type"].Value;
            var storeId = storeMatch.Groups["id"].Value;
            if (storeType == "album") url = $"https://play.qobuz.com/album/{storeId}";
            else if (storeType == "interpreter") url = $"https://play.qobuz.com/artist/{storeId}";
        }

        var linkMatch = QobuzLinkIdGrabRegex.Match(url);
        if (!linkMatch.Success) return false;

        kind = linkMatch.Groups["type"].Value;
        refId = linkMatch.Groups["id"].Value;   // pour « user », contient des « / » (library/favorites/albums)
        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(refId)) return false;

        canonicalUrl = $"https://play.qobuz.com/{kind}/{refId}";
        return true;
    }

    // ─── Ajout à la file ───

    /// <param name="trackIds">Album seulement : pistes à télécharger, null pour l'album entier. Une
    /// sélection qui couvre toutes les pistes (<paramref name="trackTotal"/>) vaut l'album entier.</param>
    public EnqueueResult Enqueue(string ownerId, string url, string? label = null, string? subLabel = null, string? thumbnail = null,
        IReadOnlyList<int>? trackIds = null, int trackTotal = 0)
    {
        if (!TryParseQobuzUrl(url, out var canonical, out var kind, out var refId))
        {
            Log(ownerId, TranslatorFor(ownerId).T("log.invalidUrl", url));
            return EnqueueResult.InvalidUrl;
        }

        var selection = NormalizeSelection(kind, trackIds, trackTotal);
        // Une sélection vide ne demande rien : la page désactive alors son bouton, mais l'album
        // entier ne doit pas partir pour autant si l'appel arrive quand même.
        if (selection is { Count: 0 }) return EnqueueResult.InvalidUrl;
        var selectionTotal = selection == null ? 0 : trackTotal;

        EnqueueResult result;
        lock (_gate)
        {
            var existing = _queue.FirstOrDefault(i => i.OwnerId == ownerId
                && string.Equals(i.Url, canonical, StringComparison.OrdinalIgnoreCase));

            if (existing is { Status: QueueItemStatus.Pending } && existing.Kind == "album")
            {
                // Album en attente redemandé : les pistes demandées s'ajoutent à sa sélection, sans
                // doublon (l'unicité par URL tient) et sans changer de place ; au passage qu'il
                // attend aussi. Rien de nouveau (pistes déjà comprises) : « Déjà dans la file ».
                // Une fois démarré, l'élément ne change plus : la branche suivante refuse.
                var total = trackTotal > 0 ? trackTotal : existing.TrackTotal;
                var merged = UnionSelection(existing.TrackIds, selection, total);
                var pending = existing.PendingTrackIds == null
                    ? null
                    : UnionSelection(existing.PendingTrackIds, selection, total);
                if (pending != null && SameSelection(pending, merged)) pending = null;

                if (SameSelection(existing.TrackIds, merged) && SameSelection(existing.PendingTrackIds, pending))
                {
                    result = EnqueueResult.AlreadyQueued;
                }
                else
                {
                    existing.TrackIds = merged;
                    existing.TrackTotal = merged == null ? 0 : total;
                    existing.PendingTrackIds = pending;
                    if (!string.IsNullOrWhiteSpace(label)) existing.Label = label!;
                    if (!string.IsNullOrWhiteSpace(subLabel)) existing.SubLabel = subLabel;
                    if (!string.IsNullOrWhiteSpace(thumbnail)) existing.Thumbnail = thumbnail;
                    MarkQueueDirtyLocked(ownerId);
                    result = EnqueueResult.Updated;
                }
            }
            else if (existing is { IsFinished: false })
            {
                result = EnqueueResult.AlreadyQueued;
            }
            else if (existing != null)
            {
                // Déjà traité : le remettre en attente en fin de file plutôt que d'en créer un
                // doublon, sinon l'unicité par URL ne tiendrait plus.
                existing.Status = QueueItemStatus.Pending;
                existing.Error = null;
                existing.StartedAt = null;
                existing.FinishedAt = null;
                existing.EnqueuedAt = DateTime.UtcNow;
                if (existing.Kind == "album")
                {
                    // La sélection affichée cumule toutes les demandes ; ce passage-ci ne prend que
                    // les pistes demandées maintenant, dans le même dossier que les précédentes.
                    var total = trackTotal > 0 ? trackTotal : existing.TrackTotal;
                    var merged = UnionSelection(existing.TrackIds, selection, total);
                    existing.TrackIds = merged;
                    existing.TrackTotal = merged == null ? 0 : total;
                    existing.PendingTrackIds = selection == null || SameSelection(selection, merged) ? null : selection;
                }
                if (!string.IsNullOrWhiteSpace(label)) existing.Label = label!;
                if (!string.IsNullOrWhiteSpace(subLabel)) existing.SubLabel = subLabel;
                if (!string.IsNullOrWhiteSpace(thumbnail)) existing.Thumbnail = thumbnail;
                _queue.Remove(existing);
                _queue.Add(existing);
                ReindexLocked(ownerId);
                result = EnqueueResult.Requeued;
            }
            else
            {
                _queue.Add(new QueueItem
                {
                    OwnerId = ownerId,
                    Url = canonical,
                    Kind = kind,
                    RefId = refId,
                    Label = string.IsNullOrWhiteSpace(label) ? canonical : label!,
                    SubLabel = subLabel,
                    Thumbnail = thumbnail,
                    TrackIds = selection,
                    TrackTotal = selectionTotal,
                    // Vide plutôt que null : null désigne un album entier repris d'un fichier antérieur.
                    DoneTrackIds = kind is "album" or "track" ? Array.Empty<int>() : null
                });
                ReindexLocked(ownerId);
                result = EnqueueResult.Added;
            }

            if (result is EnqueueResult.Added or EnqueueResult.Requeued)
            {
                // Un ajout ou « relancer » lève le blocage d'abonnement pour retenter une fois, sinon une file
                // bloquée n'aurait aucune issue. Si les droits manquent toujours, elle se rebloque aussitôt.
                _subscriptionBlocked = false;
                StartLaneLocked(ownerId);
            }
        }

        // Hors verrou : un abonné Blazor poste sur le dispatcher de son circuit, lever l'événement
        // sous _gate inviterait l'interblocage.
        if (result != EnqueueResult.AlreadyQueued) RaiseQueueChanged(ownerId);
        return result;
    }

    /// <summary>Null (album entier) hors album, sans sélection, ou quand toutes les pistes sont cochées :
    /// un album entièrement coché reste un album ordinaire. Doublons retirés.</summary>
    private static IReadOnlyList<int>? NormalizeSelection(string kind, IReadOnlyList<int>? trackIds, int trackTotal)
    {
        if (kind != "album" || trackIds == null) return null;
        var distinct = trackIds.Distinct().ToList();
        if (trackTotal > 0 && distinct.Count >= trackTotal) return null;
        return distinct;
    }

    /// <summary>Union de deux sélections ; null (album entier) l'emporte, et une union qui couvre toutes
    /// les pistes (<paramref name="trackTotal"/>) redevient l'album entier, comme dans
    /// <see cref="NormalizeSelection"/>.</summary>
    private static IReadOnlyList<int>? UnionSelection(IReadOnlyList<int>? a, IReadOnlyList<int>? b, int trackTotal)
    {
        if (a == null || b == null) return null;
        var union = a.Concat(b).Distinct().ToList();
        return trackTotal > 0 && union.Count >= trackTotal ? null : union;
    }

    private static bool SameSelection(IReadOnlyList<int>? a, IReadOnlyList<int>? b) =>
        a == null || b == null ? a == null && b == null : a.Count == b.Count && a.ToHashSet().SetEquals(b);

    public (int added, int requeued, int duplicates, int invalid) EnqueueMany(string ownerId, IEnumerable<QueueRequest> requests)
    {
        int added = 0, requeued = 0, duplicates = 0, invalid = 0;
        foreach (var r in requests)
        {
            switch (Enqueue(ownerId, r.Url, r.Label, r.SubLabel, r.Thumbnail, r.TrackIds, r.TrackTotal))
            {
                case EnqueueResult.Added: added++; break;
                case EnqueueResult.Requeued:
                case EnqueueResult.Updated: requeued++; break;
                case EnqueueResult.AlreadyQueued: duplicates++; break;
                default: invalid++; break;
            }
        }
        return (added, requeued, duplicates, invalid);
    }

    // ─── Gestes ───
    // Chacun vérifie le propriétaire ici, pas seulement à l'écran.

    /// <summary>Saute l'album courant à l'intérieur de l'élément en cours (un artiste en compte
    /// souvent des dizaines). L'élément, lui, poursuit.</summary>
    public void SkipCurrent(string ownerId)
    {
        lock (_gate)
            if (_lanes.TryGetValue(ownerId, out var lane)) lane.SkipCurrent = true;
    }

    /// <summary>Abandonne l'élément en cours de cet utilisateur dans son entier ; son worker enchaîne
    /// sur le suivant. Les files des autres ne sont pas touchées.</summary>
    public void CancelCurrent(string ownerId)
    {
        CancellationTokenSource? cts;
        lock (_gate) cts = _lanes.TryGetValue(ownerId, out var lane) ? lane.ItemCts : null;
        try { cts?.Cancel(); } catch (ObjectDisposedException) { }
    }

    /// <summary>Purge les éléments en attente. Celui qui tourne va au bout — c'est la différence
    /// avec « ANNULER », et elle est volontaire.</summary>
    public void ClearPending(string ownerId)
    {
        bool changed;
        lock (_gate)
        {
            changed = _queue.RemoveAll(i => i.OwnerId == ownerId && i.Status == QueueItemStatus.Pending) > 0;
            if (changed) ReindexLocked(ownerId);
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

    public void ClearFinished(string ownerId)
    {
        bool changed;
        lock (_gate)
        {
            changed = _queue.RemoveAll(i => i.OwnerId == ownerId && i.IsFinished) > 0;
            if (changed) ReindexLocked(ownerId);
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

    public void Remove(string ownerId, string itemId)
    {
        bool changed;
        lock (_gate)
        {
            // L'élément en cours ne se retire pas : il faut d'abord l'annuler.
            changed = _queue.RemoveAll(i => i.Id == itemId && i.OwnerId == ownerId
                                            && i.Status != QueueItemStatus.Running) > 0;
            if (changed) ReindexLocked(ownerId);
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

    public void MoveUp(string ownerId, string itemId) => Move(ownerId, itemId, -1);
    public void MoveDown(string ownerId, string itemId) => Move(ownerId, itemId, +1);

    private void Move(string ownerId, string itemId, int direction)
    {
        bool changed = false;
        lock (_gate)
        {
            var idx = _queue.FindIndex(i => i.Id == itemId && i.OwnerId == ownerId);
            if (idx >= 0 && _queue[idx].Status == QueueItemStatus.Pending)
            {
                // Échange seulement avec un autre élément en attente du même utilisateur : les autres
                // gardent leur place, sinon l'ordre affiché sauterait sans raison visible.
                var target = idx + direction;
                while (target >= 0 && target < _queue.Count
                       && !(_queue[target].OwnerId == ownerId && _queue[target].Status == QueueItemStatus.Pending))
                    target += direction;

                if (target >= 0 && target < _queue.Count)
                {
                    (_queue[idx], _queue[target]) = (_queue[target], _queue[idx]);
                    changed = true;   // l'ordre change, pas les statuts : pas de réindexation
                    MarkQueueDirtyLocked(ownerId);
                }
            }
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

    public void Retry(string ownerId, string itemId)
    {
        bool changed = false;
        lock (_gate)
        {
            var item = _queue.FirstOrDefault(i => i.Id == itemId && i.OwnerId == ownerId);
            if (item is { IsFinished: true })
            {
                item.Status = QueueItemStatus.Pending;
                item.Error = null;
                // Toute la sélection cumulée, pas seulement les pistes du dernier passage. Les pistes
                // déjà acquises (DoneTrackIds) restent marquées : leurs fichiers sont sur le disque.
                item.PendingTrackIds = null;
                item.StartedAt = null;
                item.FinishedAt = null;
                item.EnqueuedAt = DateTime.UtcNow;
                _queue.Remove(item);
                _queue.Add(item);
                ReindexLocked(ownerId);
                // « Relancer » est le geste naturel après un renouvellement d'abonnement : il lève
                // le blocage, sans quoi le clic resterait sans effet.
                _subscriptionBlocked = false;
                StartLaneLocked(ownerId);
                changed = true;
            }
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

    public void ClearLog(string ownerId)
    {
        Lane? lane;
        lock (_gate)
        {
            if (_lanes.TryGetValue(ownerId, out lane)) lane.Log.Clear();
            // Sous _gate, comme les ajouts : une ligne écrite juste avant l'effacement ne peut pas
            // reparaître après lui dans le fichier.
            _logStore.Clear(ownerId);
        }
        if (lane != null) RaiseProgress(lane, force: true);
    }

    /// <summary>
    /// Reprend les files bloquées faute d'abonnement, après actualisation du compte dans les
    /// Paramètres ; sans cela, il faudrait relancer chaque élément. Le compte étant partagé, toutes
    /// les files repartent.
    /// </summary>
    public void ResumeAfterSubscriptionBlock()
    {
        bool wasBlocked;
        lock (_gate)
        {
            wasBlocked = _subscriptionBlocked;
            _subscriptionBlocked = false;

            if (wasBlocked) StartPendingLanesLocked();
        }

        if (wasBlocked) RaiseQueueChanged(null);
    }

    /// <summary>
    /// À la suppression d'un compte : ses éléments disparaissent, celui en cours est annulé (il quitte
    /// la file à sa fin), son journal est vidé, et ses fichiers de journal, de file et de bibliothèque
    /// sont supprimés. Les fichiers déjà téléchargés ne sont pas touchés.
    /// </summary>
    public void RemoveAllFor(string ownerId)
    {
        CancellationTokenSource? cts = null;
        lock (_gate)
        {
            _queue.RemoveAll(i => i.OwnerId == ownerId && i.Status != QueueItemStatus.Running);
            ReindexLocked(ownerId);
            if (_lanes.TryGetValue(ownerId, out var lane))
            {
                cts = lane.ItemCts;
                lane.Log.Clear();
            }
            _logStore.Delete(ownerId);
        }
        try { cts?.Cancel(); } catch (ObjectDisposedException) { }
        // Sans attendre la rafale suivante : la file du compte ne doit pas lui survivre.
        SaveQueues();
        _library.RemoveAllFor(ownerId);
        RaiseQueueChanged(ownerId);
    }

    // ─── Mécanique interne ───

    /// <summary>À appeler sous _gate après toute mutation de statut ou de composition de la file de
    /// ce compte : index reconstruits, et file du compte enregistrée à la prochaine rafale.</summary>
    private void ReindexLocked(string ownerId)
    {
        RebuildIndexesLocked();
        MarkQueueDirtyLocked(ownerId);
    }

    /// <summary>Reconstruire les index plutôt que d'y appliquer des deltas : un parcours de quelques
    /// milliers d'éléments à chaque changement d'état reste négligeable, et un index dérivé ne peut
    /// alors pas diverger de sa source. Ils couvrent tous les éléments gardés, affichés ou non.</summary>
    private void RebuildIndexesLocked()
    {
        _activeUrls.Clear();
        _doneUrls.Clear();
        _legacyTracks.Clear();
        var cutoffs = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        foreach (var it in _queue)
        {
            if (!it.IsFinished) _activeUrls.Add(Key(it.OwnerId, it.Url));
            else if (it.Status == QueueItemStatus.Completed) _doneUrls.Add(Key(it.OwnerId, it.Url));

            if (it.Kind == "track" && it.IsFinished && it.DoneTrackIds is { Count: > 0 } acquired)
            {
                // Verrou de la bibliothèque pris sous _gate : elle n'appelle jamais ce service.
                if (!cutoffs.TryGetValue(it.OwnerId, out var cutoff))
                    cutoffs[it.OwnerId] = cutoff = _library.ImportedAt(it.OwnerId);
                if ((it.FinishedAt ?? it.EnqueuedAt) > cutoff) continue;
                if (!_legacyTracks.TryGetValue(it.OwnerId, out var set))
                    _legacyTracks[it.OwnerId] = set = new HashSet<int>();
                set.UnionWith(acquired);
            }
        }
    }

    private Lane LaneLocked(string ownerId)
    {
        if (!_lanes.TryGetValue(ownerId, out var lane))
        {
            lane = new Lane(ownerId);
            _lanes[ownerId] = lane;
        }
        return lane;
    }

    /// <summary>
    /// Démarre le worker de cette file à la demande. Sous _gate, comme son retrait dans
    /// <see cref="LaneLoopAsync"/> : un ajout ne peut pas tomber sur un worker sur le départ et
    /// rester sans personne pour le traiter.
    /// </summary>
    private void StartLaneLocked(string ownerId)
    {
        var lane = LaneLocked(ownerId);
        lane.Worker ??= Task.Run(() => LaneLoopAsync(lane));
    }

    private LocalizationService.Translator TranslatorFor(string ownerId) =>
        _loc.In(_users.Find(ownerId)?.UiLanguage);

    /// <summary>Mute le statut sous verrou puis notifie hors verrou. Toutes les transitions passent
    /// par ici, c'est ce qui garantit que les index restent cohérents.</summary>
    private void SetStatus(QueueItem item, QueueItemStatus status, string? error = null)
    {
        // Hors verrou (UserStore a le sien) : l'élément en cours d'un compte supprimé (RemoveAllFor)
        // quitte la file à sa fin, ou à l'arrêt de l'application, au lieu d'y rester sans propriétaire,
        // et son fichier avec lui.
        var orphan = status != QueueItemStatus.Running && _users.Find(item.OwnerId) == null;

        lock (_gate)
        {
            item.Status = status;
            item.Error = error;
            if (item.IsFinished)
            {
                item.FinishedAt = DateTime.UtcNow;
                // Fin du passage : le suivant reprendra toute la sélection, sauf nouvelle demande.
                // Gardé à l'arrêt de l'application (retour en attente) : la reprise refait le même.
                item.PendingTrackIds = null;
                TrimFinishedLocked(item.OwnerId);
            }
            if (orphan) _queue.Remove(item);
            ReindexLocked(item.OwnerId);
        }
        RaiseQueueChanged(item.OwnerId);
    }

    /// <summary>Garde au plus <see cref="QueueMaxFinished"/> éléments terminés, en échec ou annulés pour
    /// ce compte : les plus anciens partent. Les éléments en attente ne sont jamais touchés.</summary>
    private void TrimFinishedLocked(string ownerId)
    {
        var finished = _queue.Where(i => i.OwnerId == ownerId && i.IsFinished).ToList();
        if (finished.Count <= QueueMaxFinished) return;

        var drop = finished.OrderBy(i => i.FinishedAt ?? i.EnqueuedAt)
                           .Take(finished.Count - QueueMaxFinished)
                           .ToHashSet();
        _queue.RemoveAll(drop.Contains);
    }

    // ─── Enregistrement de la file ───

    private void MarkQueueDirtyLocked(string ownerId)
    {
        _dirtyQueues.Add(ownerId);
        ScheduleQueueSave();
    }

    /// <summary>Un seul enregistrement programmé à la fois ; les changements survenus d'ici là partent
    /// avec lui. Sans verrou : peut être appelé sous _gate.</summary>
    private void ScheduleQueueSave()
    {
        if (Interlocked.Exchange(ref _queueSaveScheduled, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(QueueSaveDelay, _appCt); }
            catch (OperationCanceledException) { }
            // Remis à zéro avant l'instantané : un changement qui suit en programme un autre.
            Interlocked.Exchange(ref _queueSaveScheduled, 0);
            SaveQueues();
        });
    }

    /// <summary>Écrit la file des comptes qui ont changé. L'instantané est pris sous _gate, l'écriture
    /// se fait hors de lui. Une file vide supprime le fichier du compte.</summary>
    private void SaveQueues()
    {
        lock (_queueSaveGate)
        {
            List<(string Owner, List<QueueFileEntry> Entries)> snapshots;
            lock (_gate)
            {
                var owners = _dirtyQueues.ToList();
                _dirtyQueues.Clear();
                snapshots = owners
                    .Select(o => (o, _queue.Where(i => i.OwnerId == o).Select(QueueFileEntry.From).ToList()))
                    .ToList();
            }
            foreach (var (owner, entries) in snapshots)
                _queueStore.Write(owner, entries);
        }
    }

    private void RaiseProgress(Lane lane, bool force = false)
    {
        // Sans étranglement, chaque bloc de 80 Ko redessinerait la page. Par file : deux
        // téléchargements simultanés ne se volent pas leurs rafraîchissements.
        if (!force && Environment.TickCount64 - lane.LastProgressTick < 200) return;
        lane.LastProgressTick = Environment.TickCount64;
        RaiseSafely(OnProgressChanged, lane.OwnerId, nameof(OnProgressChanged));
    }

    private void RaiseQueueChanged(string? ownerId) => RaiseSafely(OnQueueChanged, ownerId, nameof(OnQueueChanged));

    /// <summary>
    /// Invoque chaque abonné séparément en absorbant ses exceptions : un circuit Blazor fermé lève
    /// ObjectDisposedException, et une exception remontée tuerait le worker ou ferait échouer
    /// l'élément. Un onglet mort ne prive pas les autres de leur notification.
    /// </summary>
    private void RaiseSafely(Action<string?>? handler, string? ownerId, string name)
    {
        if (handler == null) return;
        foreach (var d in handler.GetInvocationList())
        {
            try { ((Action<string?>)d)(ownerId); }
            catch (Exception ex) { _logger.LogDebug(ex, "{Event}: un abonné a levé une exception", name); }
        }
    }

    /// <summary>Purge par tranches de 400 lignes, moins coûteuse qu'un décalage à chaque ajout ; pas
    /// d'autre effacement automatique. Sous _gate : l'ordre des écritures demandées au fichier est
    /// celui des lignes en mémoire.</summary>
    private void AppendLogLocked(Lane lane, string msg)
    {
        lane.Log.Add(msg);
        if (lane.Log.Count > LogMaxLines)
        {
            lane.Log.RemoveRange(0, LogTrimLines);
            // Le fichier suit la purge, réécrit d'un bloc : il ne grossit jamais au-delà de la limite.
            _logStore.Replace(lane.OwnerId, lane.Log.ToList());
        }
        else
        {
            _logStore.Append(lane.OwnerId, msg);
        }
    }

    private void Log(string ownerId, string msg)
    {
        Lane lane;
        lock (_gate)
        {
            lane = LaneLocked(ownerId);
            AppendLogLocked(lane, msg);
        }
        RaiseProgress(lane, force: true);
    }

    private void Log(ItemRun run, string msg) => Log(run.Lane.OwnerId, msg);

    private void UpdateProgress(ItemRun run, int percent, string status, string currentItem = "", int step = 0, int steps = 0)
    {
        run.Progress.Percent = percent;
        run.Progress.Status = status;
        // Remis à zéro par tout appel qui ne parle pas de pistes : des segments restés d'un album
        // précédent ne doivent pas s'afficher sous une discographie.
        run.Progress.Step = step;
        run.Progress.Steps = steps;
        if (!string.IsNullOrEmpty(currentItem)) run.Progress.CurrentItem = currentItem;
        RaiseProgress(run.Lane, force: true);
    }

    // ─── Worker ───

    /// <summary>Traite un par un les éléments en attente de son propriétaire, puis se retire.</summary>
    private async Task LaneLoopAsync(Lane lane)
    {
        var processedAny = false;

        while (true)
        {
            var l = TranslatorFor(lane.OwnerId);
            QueueItem? item;
            var drained = false;

            lock (_gate)
            {
                // Abonnement manquant : on s'arrête ici et les éléments suivants restent en
                // attente, prêts à repartir si l'abonnement est renouvelé.
                item = _appCt.IsCancellationRequested || _subscriptionBlocked
                    ? null
                    : _queue.FirstOrDefault(i => i.OwnerId == lane.OwnerId && i.Status == QueueItemStatus.Pending);

                if (item != null)
                {
                    item.Status = QueueItemStatus.Running;
                    item.StartedAt = DateTime.UtcNow;
                    ReindexLocked(lane.OwnerId);
                }
                else
                {
                    // Retrait sous le verrou même qui sert au démarrage (StartLaneLocked) : un ajout
                    // concurrent voit soit ce worker encore inscrit — et c'est lui qui le traitera au
                    // tour suivant —, soit plus aucun, et il en démarre un.
                    lane.Worker = null;

                    // File vidée : remettre la progression au repos, sinon le dernier album resterait affiché.
                    // Sous le verrou : un worker redémarré entre-temps verrait sinon sa progression effacée.
                    if (processedAny && !_appCt.IsCancellationRequested)
                    {
                        var p = lane.Progress;
                        p.IsRunning = false;
                        p.IsComplete = true;
                        p.CurrentQueueItemId = null;
                        p.CurrentAlbum = null;
                        p.CurrentItem = "";
                        p.Speed = "";
                        p.Percent = 0;
                        p.Status = "";
                        AppendLogLocked(lane, _subscriptionBlocked
                            ? l["log.queueBlockedNoSubscription"]
                            : l["log.queueDrained"]);
                        drained = true;
                    }
                }
            }

            if (item == null)
            {
                // Hors verrou, comme toujours pour les événements.
                if (drained)
                {
                    RaiseProgress(lane, force: true);
                    RaiseQueueChanged(lane.OwnerId);
                }
                return;
            }

            processedAny = true;
            RaiseQueueChanged(lane.OwnerId);

            try
            {
                await RunItemAsync(lane, item);
            }
            catch (Exception ex)
            {
                // Filet de sécurité : le worker ne meurt jamais sur l'échec d'un élément,
                // sans quoi toute la file resterait bloquée en attente pour toujours.
                _logger.LogError(ex, "Queue worker: unhandled failure on {Url}", item.Url);
                try { SetStatus(item, QueueItemStatus.Failed, ex.Message); } catch { }
            }
        }
    }

    private async Task RunItemAsync(Lane lane, QueueItem item)
    {
        var owner = _users.Find(item.OwnerId);
        if (owner == null)
        {
            // Compte supprimé entre l'ajout et le traitement : personne ne verra plus cet élément.
            SetStatus(item, QueueItemStatus.Cancelled);
            return;
        }

        var l = _loc.In(owner.UiLanguage);

        // Culture du propriétaire pour tout ce qui suit — vitesse, dates des messages : le worker
        // hérite sinon de celle de la requête qui l'a démarré, qui peut être celle d'un autre
        // utilisateur. Le changement ne vaut que pour cette méthode et ce qu'elle attend.
        CultureInfo.CurrentCulture = l.Culture;
        CultureInfo.CurrentUICulture = l.Culture;

        // Lié au jeton applicatif : l'arrêt du conteneur interrompt le téléchargement au lieu
        // d'attendre le délai de grâce de docker stop.
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_appCt);
        lane.ItemCts = cts;
        lane.SkipCurrent = false;

        var run = new ItemRun(lane, owner.Settings, l, cts.Token);

        var p = lane.Progress;
        p.IsRunning = true;
        p.IsComplete = false;
        p.Percent = 0;
        p.Speed = "";
        p.CurrentAlbum = null;
        p.CurrentItem = item.Label;
        p.CurrentQueueItemId = item.Id;
        RaiseProgress(lane, force: true);

        // Séparateur par élément : le journal n'est jamais effacé automatiquement.
        Log(run, l.T("log.queueItemStart", item.Label));

        try
        {
            Log(run, l["log.checkingLink"]);

            switch (item.Kind)
            {
                case "album":
                    // Lu après le passage en cours : Enqueue ne touche plus la sélection à partir de là.
                    // Pistes de ce passage, à défaut toute la sélection cumulée. Les pistes acquises
                    // sont retenues dans l'élément au fil du passage.
                    await DownloadAlbumAsync(run, item.RefId, item.PendingTrackIds ?? item.TrackIds, item);
                    break;
                case "track":
                    await DownloadSingleTrackAsync(run, item.RefId, item);
                    break;
                case "playlist":
                    await DownloadPlaylistAsync(run, item.RefId);
                    break;
                case "artist":
                    await DownloadArtistAsync(run, item.RefId);
                    break;
                case "label":
                    await DownloadLabelAsync(run, item.RefId);
                    break;
                case "user":
                    if (item.RefId.Contains("albums"))
                        await DownloadFavoritesAlbumsAsync(run);
                    else if (item.RefId.Contains("tracks"))
                        await DownloadFavoritesTracksAsync(run);
                    else if (item.RefId.Contains("artists"))
                        await DownloadFavoritesArtistsAsync(run);
                    else
                        throw new NotSupportedException(l["log.unsupportedUserLink"]);
                    break;
                default:
                    throw new NotSupportedException(l.T("log.unsupportedLinkType", item.Kind));
            }

            Log(run, l["log.complete"]);
            SetStatus(item, QueueItemStatus.Completed);
        }
        catch (Exception) when (_appCt.IsCancellationRequested)
        {
            // Arrêt de l'application (docker stop, mise à jour de l'image) : l'élément n'a ni échoué
            // ni été annulé par l'utilisateur. Il repasse en attente, à sa place, et reprendra depuis
            // le début au démarrage suivant. Rien au journal : le processus s'éteint.
            lock (_gate) item.StartedAt = null;
            SetStatus(item, QueueItemStatus.Pending);
        }
        catch (OperationCanceledException)
        {
            // Annulation utilisateur : on le signale et on enchaîne.
            Log(run, l["log.aborted"]);
            SetStatus(item, QueueItemStatus.Cancelled);
        }
        catch (SubscriptionRequiredException ex)
        {
            // Rien à réessayer : ce n'est pas un incident réseau mais un droit manquant. On bloque
            // toutes les files ici, avant que les éléments suivants ne répètent le même échec.
            lock (_gate) _subscriptionBlocked = true;
            Log(run, l.T("log.error", ex.Message));
            _logger.LogWarning("Download blocked, account has no streaming rights: {Url}", item.Url);
            SetStatus(item, QueueItemStatus.Failed, ex.Message);
        }
        catch (Exception ex)
        {
            Log(run, l.T("log.error", ex.Message));
            _logger.LogError(ex, "Download failed for {Url}", item.Url);
            SetStatus(item, QueueItemStatus.Failed, ex.Message);
        }
        finally
        {
            lane.ItemCts = null;
            cts.Dispose();
            p.CurrentQueueItemId = null;
            p.CurrentAlbum = null;
            p.Speed = "";
            RaiseProgress(lane, force: true);
        }
    }

    // ─── Album ───

    /// <param name="only">Pistes cochées dans la Recherche, null pour toutes. Les autres sont ignorées ;
    /// dossiers, modèles, pochette, tags et bonus restent ceux de l'album, et chaque fichier garde
    /// son vrai numéro de piste.</param>
    /// <param name="record">Élément « album » de la file, qui retient les pistes acquises ; null quand
    /// l'album fait partie d'une discographie, d'un label ou des favoris.</param>
    private async Task DownloadAlbumAsync(ItemRun run, string albumId, IReadOnlyCollection<int>? only = null,
        QueueItem? record = null)
    {
        var album = await _api.GetAlbumFullAsync(albumId);
        run.Progress.CurrentAlbum = album;

        var s = run.Settings;
        if (!album.Streamable && s.StreamableCheck)
        {
            Log(run, run.L["log.notStreamable"]);
            return;
        }

        // Qobuz renvoie parfois une fiche d'album sans aucune piste, puis la bonne quelques minutes
        // plus tard. Sans ce test, l'élément finissait « terminé » sur un dossier ne contenant que
        // la pochette, sans une ligne au journal. Testé avant de créer le dossier : rien n'est écrit
        // sur le disque. L'exception fait échouer l'élément ; dans une discographie, elle est
        // consignée comme l'échec de cet album, et les suivants continuent.
        var tracks = album.Tracks?.Items ?? new List<QobuzTrack>();
        if (tracks.Count == 0)
            throw new InvalidOperationException(run.L["log.albumNoTracks"]);

        if (only != null)
        {
            var wanted = only.ToHashSet();
            var albumTotal = tracks.Count;
            tracks = tracks.Where(t => wanted.Contains(t.Id)).ToList();
            // Les identifiants viennent de la liste affichée dans la Recherche : aucun ne peut
            // manquer, sauf si Qobuz a changé l'album entre la sélection et le téléchargement.
            if (tracks.Count == 0)
                throw new InvalidOperationException(run.L["log.selectionNotFound"]);
            Log(run, run.L.P("log.selection", tracks.Count, albumTotal));
        }

        var downloadPath = _templates.CreatePath(s.DownloadLocation, s.ArtistTemplate, s.AlbumTemplate, null, album, null, null, s);
        Directory.CreateDirectory(downloadPath);

        await DownloadArtworkAsync(run, downloadPath, album);

        int total = tracks.Count;

        for (int i = 0; i < total; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            if (run.Lane.SkipCurrent) { run.Lane.SkipCurrent = false; Log(run, run.L["log.albumSkipped"]); break; }

            var track = tracks[i];
            UpdateProgress(run, (int)((double)i / total * 100), run.L.T("download.status.track", i + 1, total), _templates.FormatTrackTitle(track), step: i, steps: total);

            try
            {
                var trackInfo = await _api.GetTrackAsync(track.Id.ToString());
                if (trackInfo == null) { Log(run, run.L.T("log.trackUnavailable", track.TrackNumber)); continue; }
                if (!trackInfo.Streamable && s.StreamableCheck) { Log(run, run.L.T("log.trackNotStreamable", track.TrackNumber)); continue; }

                await DownloadTrackToFileAsync(run, "album", album, trackInfo, downloadPath, null);
                // Retour normal : fichier écrit, ou déjà présent en mode « ignorer ». Une piste en
                // échec lève, n'est pas retenue, et l'album continue avec la suivante. La
                // bibliothèque la retient pour tous les chemins : album, discographie, label, favoris.
                RecordTrackDone(record, track.Id);
                _library.RecordAlbumTrack(run.Lane.OwnerId, album, track.Id);
            }
            catch (OperationCanceledException) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex) { Log(run, run.L.T("log.trackFailed", track.Id, ex.Message)); }
        }

        if (s.DownloadGoodies && album.Goodies != null)
        {
            foreach (var goody in album.Goodies)
            {
                if (goody.FileFormatId == 52 || string.IsNullOrEmpty(goody.Url)) continue;
                await DownloadGoodyAsync(run, downloadPath, album, goody);
            }
        }

        DeleteTempArtwork(run);
    }

    // ─── Single Track ───

    /// <param name="record">Élément « piste » de la file, qui retient la piste une fois acquise ; null
    /// pour les pistes favorites.</param>
    private async Task DownloadSingleTrackAsync(ItemRun run, string trackId, QueueItem? record = null)
    {
        var track = await _api.GetTrackAsync(trackId);
        if (track == null) { Log(run, run.L["log.trackNotFound"]); return; }

        QobuzAlbum? album = null;
        if (track.Album != null)
            album = await _api.GetAlbumFullAsync(track.Album.Id);

        if (album == null) { Log(run, run.L["log.albumInfoUnavailable"]); return; }
        run.Progress.CurrentAlbum = album;

        var s = run.Settings;
        var downloadPath = _templates.CreatePath(s.DownloadLocation, s.ArtistTemplate, s.AlbumTemplate, null, album, track, null, s);
        Directory.CreateDirectory(downloadPath);

        await DownloadArtworkAsync(run, downloadPath, album);
        await DownloadTrackToFileAsync(run, "track", album, track, downloadPath, null);
        RecordTrackDone(record, track.Id);
        // Rangée dans son album, pour une piste seule comme pour une piste favorite.
        _library.RecordAlbumTrack(run.Lane.OwnerId, album, track.Id);
        DeleteTempArtwork(run);
    }

    /// <summary>
    /// Retient une piste acquise pendant le passage de cet élément, aussitôt, sans attendre la fin du
    /// passage : un arrêt ou une annulation en cours d'album ne perd pas les pistes déjà là, et la
    /// liste des pistes ouverte dans la Recherche les marque au fur et à mesure.
    /// </summary>
    private void RecordTrackDone(QueueItem? item, int trackId)
    {
        if (item == null) return;
        lock (_gate)
        {
            var done = item.DoneTrackIds;
            // null : album entier déjà acquis (repris d'un fichier antérieur), rien à ajouter.
            if (done == null || done.Contains(trackId)) return;
            item.DoneTrackIds = done.Append(trackId).ToList();
            MarkQueueDirtyLocked(item.OwnerId);
        }
        RaiseQueueChanged(item.OwnerId);
    }

    // ─── Playlist ───

    private async Task DownloadPlaylistAsync(ItemRun run, string playlistId)
    {
        var playlist = await _api.GetPlaylistFullAsync(playlistId);
        var tracks = playlist.Tracks?.Items ?? new List<QobuzTrack>();
        int total = tracks.Count;
        var s = run.Settings;

        for (int i = 0; i < total; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            var item = tracks[i];
            UpdateProgress(run, (int)((double)i / total * 100), run.L.T("download.status.track", i + 1, total), step: i, steps: total);

            try
            {
                if (s.UseItemPosInPlaylist) item.TrackNumber = item.Position;

                var trackInfo = await _api.GetTrackAsync(item.Id.ToString());
                if (trackInfo == null) continue;

                QobuzAlbum? album = trackInfo.Album != null ? await _api.GetAlbumFullAsync(trackInfo.Album.Id) : null;
                if (album == null) continue;
                run.Progress.CurrentAlbum = album;

                var downloadPath = _templates.CreatePath(s.DownloadLocation, s.ArtistTemplate, s.AlbumTemplate, s.PlaylistTemplate, album, item, playlist, s);
                Directory.CreateDirectory(downloadPath);

                await DownloadArtworkAsync(run, downloadPath, album);
                await DownloadTrackToFileAsync(run, "playlist", album, item, downloadPath, playlist);
                // Comptée pour la playlist, dont elle rejoint le dossier, pas pour son album.
                _library.RecordPlaylistTrack(run.Lane.OwnerId, playlist, item.Id);
                DeleteTempArtwork(run);
            }
            catch (OperationCanceledException) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex) { Log(run, run.L.T("log.playlistTrackFailed", item.Id, ex.Message)); }
        }
    }

    // ─── Artist ───

    private async Task DownloadArtistAsync(ItemRun run, string artistId)
    {
        var artist = await _api.GetArtistFullAsync(artistId);
        var albums = artist.Albums?.Items ?? new List<QobuzAlbum>();
        int total = albums.Count;

        for (int i = 0; i < total; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            if (run.Lane.SkipCurrent) { run.Lane.SkipCurrent = false; Log(run, run.L["log.albumSkipped"]); continue; }

            UpdateProgress(run, (int)((double)i / total * 100), run.L.T("download.status.album", i + 1, total), albums[i].Title);
            try { await DownloadAlbumAsync(run, albums[i].Id); }
            catch (OperationCanceledException) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex) { Log(run, run.L.T("log.albumFailed", albums[i].Id, ex.Message)); }
        }
    }

    // ─── Label ───

    private async Task DownloadLabelAsync(ItemRun run, string labelId)
    {
        var label = await _api.GetLabelAsync(labelId);
        if (label?.Albums?.Items == null) { Log(run, run.L["log.labelNotFound"]); return; }

        var albums = label.Albums.Items;
        int total = albums.Count;

        for (int i = 0; i < total; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            if (run.Lane.SkipCurrent) { run.Lane.SkipCurrent = false; continue; }

            UpdateProgress(run, (int)((double)i / total * 100), run.L.T("download.status.album", i + 1, total), albums[i].Title);
            try { await DownloadAlbumAsync(run, albums[i].Id); }
            catch (OperationCanceledException) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex) { Log(run, run.L.T("log.albumFailed", albums[i].Id, ex.Message)); }
        }
    }

    // ─── Favorites ───
    // Favoris du compte Qobuz, donc de l'instance : l'identifiant vient des réglages partagés.

    private async Task DownloadFavoritesAlbumsAsync(ItemRun run)
    {
        var favs = await _api.GetFavoritesAsync(_settings.Settings.UserId, "albums");
        if (favs?.Albums?.Items == null) return;

        var albums = favs.Albums.Items;
        int total = albums.Count;
        for (int i = 0; i < total; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            UpdateProgress(run, (int)((double)i / total * 100), run.L.T("download.status.favAlbum", i + 1, total));
            try { await DownloadAlbumAsync(run, albums[i].Id); }
            catch (OperationCanceledException) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex) { Log(run, run.L.T("log.favAlbumFailed", albums[i].Id, ex.Message)); }
        }
    }

    private async Task DownloadFavoritesTracksAsync(ItemRun run)
    {
        var favs = await _api.GetFavoritesAsync(_settings.Settings.UserId, "tracks");
        if (favs?.Tracks?.Items == null) return;

        var tracks = favs.Tracks.Items;
        int total = tracks.Count;
        for (int i = 0; i < total; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            UpdateProgress(run, (int)((double)i / total * 100), run.L.T("download.status.favTrack", i + 1, total));
            try { await DownloadSingleTrackAsync(run, tracks[i].Id.ToString()); }
            catch (OperationCanceledException) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex) { Log(run, run.L.T("log.favTrackFailed", tracks[i].Id, ex.Message)); }
        }
    }

    private async Task DownloadFavoritesArtistsAsync(ItemRun run)
    {
        var favs = await _api.GetFavoritesAsync(_settings.Settings.UserId, "artists");
        if (favs?.Artists?.Items == null) return;

        foreach (var artist in favs.Artists.Items)
        {
            run.Ct.ThrowIfCancellationRequested();
            try { await DownloadArtistAsync(run, artist.Id.ToString()); }
            catch (OperationCanceledException) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex) { Log(run, run.L.T("log.favArtistFailed", artist.Id, ex.Message)); }
        }
    }

    // ─── Core: download a single track to file ───

    private async Task DownloadTrackToFileAsync(ItemRun run, string downloadType, QobuzAlbum album, QobuzTrack track, string downloadPath, QobuzPlaylist? playlist)
    {
        var s = run.Settings;
        var l = run.L;
        var ct = run.Ct;

        // Même composition que l'exemple des Paramètres (TemplateService.TrackFilePath).
        var filePath = _templates.TrackFilePath(downloadPath, downloadType, album, track, playlist, s);

        if (s.DuplicateFileMode == "skip" && System.IO.File.Exists(filePath))
        {
            Log(run, l.T("log.fileExists", track.TrackNumber));
            return;
        }

        var configPath = Environment.GetEnvironmentVariable("CONFIG_PATH") ?? "/config";
        var tempDir = Path.Combine(configPath, "qbdlx-temp");
        Directory.CreateDirectory(tempDir);

        // L'extension suit la qualité réellement servie, le repli pouvant descendre au MP3 320 : elle
        // est recalculée à chaque palier et le chemin final corrigé après coup. L'identifiant de
        // session évite que deux utilisateurs sur la même piste écrivent dans le même fichier.
        var fileExtension = s.AudioFormat;
        var tempFile = Path.Combine(tempDir, $"qbdlx_downloading-{run.SessionId}-{track.Id}{fileExtension}");

        var titleFormatted = _templates.FormatTrackTitle(track);
        Log(run, l.T("log.downloadingTrack", track.TrackNumber.ToString().PadLeft(2, '0'), titleFormatted));

        // Qualité demandée, puis inférieures : le CDN de Qobuz coupe parfois le très haut débit.
        // Quelques essais silencieux par qualité, avec une URL signée neuve, règlent la plupart des coupures.
        const int attemptsPerQuality = 3;
        var qualityChain = BuildQualityFallbackChain(s.QualityFormat);
        Exception? lastError = null;
        bool downloaded = false;

        // Comptage des qualités qui n'ont renvoyé qu'un extrait de 30 s. Un compte sans Hi-Res en
        // renvoie un pour le 24 bits puis sert le FLAC 16 bits sans broncher : seul un extrait sur
        // *toute* la chaîne, MP3 320 compris, signe une absence de droits.
        int triedQualities = 0;
        int sampleOnlyQualities = 0;

        foreach (var (qFormat, qLabel) in qualityChain)
        {
            if (qFormat != s.QualityFormat)
            {
                Log(run, l.T("log.qualityFallback", qLabel));
            }

            // Format 5 = MP3 320 : le fichier n'est pas un FLAC, quoi qu'en disent les Paramètres.
            // Nommer correctement le fichier temporaire suffit à ce que l'étiqueteur écrive de
            // l'ID3 plutôt que des commentaires Vorbis — il choisit son analyseur sur l'extension.
            fileExtension = qFormat == "5" ? ".mp3" : s.AudioFormat;
            tempFile = Path.Combine(tempDir, $"qbdlx_downloading-{run.SessionId}-{track.Id}{fileExtension}");

            Exception? qualityError = null;
            bool qualityUnavailable = false;
            bool sampleOnly = false;

            for (int attempt = 1; attempt <= attemptsPerQuality; attempt++)
            {
                try
                {
                    var stream = await _api.GetStreamUrlAsync(track.Id.ToString(), qFormat);
                    if (stream == null || string.IsNullOrEmpty(stream.Url))
                    {
                        qualityUnavailable = true;
                        break;
                    }

                    // Deux signaux, car aucun ne suffit seul : « sample » (extrait annoncé), ou un
                    // MIME MP3 alors qu'on a demandé du FLAC (l'extrait, écrit en .flac, faisait
                    // échouer l'étiqueteur). Réessayer renverrait le même extrait : on passe
                    // directement à la qualité inférieure.
                    var wantsFlac = qFormat != "5";
                    // MIME absent : ne rien conclure, plutôt que de refuser un fichier valide.
                    var gotFlac = stream.MimeType?.Contains("flac", StringComparison.OrdinalIgnoreCase) ?? true;

                    if (stream.Sample || (wantsFlac && !gotFlac))
                    {
                        var codes = stream.Restrictions is { Count: > 0 }
                            ? stream.Restrictions.ToString(Formatting.None)
                            : "—";
                        _logger.LogWarning(
                            "Track {Id} in {Quality}: preview only (sample={Sample}, mime={Mime}, restrictions={Codes})",
                            track.Id, qLabel, stream.Sample, stream.MimeType ?? "—", codes);
                        sampleOnly = true;
                        qualityUnavailable = true;
                        break;
                    }

                    await DownloadStreamToFileAsync(run, stream.Url, tempFile);
                    downloaded = true;
                    lastError = null;
                    qualityError = null;
                    break;
                }
                catch (OperationCanceledException) { throw; }
                catch (SubscriptionRequiredException) { throw; }
                catch (Exception ex)
                {
                    qualityError = ex;
                    try { if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile); } catch { }

                    if (attempt < attemptsPerQuality)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(attempt), ct);
                    }
                }
            }

            if (downloaded) break;

            triedQualities++;
            if (sampleOnly) sampleOnlyQualities++;

            if (sampleOnly)
            {
                Log(run, l.T("log.trackSampleOnly", track.TrackNumber, qLabel));
            }
            else if (qualityUnavailable)
            {
                Log(run, l.T("log.trackNotInQuality", track.TrackNumber, qLabel));
            }
            else if (qualityError != null)
            {
                lastError = qualityError;
                Log(run, l.T("log.qualityFailed", qLabel, attemptsPerQuality, qualityError.Message));
            }
        }

        if (!downloaded)
        {
            // Un extrait à chaque qualité, MP3 320 compris : le compte n'a aucun droit de streaming, et
            // toute la file échouerait de la même façon.
            if (sampleOnlyQualities > 0 && sampleOnlyQualities == triedQualities)
                throw new SubscriptionRequiredException(l["log.subscriptionRequired"]);

            throw lastError ?? new IOException("Téléchargement impossible (toutes qualités échouées)");
        }

        // Qualité servie différente de la demandée : corriger l'extension pour ne pas livrer un MP3 en
        // .flac. Les variables %TrackFormat% du modèle, résolues avant le téléchargement, annoncent
        // encore la qualité demandée : les aligner obligerait à renommer le dossier déjà créé.
        if (!filePath.EndsWith(fileExtension, StringComparison.OrdinalIgnoreCase))
        {
            filePath = Path.ChangeExtension(filePath, fileExtension);

            // Le test d'existence du début portait sur l'extension demandée : le refaire, sinon le
            // déplacement final échouerait sur un fichier déjà présent.
            if (s.DuplicateFileMode == "skip" && System.IO.File.Exists(filePath))
            {
                try { System.IO.File.Delete(tempFile); } catch { }
                Log(run, l.T("log.fileExists", track.TrackNumber));
                return;
            }
        }

        if (s.FixMD5s && fileExtension.Contains("flac", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var proc = Process.Start(new ProcessStartInfo("flac", $"-f8 \"{tempFile}\"")
                {
                    CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                });
                if (proc != null) await proc.WaitForExitAsync(ct);
            }
            catch (Exception ex) { _logger.LogWarning("flac MD5 fix failed: {Error}", ex.Message); }
        }

        var embeddedArtPath = EmbeddedArtPath(run);
        _tagging.WriteToFile(tempFile, System.IO.File.Exists(embeddedArtPath) ? embeddedArtPath : null, album, track, s);

        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        if (s.DuplicateFileMode == "rename" && System.IO.File.Exists(filePath))
        {
            var name = Path.GetFileNameWithoutExtension(filePath);
            var ext = Path.GetExtension(filePath);
            var dirPath = Path.GetDirectoryName(filePath) ?? downloadPath;
            int counter = 1;
            while (System.IO.File.Exists(filePath))
            {
                filePath = Path.Combine(dirPath, $"{name} ({counter}){ext}");
                counter++;
            }
        }

        System.IO.File.Move(tempFile, filePath, s.DuplicateFileMode == "overwrite");
        Log(run, l["log.done"]);
    }

    // ─── HTTP stream download helpers ───

    /// <summary>Qualité demandée, puis les inférieures si Qobuz refuse ou bride le flux.</summary>
    private static IEnumerable<(string format, string label)> BuildQualityFallbackChain(string requested)
    {
        var allQualities = new (string format, string label)[]
        {
            ("27", "FLAC 24bit/192kHz"),
            ("7",  "FLAC 24bit/96kHz"),
            ("6",  "FLAC 16bit/44.1kHz"),
            ("5",  "MP3 320"),
        };

        bool foundRequested = false;
        foreach (var q in allQualities)
        {
            if (q.format == requested) foundRequested = true;
            if (foundRequested) yield return q;
        }

        if (!foundRequested)
        {
            yield return (requested, $"format {requested}");
            foreach (var q in allQualities) yield return q;
        }
    }

    /// <summary>Télécharge l'URL signée d'un trait ; lève à tout échec, l'appelant gère le repli.</summary>
    private async Task DownloadStreamToFileAsync(ItemRun run, string url, string tempFile)
    {
        var ct = run.Ct;

        // Start clean — never resume; signed URLs are essentially single-use here.
        if (System.IO.File.Exists(tempFile))
        {
            try { System.IO.File.Delete(tempFile); } catch { }
        }

        using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        long totalBytes = response.Content.Headers.ContentLength ?? -1;
        long bytesRead = 0;
        var buffer = new byte[81920];
        var sw = Stopwatch.StartNew();

        await using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.Read, 81920, true))
        await using (var contentStream = await response.Content.ReadAsStreamAsync(ct))
        {
            int read;
            while ((read = await contentStream.ReadAsync(buffer, ct)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                bytesRead += read;

                // sw n'est jamais redémarré : il sert à calculer la vitesse *moyenne* depuis le
                // début du fichier. Le cadencement de l'affichage, lui, est assuré par
                // RaiseProgress(force: false) — d'où l'horodatage séparé, propre à chaque file.
                if (totalBytes > 0 && sw.ElapsedMilliseconds > 250)
                {
                    var pct = (int)(bytesRead * 100 / totalBytes);
                    var speed = bytesRead / (sw.Elapsed.TotalSeconds + 0.001);
                    run.Progress.Speed = speed >= 1024 * 1024
                        ? $"{speed / (1024 * 1024):F2} MB/s"
                        : $"{speed / 1024:F2} KB/s";
                    run.Progress.Status = run.L.T("download.status.downloading", pct, run.Progress.Speed);
                    RaiseProgress(run.Lane, force: false);
                }
            }
        }

        if (totalBytes > 0 && bytesRead < totalBytes)
        {
            throw new IOException($"Téléchargement incomplet : {bytesRead}/{totalBytes} octets");
        }
    }

    // ─── Artwork ───

    private static string EmbeddedArtPath(ItemRun run) =>
        Path.Combine(Path.GetTempPath(), $"qbdlx-{run.SessionId}-{run.Settings.EmbeddedArtSize}.jpg");

    private async Task DownloadArtworkAsync(ItemRun run, string downloadPath, QobuzAlbum album)
    {
        var s = run.Settings;
        using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };

        try
        {
            if (!s.DontSaveArtworkToDisk)
            {
                var coverPath = Path.Combine(downloadPath, "Cover.jpg");
                if (!System.IO.File.Exists(coverPath))
                {
                    var url = album.Image.Large.Replace("_600", $"_{s.SavedArtSize}");
                    var data = await httpClient.GetByteArrayAsync(url);
                    Directory.CreateDirectory(downloadPath);
                    await System.IO.File.WriteAllBytesAsync(coverPath, data);
                }
            }

            var embeddedPath = EmbeddedArtPath(run);
            if (!System.IO.File.Exists(embeddedPath))
            {
                var url = album.Image.Large.Replace("_600", $"_{s.EmbeddedArtSize}");
                var data = await httpClient.GetByteArrayAsync(url);
                await System.IO.File.WriteAllBytesAsync(embeddedPath, data);
            }
        }
        catch (Exception ex) { _logger.LogWarning("Artwork download failed: {Error}", ex.Message); }
    }

    private async Task DownloadGoodyAsync(ItemRun run, string downloadPath, QobuzAlbum album, QobuzGoody goody)
    {
        var fileName = TemplateService.MakeSafeFilename(goody.Description ?? album.Title);
        var ext = Path.GetExtension(goody.Url ?? ".pdf");
        var filePath = Path.Combine(downloadPath, $"{fileName} ({goody.Id}){ext}");

        if (System.IO.File.Exists(filePath)) { Log(run, run.L["log.goodyExists"]); return; }

        try
        {
            Log(run, run.L["log.goodyFound"]);
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            var data = await http.GetByteArrayAsync(goody.Url, run.Ct);
            await System.IO.File.WriteAllBytesAsync(filePath, data, run.Ct);
            Log(run, run.L["log.done"]);
        }
        catch (Exception ex) { Log(run, run.L.T("log.goodyFailed", ex.Message)); }
    }

    private static void DeleteTempArtwork(ItemRun run)
    {
        try
        {
            var path = EmbeddedArtPath(run);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch { }
    }
}
