using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using QBDL.Web.Models;

namespace QBDL.Web.Services;

/// <summary>Pas de valeur « incomplet » : un élément terminé qui garde des pistes en échec
/// (<see cref="QueueItem.FailedTracks"/>) l'est, et une version antérieure qui relit le fichier de la
/// file y voit un élément terminé, sans en perdre aucun.</summary>
public enum QueueItemStatus { Pending, Running, Completed, Failed, Cancelled }

/// <summary>Updated : album déjà en attente, dont la sélection de pistes a été remplacée, à la même
/// place dans la file (ou playlist en attente de quelques pistes, rendue entière).</summary>
public enum EnqueueResult { Added, Requeued, Updated, AlreadyQueued, InvalidUrl }

/// <summary>Filtres de la page Téléchargement. ToRetry : en échec ou incomplets ; Finished : terminés
/// sans échec, ou annulés. L'élément en cours n'entre dans aucun : il a sa carte.</summary>
public enum QueueFilter { All, Pending, ToRetry, Finished }

/// <summary>
/// Raison d'un échec, enregistrée par son nom dans le fichier de la file et traduite à l'affichage
/// (queue.reason.*) : elle suit la langue du compte. Le détail technique reste au journal. Un nom
/// inconnu à la relecture (fichier écrit par une version plus récente) vaut <see cref="FailureReason.Error"/>.
/// </summary>
public enum FailureReason { Error, Unavailable, NotStreamable, Interrupted, WriteFailed, NoTracks }

/// <summary>Piste en échec d'un élément. TrackId 0 : un album entier en échec dans une discographie, un
/// label ou des favoris, dont <paramref name="Title"/> est alors le titre. Number : numéro dans
/// l'album, ou place dans la playlist.</summary>
public sealed record FailedTrack(int TrackId, int Number, string Title, FailureReason Reason);

/// <summary>Échec dont la raison est connue : piste ou album que Qobuz ne sert pas, flux coupé,
/// fichier impossible à écrire.</summary>
public class DownloadFailedException : Exception
{
    public DownloadFailedException(FailureReason reason, string message, Exception? inner = null)
        : base(message, inner) => Reason = reason;

    public FailureReason Reason { get; }
}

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

    /// <summary>Album ou playlist : pistes à prendre au prochain passage, null pour toute la sélection
    /// (<see cref="TrackIds"/>) ou toute la playlist. Renseignée quand un album déjà traité est
    /// redemandé avec d'autres pistes, et par « Réessayer » sur des pistes en échec : seules celles-ci
    /// partent, les autres l'ont déjà été. Remise à null à la fin du passage et par « Relancer ».
    /// Mêmes règles de modification que TrackIds.</summary>
    public IReadOnlyList<int>? PendingTrackIds { get; set; }

    /// <summary>Album seulement : nombre de pistes de l'album entier, pour « 12 pistes » dans la file ;
    /// 0 tant qu'il n'est pas connu (lien collé, fichier antérieur). Fourni par la Recherche ou la
    /// Bibliothèque, puis par la fiche de l'album lue au passage. Distinct de TrackTotal, dont 0
    /// désigne l'album entier. Sous le verrou du service.</summary>
    public int AlbumTrackCount { get; set; }

    /// <summary>Pistes en échec, gardées d'un passage à l'autre : un passage complet repart d'une
    /// liste vide ; un passage sur quelques pistes ne touche qu'aux siennes, qui en sortent si elles
    /// réussissent. Discographie, label et favoris : pistes et albums en échec, comptés seulement.
    /// Jamais modifiée en place : remplacée d'un bloc, sous le verrou du service.</summary>
    public IReadOnlyList<FailedTrack> FailedTracks { get; set; } = Array.Empty<FailedTrack>();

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

    /// <summary>Terminé, mais des pistes ont échoué : « Incomplet » à l'écran.</summary>
    public bool IsIncomplete => Status == QueueItemStatus.Completed && FailedTracks.Count > 0;

    /// <summary>En échec ou incomplet : ce que compte le filtre « À reprendre ».</summary>
    public bool NeedsRetry => Status == QueueItemStatus.Failed || IsIncomplete;
}

public enum SegmentState : byte { Waiting, Running, Done, Failed }

/// <summary>Pistes du passage en cours, pour les segments de la carte : un poids (la durée) et un état
/// par piste. Jamais modifié : remplacé d'un bloc à chaque changement, le rendu en lit la référence
/// une fois et voit donc toujours deux listes de même longueur.</summary>
public sealed record TrackSegments(IReadOnlyList<double> Weights, IReadOnlyList<SegmentState> States);

/// <summary>
/// Progression d'un compte. Écrite par le worker de sa file (et par la mesure du débit qu'il démarre),
/// lue par le rendu sans verrou : des valeurs simples, et des références remplacées d'un bloc.
/// </summary>
public class DownloadProgress
{
    /// <summary>Avancement du passage en cours (album, playlist, pistes favorites, piste seule), de 0 à
    /// 100 : durées des pistes traitées, plus celle de la piste en cours au prorata des octets reçus,
    /// sur la durée de toutes les pistes du passage. 100 seulement quand toutes sont traitées. Dans une
    /// discographie, un label ou des albums favoris : l'album en cours.</summary>
    public int Percent { get; set; }

    /// <summary>Titre de la piste en cours ; entre deux albums d'une discographie, celui de l'album.</summary>
    public string CurrentItem { get; set; } = "";

    /// <summary>Débit reçu, en octets par seconde, sur les dernières secondes. Négatif tant qu'aucune
    /// mesure n'existe pour cet élément ; la dernière mesure reste affichée jusqu'à la première du flux
    /// suivant, et descend vers 0 si le flux se bloque.</summary>
    public double BytesPerSecond { get; set; } = -1;

    /// <summary>Temps restant estimé pour le passage, en secondes ; négatif quand il ne peut pas
    /// l'être (premières secondes, durées inconnues, taille du flux non annoncée, flux bloqué).</summary>
    public double SecondsLeft { get; set; } = -1;

    public bool IsRunning { get; set; }

    /// <summary>La file a été drainée au moins une fois et est au repos.</summary>
    public bool IsComplete { get; set; }

    public QobuzAlbum? CurrentAlbum { get; set; }

    /// <summary>Pistes du passage, null hors passage (entre deux albums d'une discographie).</summary>
    public TrackSegments? Segments { get; set; }

    /// <summary>Piste en cours (base 0) dans <see cref="Segments"/>, et part reçue de son fichier, de 0
    /// à 1 : 0 tant que sa taille n'est pas annoncée.</summary>
    public int Step { get; set; }
    public double Fraction { get; set; }

    /// <summary>Discographie, label, albums favoris : album en cours (base 1) et nombre d'albums, pour
    /// « Album 3 sur 24 ». 0 ailleurs.</summary>
    public int Part { get; set; }
    public int Parts { get; set; }

    /// <summary>Identifiant de l'élément en cours, pour surligner sa ligne sans comparer de libellé.</summary>
    public string? CurrentQueueItemId { get; set; }
}

/// <summary>Nombres des filtres de la page Téléchargement, l'élément en cours non compris.</summary>
public sealed record QueueCounts(int Pending, int ToRetry, int Finished)
{
    public int All => Pending + ToRetry + Finished;
}

