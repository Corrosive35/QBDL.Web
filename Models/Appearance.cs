namespace QBDL.Web.Models;

/// <summary>
/// Valeurs de l'apparence d'un compte (<see cref="UserAccount.Background"/>, TextSize,
/// ListDensity) et classes CSS qui les appliquent. Une valeur absente ou inconnue vaut le réglage
/// par défaut, celui de l'affichage d'avant ces réglages : fond noir et blanc, texte normal, listes
/// confortables.
/// </summary>
public static class Appearance
{
    // Valeurs enregistrées dans users.json : ne pas les renommer.
    public const string Plain = "plain";
    public const string Mono = "mono";
    public const string Soft = "soft";
    public const string Vivid = "vivid";

    public const string Normal = "normal";
    public const string Large = "large";
    public const string ExtraLarge = "xlarge";

    public const string Comfortable = "comfortable";
    public const string Compact = "compact";

    public static readonly string[] Backgrounds = { Plain, Mono, Soft, Vivid };
    public static readonly string[] TextSizes = { Normal, Large, ExtraLarge };
    public static readonly string[] Densities = { Comfortable, Compact };

    public static string BackgroundOf(UserAccount? account) => Known(account?.Background, Backgrounds, Mono);
    public static string TextSizeOf(UserAccount? account) => Known(account?.TextSize, TextSizes, Normal);
    public static string DensityOf(UserAccount? account) => Known(account?.ListDensity, Densities, Comfortable);

    /// <summary>Journal affiché sur la page Téléchargement : oui, sauf s'il a été masqué
    /// (<see cref="UserAccount.HideLog"/>).</summary>
    public static bool LogShown(UserAccount? account) => account?.HideLog != true;

    private static string Known(string? value, string[] known, string fallback) =>
        value != null && known.Contains(value) ? value : fallback;

    /// <summary>Classe du fond, sur #app et sur le fond « Sillon + Mosaïque ».</summary>
    public static string BackgroundClass(string background) => background switch
    {
        Plain => "fond-uni",
        Soft => "fond-douce",
        Vivid => "fond-marquee",
        _ => "fond-nb",
    };

    /// <summary>Classes de #app : fond, taille du texte et densité des listes.</summary>
    public static string AppClasses(UserAccount account)
    {
        var size = TextSizeOf(account) switch
        {
            Large => "texte-grande",
            ExtraLarge => "texte-tres-grande",
            _ => "texte-normale",
        };
        var density = DensityOf(account) == Compact ? "listes-compactes" : "listes-confortables";
        return $"{BackgroundClass(BackgroundOf(account))} {size} {density}";
    }
}
