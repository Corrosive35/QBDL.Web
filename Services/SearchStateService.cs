using QBDL.Web.Models;

namespace QBDL.Web.Services;

/// <summary>Onglet des résultats ; « Tout » montre le début de chacun des trois.</summary>
public enum SearchTab { All, Albums, Tracks, Artists }

/// <summary>Filtre de type des sorties, proposé seulement si
/// <see cref="ReleaseTypes.CanSplit"/>.</summary>
public enum ReleaseFilter { All, Albums, EpSingles }

/// <summary>
/// Recherche d'un compte, gardée d'une page à l'autre (SearchStateStore) : texte, résultats,
/// onglet, tris, filtres, position de défilement, et la dernière page d'artiste ouverte. La
/// sélection, elle, appartient à la page.
/// </summary>
public class SearchStateService
{
    /// <summary>Texte du champ, tel qu'il est saisi.</summary>
    public string Query { get; set; } = "";

    /// <summary>Texte de la recherche dont les résultats sont affichés ; null : écran
    /// d'ouverture.</summary>
    public string? Searched { get; set; }

    /// <summary>Numéro de la dernière recherche lancée : une réponse d'une recherche antérieure,
    /// arrivée après, est ignorée.</summary>
    public int Generation { get; set; }

    /// <summary>Requêtes de la recherche en cours qui n'ont pas encore répondu.</summary>
    public int Pending { get; set; }

    /// <summary>Une réponse de la recherche portant ce numéro vient d'être rangée : la page qui
    /// l'affiche se redessine, y compris une page rouverte depuis son lancement.</summary>
    public event Action<int>? Updated;

    public void NotifyUpdated(int generation) => Updated?.Invoke(generation);

    public SearchTab Tab { get; set; } = SearchTab.All;

    // Résultats des trois requêtes, null tant qu'elles n'ont pas répondu. Une requête en échec
    // laisse sa liste à null et lève son drapeau, sans toucher aux deux autres.
    public List<QobuzAlbum>? Albums { get; set; }
    public List<QobuzTrack>? Tracks { get; set; }
    public List<QobuzArtist>? Artists { get; set; }
    public bool AlbumsFailed { get; set; }
    public bool TracksFailed { get; set; }
    public bool ArtistsFailed { get; set; }

    // Tri de chaque liste : gardé comme les résultats, pour le retrouver au retour sur la page.
    public SearchSort AlbumSort { get; set; } = SearchSort.Relevance;
    public SearchSort TrackSort { get; set; } = SearchSort.Relevance;
    public SearchSort ArtistSort { get; set; } = SearchSort.Relevance;

    // Filtres de l'onglet Albums. Le type ne s'applique que s'il est proposé.
    public bool HiResOnly { get; set; }
    public ReleaseFilter AlbumType { get; set; } = ReleaseFilter.All;

    /// <summary>Défilement des résultats, rendu au retour de la page d'un artiste.</summary>
    public double ResultsScroll { get; set; }

    // ─── Page d'artiste ───
    // Mémoire de la dernière discographie chargée : la rouvrir ne la redemande pas. La page garde
    // son propre artiste ; un autre appareil du compte peut en ouvrir un autre.
    public int ArtistId { get; set; }
    public QobuzArtist? Artist { get; set; }

    /// <summary>Une discographie se lit d'abord par ses sorties les plus récentes.</summary>
    public SearchSort ArtistAlbumSort { get; set; } = SearchSort.DateDesc;
    public ReleaseFilter ArtistType { get; set; } = ReleaseFilter.Albums;
    public bool HideDownloaded { get; set; }
}

/// <summary>
/// Type des sorties, d'après la valeur reçue de Qobuz (QobuzAlbum.ReceivedProductType) et jamais
/// devinée : EP et singles d'un côté (« ep », « single », et toute écriture qui les réunit), tout
/// autre type connu de l'autre (album, live, compilation…).
/// </summary>
public static class ReleaseTypes
{
    /// <summary>true : EP ou single ; false : album ou autre type connu ; null : type
    /// absent.</summary>
    public static bool? IsEpOrSingle(QobuzAlbum album)
    {
        var type = album.ReceivedProductType?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(type)) return null;
        return type.StartsWith("ep", StringComparison.Ordinal) || type.Contains("single", StringComparison.Ordinal);
    }

    /// <summary>Le classement n'est proposé que si toutes les sorties ont un type reçu, et qu'il y
    /// en a au moins une de chaque côté.</summary>
    public static bool CanSplit(IReadOnlyCollection<QobuzAlbum>? albums)
    {
        if (albums is not { Count: > 0 }) return false;
        bool eps = false, others = false;
        foreach (var a in albums)
        {
            switch (IsEpOrSingle(a))
            {
                case null: return false;
                case true: eps = true; break;
                default: others = true; break;
            }
        }
        return eps && others;
    }

    public static IEnumerable<QobuzAlbum> Filter(IEnumerable<QobuzAlbum> albums, ReleaseFilter filter) => filter switch
    {
        ReleaseFilter.Albums => albums.Where(a => IsEpOrSingle(a) == false),
        ReleaseFilter.EpSingles => albums.Where(a => IsEpOrSingle(a) == true),
        _ => albums
    };
}
