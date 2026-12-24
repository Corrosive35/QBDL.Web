namespace QBDL.Web.Services;

public enum LibrarySort { Recent, Artist, Album }

/// <summary>
/// Tri et vue de la page Bibliothèque, gardés pendant la visite (le circuit) : d'une page à l'autre
/// on les retrouve, sans nouveau réglage enregistré. Le filtre et la capsule repartent à zéro.
/// </summary>
public sealed class LibraryViewState
{
    public LibrarySort Sort { get; set; } = LibrarySort.Recent;
    public bool Grid { get; set; } = true;
}
