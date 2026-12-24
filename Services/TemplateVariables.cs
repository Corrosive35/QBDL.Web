using System.Text.RegularExpressions;

namespace QBDL.Web.Services;

/// <summary>
/// Variables de modèle, pour les Paramètres : affichage d'un modèle en étiquettes et insertion au
/// curseur. Le remplacement reste l'affaire de <see cref="TemplateService.ApplyTemplate"/> : une
/// variable absente d'ici s'affiche en texte simple, sans rien changer au nom produit.
/// </summary>
public static class TemplateVariables
{
    /// <summary>Variable telle qu'elle s'écrit (%AlbumTitle%), et clé de son nom lisible ; null
    /// pour les variantes du contrôle parental, qui gardent leur nom technique.</summary>
    public sealed record Variable(string Token, string? LabelKey)
    {
        /// <summary>Nom technique sans les %, affiché quand il n'y a pas de nom lisible.</summary>
        public string Name => Token.Trim('%');
    }

    /// <summary>Groupe de la liste « Toutes les variables » ; Folded pour les longues listes du
    /// contrôle parental, repliées par défaut comme avant.</summary>
    public sealed record Section(string TitleKey, bool Folded, IReadOnlyList<Variable> Variables);

    /// <summary>Morceau d'un modèle : une variable reconnue, ou du texte tel quel.</summary>
    public readonly record struct Piece(string Text, Variable? Variable);

    // Même découpage que TemplateService : %…% au plus court, sans tenir compte de la casse.
    private static readonly Regex PercentRegex = new(@"%(.*?)%", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static Variable V(string name) => new($"%{name}%", "settings.templates.var." + name.ToLowerInvariant());

    // Contrôle parental : 18 variantes par préfixe, dans l'ordre de l'ancienne liste.
    private static readonly string[] ParentalSuffixes =
    {
        "", "Short", "ifEx", "ifExShort", "ifCl", "ifClShort",
        "Enclosed", "Enclosed[]", "EnclosedShort", "EnclosedShort[]",
        "ifExEnclosed", "ifExEnclosed[]", "ifExEnclosedShort", "ifExEnclosedShort[]",
        "ifClEnclosed", "ifClEnclosed[]", "ifClEnclosedShort", "ifClEnclosedShort[]",
    };

    private static Variable[] Parental(string prefix) =>
        ParentalSuffixes.Select(s => new Variable($"%{prefix}{s}%", null)).ToArray();

    public static readonly IReadOnlyList<Section> Sections = new[]
    {
        new Section("settings.templates.section.release", false, new[]
        {
            V("AlbumID"), V("AlbumURL"), V("AlbumGenre"), V("AlbumComposer"), V("AlbumTitle"),
            V("Label"), V("Copyright"), V("UPC"), V("ReleaseDate"), V("Year"), V("ReleaseType"),
            V("ArtistName"), V("Format"), V("FormatWithQuality"), V("FormatWithHiResQuality"),
            V("BitDepth"), V("SampleRate"),
        }),
        new Section("settings.templates.section.parentalRelease", true, Parental("AlbumPA")),
        new Section("settings.templates.section.track", false, new[]
        {
            V("TrackArtist"), V("TrackComposer"), V("TrackID"), V("TrackNumber"), V("TrackTitle"),
            V("ISRC"), V("TrackFormat"), V("TrackFormatWithQuality"), V("TrackFormatWithHiResQuality"),
            V("TrackBitDepth"), V("TrackSampleRate"),
        }),
        new Section("settings.templates.section.parentalTrack", true, Parental("TrackPA")),
        new Section("settings.templates.section.playlist", false, new[]
        {
            V("PlaylistID"), V("PlaylistTitle"), V("Format"), V("FormatWithQuality"), V("FormatWithHiResQuality"),
        }),
        new Section("settings.templates.section.cd", false, new[] { V("DiscNumber") }),
    };

    // Format & co. figurent dans deux groupes : la première occurrence suffit.
    private static readonly Dictionary<string, Variable> ByToken = Sections
        .SelectMany(s => s.Variables)
        .GroupBy(v => v.Token, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Variable connue pour ce %Mot%, quelle qu'en soit la casse, ou null.</summary>
    public static Variable? Find(string token) => ByToken.GetValueOrDefault(token);

    /// <summary>Découpe un modèle en texte et variables, dans l'ordre. Un %Mot% inconnu reste du
    /// texte, comme un % isolé.</summary>
    public static List<Piece> Split(string? template)
    {
        var pieces = new List<Piece>();
        if (string.IsNullOrEmpty(template)) return pieces;

        int last = 0;
        foreach (Match m in PercentRegex.Matches(template))
        {
            if (Find(m.Value) is not { } variable) continue;
            if (m.Index > last) pieces.Add(new Piece(template[last..m.Index], null));
            pieces.Add(new Piece(m.Value, variable));
            last = m.Index + m.Length;
        }
        if (last < template.Length) pieces.Add(new Piece(template[last..], null));
        return pieces;
    }
}