/// <summary>File d'un compte pour la page Téléchargement, selon un filtre : l'élément en cours, à part ;
/// les éléments en attente, tous, dans l'ordre de la file ; puis les éléments finis du filtre, les plus
/// récents d'abord, limités à ce que la page affiche. Les autres restent gardés, et comptés dans
/// FinishedTotal.</summary>
public sealed record QueueView(QueueItem? Running, IReadOnlyList<QueueItem> Pending, IReadOnlyList<QueueItem> Finished,
    int FinishedTotal, QueueCounts Counts)
{
    public int Shown => Pending.Count + FinishedTotal;
}

/// <summary>Les champs d'affichage, comme la sélection de pistes d'un album ou son nombre de pistes, ne
/// sont connus que depuis les pages Recherche et Bibliothèque.</summary>
public record QueueRequest(string Url, string? Label = null, string? SubLabel = null, string? Thumbnail = null,
    IReadOnlyList<int>? TrackIds = null, int TrackTotal = 0, int AlbumTrackCount = 0);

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
        public ItemRun(Lane lane, QueueItem item, UserSettings settings, LocalizationService.Translator l, CancellationToken ct)
        {
            Lane = lane;
            Item = item;
            Settings = settings;
            L = l;
            Ct = ct;
        }

        public Lane Lane { get; }
        public DownloadProgress Progress => Lane.Progress;

        /// <summary>Élément de la file en cours : il retient les pistes en échec, quelle que soit la
        /// profondeur (album d'une discographie, piste favorite).</summary>
        public QueueItem Item { get; }

        /// <summary>Album de l'élément « album » passé avant la fin : l'élément finit annulé.</summary>
        public bool Skipped;

        /// <summary>Pistes acquises pendant ce passage, téléchargées ou déjà sur le disque.</summary>
        public int Acquired;

        // ─── Passage en cours (album, playlist, pistes favorites, piste seule) ───
        // Sous Sync : la mesure périodique (Measure) les lit pendant que le worker les écrit. Elle
        // écrit aussi, sous Sync, les champs de Progress qui en découlent.
        public readonly object Sync = new();
        public double[] Weights = Array.Empty<double>();
        public SegmentState[] States = Array.Empty<SegmentState>();
        public double WeightTotal;
        public double WeightProcessed;
        public int ProcessedCount;
        public int Current = -1;
        public double Fraction;
        /// <summary>Toutes les pistes du passage ont une durée : sans elles, pas de temps restant.</summary>
        public bool DurationsKnown;
        /// <summary>Durée de musique reçue des pistes téléchargées à ce passage, piste en cours non
        /// comprise. Une piste déjà sur le disque ou en échec n'y entre pas.</summary>
        public double MusicFetched;
        /// <summary>(instant, musique reçue) des dernières secondes, pour le rythme du passage.</summary>
        public readonly Queue<(long Tick, double Music)> Rhythm = new();
        /// <summary>Flux en cours de réception, null entre deux.</summary>
        public StreamMeter? Stream;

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

    /// <summary>Réception d'un flux : octets reçus (Interlocked, écrits par la boucle de lecture) et
    /// échantillons du débit, lus et écrits sous le Sync de son ItemRun.</summary>
    private sealed class StreamMeter
    {
        public StreamMeter(long total, long now)
        {
            Total = total;
            LastChangeTick = now;
            _samples.Enqueue((now, 0L));
        }

        public long Received;

        /// <summary>Taille annoncée (Content-Length), négative si elle ne l'est pas.</summary>
        public long Total { get; }

        /// <summary>Dernier instant où des octets sont arrivés : au-delà de StallMs, le flux est bloqué.</summary>
        public long LastChangeTick { get; private set; }

        private long _lastBytes;
        private readonly Queue<(long Tick, long Bytes)> _samples = new();

        /// <summary>Débit sur les SpeedWindowMs dernières millisecondes ; null tant que la mesure en couvre
        /// moins de SpeedMinSpanMs. Un flux bloqué descend vers 0 à mesure que la fenêtre avance.</summary>
        public double? Sample(long now, long bytes)
        {
            if (bytes != _lastBytes)
            {
                _lastBytes = bytes;
                LastChangeTick = now;
            }
            _samples.Enqueue((now, bytes));
            while (_samples.Count > 2 && now - _samples.Peek().Tick > SpeedWindowMs) _samples.Dequeue();
            var (t0, b0) = _samples.Peek();
            var span = now - t0;
            return span >= SpeedMinSpanMs ? (bytes - b0) * 1000.0 / span : null;
        }
    }

    // Mesure du débit et du temps restant, toutes les 250 ms tant qu'un élément tourne. Débit sur 3 s,
    // affiché après 0,75 s de flux ; temps restant sur 30 s de rythme, après 5 s de passage.
    private const int MeasureIntervalMs = 250;
    private const long SpeedWindowMs = 3000;
    private const long SpeedMinSpanMs = 750;
    private const long StallMs = 2000;
    private const long RhythmWindowMs = 30000;
    private const long RhythmMinSpanMs = 5000;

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
    /// terminés que la page n'affiche pas. Filtres et nombres sont calculés ici, sur toute la file :
    /// la page ne reçoit qu'une tranche des éléments finis.</summary>
    public QueueView QueueViewFor(string ownerId, int finishedLimit, QueueFilter filter = QueueFilter.All)
    {
        lock (_gate)
        {
            QueueItem? running = null;
            var pending = new List<QueueItem>();
            var finished = new List<QueueItem>();
            int waiting = 0, toRetry = 0, done = 0;
            foreach (var it in _queue)
            {
                if (it.OwnerId != ownerId) continue;
                if (it.Status == QueueItemStatus.Running) { running = it; continue; }
                if (it.Status == QueueItemStatus.Pending)
                {
                    waiting++;
                    if (filter is QueueFilter.All or QueueFilter.Pending) pending.Add(it);
                    continue;
                }
                var retry = it.NeedsRetry;
                if (retry) toRetry++; else done++;
                if (filter == QueueFilter.All || (filter == QueueFilter.ToRetry && retry)
                    || (filter == QueueFilter.Finished && !retry))
                    finished.Add(it);
            }
            var shown = finished.OrderByDescending(i => i.FinishedAt ?? i.EnqueuedAt)
                                .Take(Math.Max(0, finishedLimit))
                                .ToList();
            return new QueueView(running, pending, shown, finished.Count, new QueueCounts(waiting, toRetry, done));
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
    /// <param name="albumTrackCount">Album seulement : nombre de pistes de l'album entier, 0 s'il n'est
    /// pas connu ; retenu pour l'affichage de la file (<see cref="QueueItem.AlbumTrackCount"/>).</param>
    public EnqueueResult Enqueue(string ownerId, string url, string? label = null, string? subLabel = null, string? thumbnail = null,
        IReadOnlyList<int>? trackIds = null, int trackTotal = 0, int albumTrackCount = 0)
    {
        var result = EnqueueCore(ownerId, url, label, subLabel, thumbnail, trackIds, trackTotal, albumTrackCount, out var changed);
        // Hors verrou : un abonné Blazor poste sur le dispatcher de son circuit, lever l'événement
        // sous _gate inviterait l'interblocage.
        if (changed) RaiseQueueChanged(ownerId);
        return result;
    }

    /// <summary>Ajout sans notification : <paramref name="changed"/> dit si la file a changé, et
    /// l'appelant lève OnQueueChanged, une fois pour tout un lot (<see cref="EnqueueMany"/>).</summary>
    private EnqueueResult EnqueueCore(string ownerId, string url, string? label, string? subLabel, string? thumbnail,
        IReadOnlyList<int>? trackIds, int trackTotal, int albumTrackCount, out bool changed)
    {
        changed = false;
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
        var trackCount = kind == "album" && albumTrackCount > 0 ? albumTrackCount : 0;

        EnqueueResult result;
        var countChanged = false;
        lock (_gate)
        {
            var existing = _queue.FirstOrDefault(i => i.OwnerId == ownerId
                && string.Equals(i.Url, canonical, StringComparison.OrdinalIgnoreCase));

            // Nombre de pistes de l'album entier : la Recherche et la Bibliothèque le connaissent, et
            // il peut avoir changé depuis le dernier passage.
            if (existing != null && trackCount > 0 && existing.AlbumTrackCount != trackCount)
            {
                existing.AlbumTrackCount = trackCount;
                MarkQueueDirtyLocked(ownerId);
                countChanged = true;
            }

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
            else if (existing is { Status: QueueItemStatus.Pending, Kind: "playlist", PendingTrackIds: not null })
            {
                // Playlist en attente de quelques pistes (« Réessayer ») redemandée : elle repart entière.
                existing.PendingTrackIds = null;
                MarkQueueDirtyLocked(ownerId);
                result = EnqueueResult.Updated;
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
                    AlbumTrackCount = trackCount,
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

        changed = result != EnqueueResult.AlreadyQueued || countChanged;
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

    /// <summary>Ajout d'un lot (sélection, discographie, liens collés) : une seule notification à la
    /// fin, au lieu d'un rafraîchissement de chaque page abonnée par élément. Le worker démarre dès le
    /// premier ajout ; l'enregistrement de la file ne dépend pas de la notification.</summary>
    public (int added, int requeued, int duplicates, int invalid) EnqueueMany(string ownerId, IEnumerable<QueueRequest> requests)
    {
        int added = 0, requeued = 0, duplicates = 0, invalid = 0;
        var anyChange = false;
        foreach (var r in requests)
        {
            var result = EnqueueCore(ownerId, r.Url, r.Label, r.SubLabel, r.Thumbnail, r.TrackIds, r.TrackTotal, r.AlbumTrackCount, out var changed);
            anyChange |= changed;
            switch (result)
            {
                case EnqueueResult.Added: added++; break;
                case EnqueueResult.Requeued:
                case EnqueueResult.Updated: requeued++; break;
                case EnqueueResult.AlreadyQueued: duplicates++; break;
                default: invalid++; break;
            }
        }
        if (anyChange) RaiseQueueChanged(ownerId);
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

    /// <summary>« Effacer les terminés » : ce que compte le filtre Terminés, c'est-à-dire les éléments
    /// terminés sans échec et les annulés. Les éléments à reprendre restent.</summary>
    public void ClearFinished(string ownerId) =>
        RemoveWhere(ownerId, i => i.IsFinished && !i.NeedsRetry);

    /// <summary>Retire les éléments en échec et les incomplets (filtre « À reprendre »).</summary>
    public void ClearToRetry(string ownerId) => RemoveWhere(ownerId, i => i.NeedsRetry);

    private void RemoveWhere(string ownerId, Predicate<QueueItem> match)
    {
        bool changed;
        lock (_gate)
        {
            changed = _queue.RemoveAll(i => i.OwnerId == ownerId && match(i)) > 0;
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

    /// <summary>« Passer en premier » : l'élément en attente prend la place du premier élément en attente
    /// de ce compte, qui recule d'un rang avec les suivants. Les éléments des autres comptes et ceux
    /// qui ne sont pas en attente gardent leur place.</summary>
    public void MoveToFront(string ownerId, string itemId)
    {
        bool changed = false;
        lock (_gate)
        {
            var idx = _queue.FindIndex(i => i.Id == itemId && i.OwnerId == ownerId);
            var first = _queue.FindIndex(i => i.OwnerId == ownerId && i.Status == QueueItemStatus.Pending);
            if (idx > first && first >= 0 && _queue[idx].Status == QueueItemStatus.Pending)
            {
                // Décalage par échanges successifs avec l'élément en attente précédent : les places
                // occupées par les autres restent les mêmes.
                var item = _queue[idx];
                var places = new List<int>();
                for (var i = first; i <= idx; i++)
                    if (_queue[i].OwnerId == ownerId && _queue[i].Status == QueueItemStatus.Pending) places.Add(i);
                for (var k = places.Count - 1; k > 0; k--) _queue[places[k]] = _queue[places[k - 1]];
                _queue[places[0]] = item;
                changed = true;   // l'ordre change, pas les statuts : pas de réindexation
                MarkQueueDirtyLocked(ownerId);
            }
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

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
                // Toute la sélection cumulée, pas seulement les pistes du dernier passage. Les pistes
                // déjà acquises (DoneTrackIds) restent marquées : leurs fichiers sont sur le disque.
                RequeueLocked(item, wholeSelection: true);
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

    /// <summary>
    /// « Réessayer » une piste ou « Réessayer les N pistes » d'un album ou d'une playlist incomplets :
    /// seules ces pistes repartent (<see cref="QueueItem.PendingTrackIds"/>), en fin de file ; les autres
    /// pistes en échec restent listées. <paramref name="trackIds"/> null : toutes les pistes en échec.
    /// </summary>
    public void RetryTracks(string ownerId, string itemId, IReadOnlyCollection<int>? trackIds = null)
    {
        bool changed;
        lock (_gate)
        {
            var item = _queue.FirstOrDefault(i => i.Id == itemId && i.OwnerId == ownerId);
            changed = item != null && RequeueFailedTracksLocked(item, trackIds);
            if (changed)
            {
                ReindexLocked(ownerId);
                _subscriptionBlocked = false;
                StartLaneLocked(ownerId);
            }
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

    /// <summary>
    /// « Tout reprendre » : les éléments en échec repartent entiers ; les albums et playlists incomplets,
    /// pour leurs seules pistes en échec ; une discographie, un label ou des favoris incomplets, entiers,
    /// comme « Relancer ». Dans l'ordre où ils avaient fini.
    /// </summary>
    public void RetryAll(string ownerId)
    {
        bool changed = false;
        lock (_gate)
        {
            var items = _queue.Where(i => i.OwnerId == ownerId && i.NeedsRetry)
                              .OrderBy(i => i.FinishedAt ?? i.EnqueuedAt)
                              .ToList();
            foreach (var item in items)
            {
                if (item.IsIncomplete && RequeueFailedTracksLocked(item, null)) { changed = true; continue; }
                RequeueLocked(item, wholeSelection: true);
                changed = true;
            }
            if (changed)
            {
                ReindexLocked(ownerId);
                _subscriptionBlocked = false;
                StartLaneLocked(ownerId);
            }
        }
        if (changed) RaiseQueueChanged(ownerId);
    }

    /// <summary>Remet en attente un album ou une playlist incomplets pour ces pistes en échec seulement
    /// (null : toutes). Faux si l'élément n'est pas dans ce cas, ou qu'aucune piste ne correspond.</summary>
    private bool RequeueFailedTracksLocked(QueueItem item, IReadOnlyCollection<int>? trackIds)
    {
        if (!item.IsIncomplete || item.Kind is not ("album" or "playlist")) return false;
        var wanted = item.FailedTracks.Where(f => f.TrackId > 0).Select(f => f.TrackId);
        if (trackIds != null) wanted = wanted.Where(id => trackIds.Contains(id));
        var ids = wanted.Distinct().ToList();
        if (ids.Count == 0) return false;

        RequeueLocked(item, wholeSelection: false);
        item.PendingTrackIds = ids;
        return true;
    }

    /// <summary>Remet un élément fini en attente, en fin de file. Sous _gate ; l'appelant réindexe.</summary>
    private void RequeueLocked(QueueItem item, bool wholeSelection)
    {
        item.Status = QueueItemStatus.Pending;
        item.Error = null;
        if (wholeSelection) item.PendingTrackIds = null;
        item.StartedAt = null;
        item.FinishedAt = null;
        item.EnqueuedAt = DateTime.UtcNow;
        _queue.Remove(item);
        _queue.Add(item);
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
            // Incomplet : des pistes manquent, la Recherche ne le marque pas « déjà téléchargé ».
            else if (it.Status == QueueItemStatus.Completed && !it.IsIncomplete) _doneUrls.Add(Key(it.OwnerId, it.Url));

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

    // ─── Passage et mesure ───
    // Un passage : les pistes d'un album, d'une playlist, des pistes favorites, ou une piste seule. Le
    // worker en écrit l'état ; la mesure périodique (Measure) le lit. Les deux sous run.Sync, qui
    // protège aussi les champs de Progress qu'ils en tirent. Événements hors de ce verrou.

    /// <summary>Ouvre un passage : un segment par piste, de largeur proportionnelle à sa durée. Une
    /// durée absente ou nulle prend la moyenne des autres (toutes égales sans aucune durée) ; le temps
    /// restant n'est alors pas estimé.</summary>
    private void BeginPass(ItemRun run, IReadOnlyList<QobuzTrack> tracks)
    {
        var known = tracks.Where(t => t.Duration > 0).Select(t => (double)t.Duration).ToList();
        var fallback = known.Count > 0 ? known.Average() : 1;
        var weights = tracks.Select(t => t.Duration > 0 ? t.Duration : fallback).ToArray();

        lock (run.Sync)
        {
            run.Weights = weights;
            run.States = new SegmentState[weights.Length];
            run.WeightTotal = weights.Sum();
            run.WeightProcessed = 0;
            run.ProcessedCount = 0;
            run.Current = -1;
            run.Fraction = 0;
            run.DurationsKnown = weights.Length > 0 && known.Count == weights.Length;
            run.MusicFetched = 0;
            run.Rhythm.Clear();
            run.Rhythm.Enqueue((Environment.TickCount64, 0d));

            var p = run.Progress;
            p.Segments = new TrackSegments(weights, run.States.ToArray());
            p.Step = 0;
            p.Fraction = 0;
            p.Percent = 0;
            p.SecondsLeft = -1;
        }
        RaiseProgress(run.Lane, force: true);
    }

    /// <summary>Ferme le passage en cours : entre deux albums d'une discographie, la carte ne montre
    /// plus les segments du précédent.</summary>
    private void ResetPass(ItemRun run)
    {
        lock (run.Sync)
        {
            run.Weights = Array.Empty<double>();
            run.States = Array.Empty<SegmentState>();
            run.WeightTotal = 0;
            run.WeightProcessed = 0;
            run.ProcessedCount = 0;
            run.Current = -1;
            run.Fraction = 0;
            run.DurationsKnown = false;
            run.MusicFetched = 0;
            run.Rhythm.Clear();

            var p = run.Progress;
            p.Segments = null;
            p.Step = 0;
            p.Fraction = 0;
            p.Percent = 0;
            p.SecondsLeft = -1;
        }
        RaiseProgress(run.Lane, force: true);
    }

    /// <summary>Discographie, label, albums favoris : album <paramref name="part"/> sur
    /// <paramref name="parts"/>, dont la fiche n'est pas encore lue.</summary>
    private void StartPart(ItemRun run, int part, int parts, string title)
    {
        var p = run.Progress;
        p.Part = part;
        p.Parts = parts;
        p.CurrentAlbum = null;
        p.CurrentItem = title;
        ResetPass(run);
    }

    private void BeginTrack(ItemRun run, int index, string title)
    {
        lock (run.Sync)
        {
            if (index < 0 || index >= run.States.Length) return;
            run.Current = index;
            run.Fraction = 0;
            run.States[index] = SegmentState.Running;

            var p = run.Progress;
            p.CurrentItem = title;
            p.Segments = new TrackSegments(run.Weights, run.States.ToArray());
            p.Step = index;
            p.Fraction = 0;
            p.Percent = PercentLocked(run);
        }
        RaiseProgress(run.Lane, force: true);
    }

    /// <summary>Part reçue du fichier de la piste en cours. Remise à 0 à chaque nouveau flux : un nouvel
    /// essai ou une qualité inférieure fait repartir le segment de zéro.</summary>
    private static void SetFraction(ItemRun run, double fraction)
    {
        lock (run.Sync)
        {
            if (run.Current < 0) return;
            run.Fraction = Math.Clamp(fraction, 0, 1);
            run.Progress.Fraction = run.Fraction;
            run.Progress.Percent = PercentLocked(run);
        }
    }

    /// <param name="fetched">Fichier reçu à ce passage : sa durée entre dans le rythme. Une piste déjà
    /// sur le disque ou en échec compte comme traitée, sans y entrer.</param>
    private void EndTrack(ItemRun run, int index, SegmentState outcome, bool fetched)
    {
        lock (run.Sync)
        {
            if (index < 0 || index >= run.States.Length) return;
            run.States[index] = outcome;
            run.WeightProcessed += run.Weights[index];
            run.ProcessedCount++;
            if (fetched) run.MusicFetched += run.Weights[index];
            run.Current = -1;
            run.Fraction = 0;

            var p = run.Progress;
            p.Segments = new TrackSegments(run.Weights, run.States.ToArray());
            p.Fraction = 0;
            p.Percent = PercentLocked(run);
        }
        RaiseProgress(run.Lane, force: true);
    }

    /// <summary>Durées des pistes traitées, plus la piste en cours au prorata des octets reçus, sur la
    /// durée de tout le passage ; 100 seulement quand toutes les pistes sont traitées.</summary>
    private static int PercentLocked(ItemRun run)
    {
        if (run.WeightTotal <= 0) return 0;
        if (run.ProcessedCount >= run.Weights.Length) return 100;
        var done = run.WeightProcessed + (run.Current >= 0 ? run.Weights[run.Current] * run.Fraction : 0);
        return Math.Clamp((int)(done / run.WeightTotal * 100), 0, 99);
    }

    /// <summary>
    /// Toutes les 250 ms tant qu'un élément tourne, hors du worker : un flux bloqué ne rappelle plus
    /// la boucle de lecture, et le débit doit pourtant descendre. Débit : octets du flux en cours sur
    /// les 3 dernières secondes, la dernière valeur gardée entre deux flux. Temps restant : durée de
    /// musique restante du passage divisée par le rythme, c'est-à-dire la musique reçue par seconde
    /// réelle sur les 30 dernières secondes, temps entre deux pistes compris (adresse du flux, tags).
    /// Rien pendant les 5 premières secondes du passage, sans durées, sans taille annoncée ou
    /// quand le flux est bloqué.
    /// </summary>
    private void Measure(ItemRun run)
    {
        // Rappel de minuterie : une exception qui en sortirait arrêterait le processus.
        try { MeasureCore(run); }
        catch (Exception ex) { _logger.LogDebug(ex, "Download measure failed"); }
    }

    private void MeasureCore(ItemRun run)
    {
        var now = Environment.TickCount64;
        lock (run.Sync)
        {
            var p = run.Progress;
            var stream = run.Stream;
            var stalled = false;
            if (stream != null)
            {
                if (stream.Sample(now, Interlocked.Read(ref stream.Received)) is double speed)
                    p.BytesPerSecond = speed;
                stalled = now - stream.LastChangeTick > StallMs;
            }

            var left = -1.0;
            if (run.Weights.Length > 0)
            {
                var sized = stream is not { Total: <= 0 };
                var current = run.Current >= 0 && sized ? run.Weights[run.Current] * run.Fraction : 0;
                var music = run.MusicFetched + current;
                run.Rhythm.Enqueue((now, music));
                while (run.Rhythm.Count > 2 && now - run.Rhythm.Peek().Tick > RhythmWindowMs) run.Rhythm.Dequeue();

                var (t0, m0) = run.Rhythm.Peek();
                var span = (now - t0) / 1000.0;
                if (run.DurationsKnown && sized && !stalled && span * 1000 >= RhythmMinSpanMs)
                {
                    var rhythm = (music - m0) / span;
                    var remaining = run.WeightTotal - run.WeightProcessed
                                    - (run.Current >= 0 ? run.Weights[run.Current] * run.Fraction : 0);
                    if (rhythm > 0) left = Math.Max(0, remaining) / rhythm;
                }
            }
            p.SecondsLeft = left;
        }
        RaiseProgress(run.Lane, force: false);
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
                        p.BytesPerSecond = -1;
                        p.SecondsLeft = -1;
                        p.Segments = null;
                        p.Part = 0;
                        p.Parts = 0;
                        p.Percent = 0;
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

        // Culture du propriétaire pour tout ce qui suit — dates des messages : le worker hérite sinon
        // de celle de la requête qui l'a démarré, qui peut être celle d'un autre utilisateur. Le
        // changement ne vaut que pour cette méthode et ce qu'elle attend.
        CultureInfo.CurrentCulture = l.Culture;
        CultureInfo.CurrentUICulture = l.Culture;

        // Lié au jeton applicatif : l'arrêt du conteneur interrompt le téléchargement au lieu
        // d'attendre le délai de grâce de docker stop.
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_appCt);
        lane.ItemCts = cts;
        lane.SkipCurrent = false;

        var run = new ItemRun(lane, item, owner.Settings, l, cts.Token);

        var p = lane.Progress;
        p.IsRunning = true;
        p.IsComplete = false;
        p.BytesPerSecond = -1;
        p.Part = 0;
        p.Parts = 0;
        p.CurrentAlbum = null;
        p.CurrentItem = item.Label;
        p.CurrentQueueItemId = item.Id;
        ResetPass(run);

        // Passage complet : les échecs du précédent sont oubliés, chaque piste est retentée. Passage
        // sur quelques pistes (PendingTrackIds) : seules les siennes changent, les autres restent listées.
        var cleared = false;
        lock (_gate)
        {
            if (item.PendingTrackIds == null && item.FailedTracks.Count > 0)
            {
                item.FailedTracks = Array.Empty<FailedTrack>();
                MarkQueueDirtyLocked(item.OwnerId);
                cleared = true;
            }
        }
        if (cleared) RaiseQueueChanged(item.OwnerId);

        // Séparateur par élément : le journal n'est jamais effacé automatiquement.
        Log(run, l.T("log.queueItemStart", item.Label));

        // Débit et temps restant, mesurés à part du worker (voir Measure).
        var meter = new Timer(_ => Measure(run), null, MeasureIntervalMs, MeasureIntervalMs);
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
                    await DownloadPlaylistAsync(run, item.RefId, item.PendingTrackIds);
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

            var (status, error, failures) = OutcomeOf(run);
            if (status == QueueItemStatus.Failed)
                Log(run, l.T("log.error", error));
            else if (status == QueueItemStatus.Completed)
                Log(run, failures > 0 ? l.P("log.incomplete", failures) : l["log.complete"]);
            SetStatus(item, status, error);
        }
        catch (Exception) when (_appCt.IsCancellationRequested)
        {
            // Arrêt de l'application (docker stop, mise à jour de l'image) : l'élément n'a ni échoué
            // ni été annulé par l'utilisateur. Il repasse en attente, à sa place, et reprendra depuis
            // le début au démarrage suivant, avec les mêmes pistes. Rien au journal : le processus
            // s'éteint.
            lock (_gate) item.StartedAt = null;
            SetStatus(item, QueueItemStatus.Pending);
        }
        catch (OperationCanceledException) when (run.Ct.IsCancellationRequested)
        {
            // Annulation utilisateur : on le signale et on enchaîne. Un délai dépassé lève la même
            // exception sans que personne ait annulé : il tombe plus bas, en échec réseau.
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
            // Raison connue (album non diffusable, aucune piste, connexion coupée…) : sa phrase, dans
            // la langue du compte ; le message technique reste au journal.
            var reason = ReasonOf(ex);
            SetStatus(item, QueueItemStatus.Failed,
                ex is DownloadFailedException || reason != FailureReason.Error ? ReasonText(l, reason) : ex.Message);
        }
        finally
        {
            // Attend la fin d'une mesure en cours : aucune ne peut réécrire la progression après.
            await meter.DisposeAsync();
            lane.ItemCts = null;
            cts.Dispose();
            p.CurrentQueueItemId = null;
            p.CurrentAlbum = null;
            p.BytesPerSecond = -1;
            p.Part = 0;
            p.Parts = 0;
            ResetPass(run);
        }
    }

    /// <summary>
    /// État final d'un passage allé au bout. Album passé avant la fin : annulé. Des pistes en échec :
    /// terminé (« Incomplet »), ou en échec si aucune piste n'est acquise — pour un album ou une piste,
    /// tous passages confondus ; pour une playlist rejouée en partie, elle en avait déjà (elle était
    /// incomplète) ; ailleurs, à ce passage. L'erreur est alors la raison commune des échecs, ou une
    /// phrase générale.
    /// </summary>
    private (QueueItemStatus Status, string? Error, int Failures) OutcomeOf(ItemRun run)
    {
        var item = run.Item;
        if (run.Skipped) return (QueueItemStatus.Cancelled, null, 0);

        IReadOnlyList<FailedTrack> failed;
        IReadOnlyList<int>? done;
        bool partial;
        lock (_gate)
        {
            failed = item.FailedTracks;
            done = item.DoneTrackIds;
            partial = item.PendingTrackIds != null;
        }
        if (failed.Count == 0) return (QueueItemStatus.Completed, null, 0);

        var nothingAcquired = item.Kind switch
        {
            "album" or "track" => done is { Count: 0 },
            "playlist" => run.Acquired == 0 && !partial,
            _ => run.Acquired == 0
        };
        if (!nothingAcquired) return (QueueItemStatus.Completed, null, failed.Count);

        var reasons = failed.Select(f => f.Reason).Distinct().ToList();
        var error = reasons.Count == 1 ? ReasonText(run.L, reasons[0]) : run.L["queue.error.nothingAcquired"];
        return (QueueItemStatus.Failed, error, failed.Count);
    }

    /// <summary>Clé de traduction de la phrase d'une raison d'échec, pour le journal comme pour la page.</summary>
    public static string ReasonKey(FailureReason reason) => reason switch
    {
        FailureReason.Unavailable => "queue.reason.unavailable",
        FailureReason.NotStreamable => "queue.reason.notStreamable",
        FailureReason.Interrupted => "queue.reason.interrupted",
        FailureReason.WriteFailed => "queue.reason.writeFailed",
        FailureReason.NoTracks => "queue.reason.noTracks",
        _ => "queue.reason.error"
    };

    private static string ReasonText(LocalizationService.Translator l, FailureReason reason) => l[ReasonKey(reason)];

    /// <summary>
    /// Raison d'un échec. Réseau : requête refusée ou coupée, délai dépassé (HttpClient lève alors
    /// une annulation que personne n'a demandée ; celle de l'élément ne passe jamais par ici).
    /// Disque : droits, disque plein, nom refusé. Les lectures et écritures d'un flux sont classées
    /// à la source (DownloadStreamToFileAsync) ; une IOException qui arrive nue vient donc du
    /// système de fichiers (dossier de l'album, fichier temporaire).
    /// </summary>
    private static FailureReason ReasonOf(Exception ex) => ex switch
    {
        DownloadFailedException known => known.Reason,
        HttpRequestException or TimeoutException or OperationCanceledException => FailureReason.Interrupted,
        IOException or UnauthorizedAccessException => FailureReason.WriteFailed,
        _ => FailureReason.Error
    };

    /// <summary>Retient un échec dans l'élément en cours, aussitôt : un arrêt en cours de passage ne le
    /// perd pas. Une piste déjà listée est remplacée ; un album entier (TrackId 0) s'ajoute.</summary>
    private void RecordFailure(ItemRun run, FailedTrack failed)
    {
        var item = run.Item;
        lock (_gate)
        {
            var others = failed.TrackId > 0
                ? item.FailedTracks.Where(f => f.TrackId != failed.TrackId)
                : item.FailedTracks;
            item.FailedTracks = others.Append(failed).ToList();
            MarkQueueDirtyLocked(item.OwnerId);
        }
        RaiseQueueChanged(item.OwnerId);
    }

    /// <summary>Nombre de pistes de l'album entier, lu sur sa fiche au passage.</summary>
    private void SetAlbumTrackCount(QueueItem item, int count)
    {
        if (count <= 0) return;
        bool changed;
        lock (_gate)
        {
            changed = item.AlbumTrackCount != count;
            if (changed)
            {
                item.AlbumTrackCount = count;
                MarkQueueDirtyLocked(item.OwnerId);
            }
        }
        if (changed) RaiseQueueChanged(item.OwnerId);
    }

    // ─── Album ───

    /// <param name="only">Pistes cochées dans la Recherche, ou pistes en échec à réessayer ; null pour
    /// toutes. Les autres sont ignorées ; dossiers, modèles, pochette, tags et bonus restent ceux de
    /// l'album, et chaque fichier garde son vrai numéro de piste.</param>
    /// <param name="record">Élément « album » de la file, qui retient les pistes acquises ; null quand
    /// l'album fait partie d'une discographie, d'un label ou des favoris.</param>
    private async Task DownloadAlbumAsync(ItemRun run, string albumId, IReadOnlyCollection<int>? only = null,
        QueueItem? record = null)
    {
        var album = await _api.GetAlbumFullAsync(albumId);
        run.Progress.CurrentAlbum = album;

        var tracks = album.Tracks?.Items ?? new List<QobuzTrack>();
        if (record != null) SetAlbumTrackCount(record, tracks.Count > 0 ? tracks.Count : album.TracksCount);

        var s = run.Settings;
        // Non diffusable : un échec, et non plus un album « terminé » sans un fichier.
        if (!album.Streamable && s.StreamableCheck)
            throw new DownloadFailedException(FailureReason.NotStreamable, run.L["log.notStreamable"]);

        // Qobuz renvoie parfois une fiche d'album sans aucune piste, puis la bonne quelques minutes
        // plus tard. Sans ce test, l'élément finissait « terminé » sur un dossier ne contenant que
        // la pochette, sans une ligne au journal. Testé avant de créer le dossier : rien n'est écrit
        // sur le disque. L'exception fait échouer l'élément ; dans une discographie, elle est
        // consignée comme l'échec de cet album, et les suivants continuent.
        if (tracks.Count == 0)
            throw new DownloadFailedException(FailureReason.NoTracks, run.L["log.albumNoTracks"]);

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

        BeginPass(run, tracks);
        for (int i = 0; i < tracks.Count; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            if (run.Lane.SkipCurrent)
            {
                run.Lane.SkipCurrent = false;
                Log(run, run.L["log.albumSkipped"]);
                // Élément « album » passé avant la fin : annulé, pas terminé. Dans une discographie,
                // l'élément continue avec l'album suivant.
                if (record != null) run.Skipped = true;
                break;
            }

            var track = tracks[i];
            var title = _templates.FormatTrackTitle(track);
            BeginTrack(run, i, title);
            var outcome = SegmentState.Failed;
            var fetched = false;

            try
            {
                // Piste indisponible ou non diffusable : consignée comme avant, et retenue comme un
                // échec, sans quoi l'album finissait « terminé ».
                var trackInfo = await _api.GetTrackAsync(track.Id.ToString());
                if (trackInfo == null)
                {
                    Log(run, run.L.T("log.trackUnavailable", track.TrackNumber));
                    RecordFailure(run, new FailedTrack(track.Id, track.TrackNumber, title, FailureReason.Unavailable));
                }
                else if (!trackInfo.Streamable && s.StreamableCheck)
                {
                    Log(run, run.L.T("log.trackNotStreamable", track.TrackNumber));
                    RecordFailure(run, new FailedTrack(track.Id, track.TrackNumber, title, FailureReason.NotStreamable));
                }
                else
                {
                    fetched = await DownloadTrackToFileAsync(run, "album", album, trackInfo, downloadPath, null);
                    // Retour normal : fichier écrit, ou déjà présent en mode « ignorer ». Une piste en
                    // échec lève, est retenue comme telle, et l'album continue avec la suivante. La
                    // bibliothèque la retient pour tous les chemins : album, discographie, label, favoris.
                    RecordTrackDone(run, record, track.Id);
                    _library.RecordAlbumTrack(run.Lane.OwnerId, album, track.Id);
                    outcome = SegmentState.Done;
                }
            }
            catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex)
            {
                Log(run, run.L.T("log.trackFailed", track.Id, ex.Message));
                RecordFailure(run, new FailedTrack(track.Id, track.TrackNumber, title, ReasonOf(ex)));
            }
            EndTrack(run, i, outcome, fetched);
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

    /// <param name="record">Élément « piste » de la file, qui retient la piste une fois acquise et en
    /// fait son passage ; null pour les pistes favorites, dont le passage est la liste.</param>
    /// <returns>Vrai si le fichier a été reçu, faux s'il était déjà sur le disque.</returns>
    private async Task<bool> DownloadSingleTrackAsync(ItemRun run, string trackId, QueueItem? record = null)
    {
        // Piste introuvable, ou sans album : un échec, et non plus un élément « terminé » sans fichier.
        var track = await _api.GetTrackAsync(trackId)
            ?? throw new DownloadFailedException(FailureReason.Unavailable, run.L["log.trackNotFound"]);

        QobuzAlbum? album = null;
        if (track.Album != null)
            album = await _api.GetAlbumFullAsync(track.Album.Id);

        if (album == null) throw new DownloadFailedException(FailureReason.Unavailable, run.L["log.albumInfoUnavailable"]);
        run.Progress.CurrentAlbum = album;

        if (record != null)
        {
            BeginPass(run, new[] { track });
            BeginTrack(run, 0, _templates.FormatTrackTitle(track));
        }

        var s = run.Settings;
        var downloadPath = _templates.CreatePath(s.DownloadLocation, s.ArtistTemplate, s.AlbumTemplate, null, album, track, null, s);
        Directory.CreateDirectory(downloadPath);

        await DownloadArtworkAsync(run, downloadPath, album);
        var fetched = await DownloadTrackToFileAsync(run, "track", album, track, downloadPath, null);
        RecordTrackDone(run, record, track.Id);
        // Rangée dans son album, pour une piste seule comme pour une piste favorite.
        _library.RecordAlbumTrack(run.Lane.OwnerId, album, track.Id);
        DeleteTempArtwork(run);

        if (record != null) EndTrack(run, 0, SegmentState.Done, fetched);
        return fetched;
    }

    /// <summary>
    /// Retient une piste acquise pendant le passage de cet élément, aussitôt, sans attendre la fin du
    /// passage : un arrêt ou une annulation en cours d'album ne perd pas les pistes déjà là, et la
    /// liste des pistes ouverte dans la Recherche les marque au fur et à mesure. Réussie, elle sort
    /// aussi des pistes en échec de l'élément.
    /// </summary>
    /// <param name="record">Élément album ou piste, qui garde ses pistes acquises ; null ailleurs.</param>
    private void RecordTrackDone(ItemRun run, QueueItem? record, int trackId)
    {
        run.Acquired++;
        var item = run.Item;
        var changed = false;
        lock (_gate)
        {
            if (item.FailedTracks.Any(f => f.TrackId == trackId))
            {
                item.FailedTracks = item.FailedTracks.Where(f => f.TrackId != trackId).ToList();
                changed = true;
            }
            // null : album entier déjà acquis (repris d'un fichier antérieur), rien à ajouter.
            if (record?.DoneTrackIds is { } done && !done.Contains(trackId))
            {
                record.DoneTrackIds = done.Append(trackId).ToList();
                changed = true;
            }
            if (changed) MarkQueueDirtyLocked(item.OwnerId);
        }
        if (changed) RaiseQueueChanged(item.OwnerId);
    }

    // ─── Playlist ───

    /// <param name="only">Pistes en échec à réessayer, null pour toute la playlist.</param>
    private async Task DownloadPlaylistAsync(ItemRun run, string playlistId, IReadOnlyCollection<int>? only = null)
    {
        var playlist = await _api.GetPlaylistFullAsync(playlistId);
        var tracks = playlist.Tracks?.Items ?? new List<QobuzTrack>();
        if (only != null)
        {
            var wanted = only.ToHashSet();
            tracks = tracks.Where(t => wanted.Contains(t.Id)).ToList();
        }
        var s = run.Settings;

        BeginPass(run, tracks);
        for (int i = 0; i < tracks.Count; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            var item = tracks[i];
            // Place dans la playlist, lue avant que UseItemPosInPlaylist ne la recopie.
            var number = item.Position > 0 ? item.Position : item.TrackNumber;
            var title = _templates.FormatTrackTitle(item);
            BeginTrack(run, i, title);
            var outcome = SegmentState.Failed;
            var fetched = false;

            try
            {
                if (s.UseItemPosInPlaylist) item.TrackNumber = item.Position;

                var trackInfo = await _api.GetTrackAsync(item.Id.ToString());
                QobuzAlbum? album = trackInfo?.Album != null ? await _api.GetAlbumFullAsync(trackInfo.Album.Id) : null;
                if (trackInfo == null || album == null)
                {
                    // Jusqu'ici passée sans un mot : une piste que Qobuz ne sert pas est un échec.
                    Log(run, run.L.T("log.trackUnavailable", number));
                    RecordFailure(run, new FailedTrack(item.Id, number, title, FailureReason.Unavailable));
                }
                else
                {
                    run.Progress.CurrentAlbum = album;

                    var downloadPath = _templates.CreatePath(s.DownloadLocation, s.ArtistTemplate, s.AlbumTemplate, s.PlaylistTemplate, album, item, playlist, s);
                    Directory.CreateDirectory(downloadPath);

                    await DownloadArtworkAsync(run, downloadPath, album);
                    fetched = await DownloadTrackToFileAsync(run, "playlist", album, item, downloadPath, playlist);
                    RecordTrackDone(run, null, item.Id);
                    // Comptée pour la playlist, dont elle rejoint le dossier, pas pour son album.
                    _library.RecordPlaylistTrack(run.Lane.OwnerId, playlist, item.Id);
                    DeleteTempArtwork(run);
                    outcome = SegmentState.Done;
                }
            }
            catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex)
            {
                Log(run, run.L.T("log.playlistTrackFailed", item.Id, ex.Message));
                RecordFailure(run, new FailedTrack(item.Id, number, title, ReasonOf(ex)));
            }
            EndTrack(run, i, outcome, fetched);
        }
    }

    // ─── Artist ───
    // Discographie, label, favoris : un album en échec est consigné, compté dans l'élément (piste 0,
    // titre de l'album), et les suivants continuent. La carte suit l'album en cours.

    private static string AlbumTitle(QobuzAlbum a) => a.Title + (a.Version != null ? $" ({a.Version})" : "");

    private async Task DownloadArtistAsync(ItemRun run, string artistId)
    {
        var artist = await _api.GetArtistFullAsync(artistId);
        var albums = artist.Albums?.Items ?? new List<QobuzAlbum>();
        int total = albums.Count;

        for (int i = 0; i < total; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            if (run.Lane.SkipCurrent) { run.Lane.SkipCurrent = false; Log(run, run.L["log.albumSkipped"]); continue; }

            StartPart(run, i + 1, total, AlbumTitle(albums[i]));
            try { await DownloadAlbumAsync(run, albums[i].Id); }
            catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex)
            {
                Log(run, run.L.T("log.albumFailed", albums[i].Id, ex.Message));
                RecordFailure(run, new FailedTrack(0, 0, AlbumTitle(albums[i]), ReasonOf(ex)));
            }
            finally
            {
                // Album fini, normalement ou non : un « Passer » arrivé après sa dernière piste ne
                // vise pas l'album suivant.
                run.Lane.SkipCurrent = false;
            }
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

            StartPart(run, i + 1, total, AlbumTitle(albums[i]));
            try { await DownloadAlbumAsync(run, albums[i].Id); }
            catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex)
            {
                Log(run, run.L.T("log.albumFailed", albums[i].Id, ex.Message));
                RecordFailure(run, new FailedTrack(0, 0, AlbumTitle(albums[i]), ReasonOf(ex)));
            }
            finally
            {
                // Album fini, normalement ou non : un « Passer » arrivé après sa dernière piste ne
                // vise pas l'album suivant.
                run.Lane.SkipCurrent = false;
            }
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
            StartPart(run, i + 1, total, AlbumTitle(albums[i]));
            try { await DownloadAlbumAsync(run, albums[i].Id); }
            catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex)
            {
                Log(run, run.L.T("log.favAlbumFailed", albums[i].Id, ex.Message));
                RecordFailure(run, new FailedTrack(0, 0, AlbumTitle(albums[i]), ReasonOf(ex)));
            }
            finally
            {
                // Album fini, normalement ou non : un « Passer » arrivé après sa dernière piste ne
                // vise pas l'album suivant.
                run.Lane.SkipCurrent = false;
            }
        }
    }

    /// <summary>Pistes favorites : un seul passage pour toute la liste, comme une playlist.</summary>
    private async Task DownloadFavoritesTracksAsync(ItemRun run)
    {
        var favs = await _api.GetFavoritesAsync(_settings.Settings.UserId, "tracks");
        if (favs?.Tracks?.Items == null) return;

        var tracks = favs.Tracks.Items;
        BeginPass(run, tracks);
        for (int i = 0; i < tracks.Count; i++)
        {
            run.Ct.ThrowIfCancellationRequested();
            var title = _templates.FormatTrackTitle(tracks[i]);
            BeginTrack(run, i, title);
            var outcome = SegmentState.Failed;
            var fetched = false;
            try
            {
                fetched = await DownloadSingleTrackAsync(run, tracks[i].Id.ToString());
                outcome = SegmentState.Done;
            }
            catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex)
            {
                Log(run, run.L.T("log.favTrackFailed", tracks[i].Id, ex.Message));
                RecordFailure(run, new FailedTrack(tracks[i].Id, tracks[i].TrackNumber, title, ReasonOf(ex)));
            }
            EndTrack(run, i, outcome, fetched);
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
            catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
            catch (SubscriptionRequiredException) { throw; }
            catch (Exception ex)
            {
                Log(run, run.L.T("log.favArtistFailed", artist.Id, ex.Message));
                RecordFailure(run, new FailedTrack(0, 0, artist.Name, ReasonOf(ex)));
            }
        }
    }

    // ─── Core: download a single track to file ───

    /// <returns>Vrai si le fichier a été reçu ; faux s'il était déjà sur le disque (mode « ignorer »).
    /// Un échec lève <see cref="DownloadFailedException"/> avec sa raison, ou
    /// <see cref="SubscriptionRequiredException"/>.</returns>
    private async Task<bool> DownloadTrackToFileAsync(ItemRun run, string downloadType, QobuzAlbum album, QobuzTrack track, string downloadPath, QobuzPlaylist? playlist)
    {
        var s = run.Settings;
        var l = run.L;
        var ct = run.Ct;

        // Même composition que l'exemple des Paramètres (TemplateService.TrackFilePath).
        var filePath = _templates.TrackFilePath(downloadPath, downloadType, album, track, playlist, s);

        if (s.DuplicateFileMode == "skip" && System.IO.File.Exists(filePath))
        {
            Log(run, l.T("log.fileExists", track.TrackNumber));
            return false;
        }

        var configPath = Environment.GetEnvironmentVariable("CONFIG_PATH") ?? "/config";
        var tempDir = Path.Combine(configPath, "qbdlx-temp");
        try { Directory.CreateDirectory(tempDir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DownloadFailedException(FailureReason.WriteFailed, ex.Message, ex);
        }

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
                catch (OperationCanceledException) when (run.Ct.IsCancellationRequested) { throw; }
                catch (SubscriptionRequiredException) { throw; }
                catch (DownloadFailedException ex) when (ex.Reason == FailureReason.WriteFailed)
                {
                    // Disque plein ou dossier interdit : une autre qualité ou un autre essai n'y
                    // changerait rien.
                    try { if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile); } catch { }
                    throw;
                }
                catch (Exception ex)
                {
                    // Coupure, délai dépassé, réponse refusée : essais habituels, puis qualité inférieure.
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

            // Aucune erreur, seulement des qualités refusées ou des extraits : Qobuz ne sert pas cette
            // piste. Sinon, la dernière erreur dit pourquoi ; le réseau est le cas courant.
            if (lastError == null)
                throw new DownloadFailedException(FailureReason.Unavailable, "Téléchargement impossible (toutes qualités échouées)");
            throw new DownloadFailedException(ReasonOf(lastError), lastError.Message, lastError);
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
                return false;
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

        // Tags, dossier, déplacement : un échec ici n'est pas une coupure réseau, mais un fichier
        // impossible à écrire (droits, disque plein, nom refusé).
        try
        {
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
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DownloadFailedException(FailureReason.WriteFailed, ex.Message, ex);
        }
        Log(run, l["log.done"]);
        return true;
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

    /// <summary>Télécharge l'URL signée d'un trait ; lève à tout échec, l'appelant gère le repli. Le
    /// segment de la piste repart de zéro à chaque flux, et se remplit au prorata des octets reçus ;
    /// sans taille annoncée, il reste vide et la piste ne compte qu'à sa fin. Les échecs sont classés
    /// ici, où l'on sait encore qui a échoué : la réception (connexion interrompue) ou l'écriture du
    /// fichier temporaire (disque plein, droits), qui lèvent toutes deux des IOException.</summary>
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
        var buffer = new byte[81920];

        // Octets comptés par la boucle, débit échantillonné par Measure. La dernière vitesse affichée
        // reste en place jusqu'à la première mesure de ce flux.
        var meter = new StreamMeter(totalBytes, Environment.TickCount64);
        lock (run.Sync) run.Stream = meter;
        SetFraction(run, 0);
        RaiseProgress(run.Lane, force: true);

        try
        {
            FileStream fs;
            try { fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.Read, 81920, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new DownloadFailedException(FailureReason.WriteFailed, ex.Message, ex);
            }

            await using (fs)
            {
                Stream contentStream;
                try { contentStream = await response.Content.ReadAsStreamAsync(ct); }
                catch (Exception ex) when (ex is IOException or HttpRequestException)
                {
                    throw new DownloadFailedException(FailureReason.Interrupted, ex.Message, ex);
                }

                await using (contentStream)
                {
                    while (true)
                    {
                        int read;
                        try { read = await contentStream.ReadAsync(buffer, ct); }
                        catch (Exception ex) when (ex is IOException or HttpRequestException)
                        {
                            throw new DownloadFailedException(FailureReason.Interrupted, ex.Message, ex);
                        }
                        if (read == 0) break;

                        try { await fs.WriteAsync(buffer.AsMemory(0, read), ct); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            throw new DownloadFailedException(FailureReason.WriteFailed, ex.Message, ex);
                        }
                        var received = Interlocked.Add(ref meter.Received, read);

                        // Cadencement de l'affichage par RaiseProgress(force: false), propre à chaque file.
                        if (totalBytes > 0)
                        {
                            SetFraction(run, (double)received / totalBytes);
                            RaiseProgress(run.Lane, force: false);
                        }
                    }
                }

                // Vidage ici plutôt qu'à la fermeture : un disque plein s'y révèle, et reste un échec
                // d'écriture.
                try { await fs.FlushAsync(ct); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new DownloadFailedException(FailureReason.WriteFailed, ex.Message, ex);
                }
            }
        }
        finally
        {
            lock (run.Sync)
                if (run.Stream == meter) run.Stream = null;
        }

        var total = Interlocked.Read(ref meter.Received);
        if (totalBytes > 0 && total < totalBytes)
        {
            throw new DownloadFailedException(FailureReason.Interrupted, $"Téléchargement incomplet : {total}/{totalBytes} octets");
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
