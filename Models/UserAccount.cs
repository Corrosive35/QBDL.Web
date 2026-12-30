using Newtonsoft.Json;

namespace QBDL.Web.Models;

/// <summary>Un compte de l'application. Tous partagent le même compte Qobuz.</summary>
public class UserAccount
{
    // Clé stable : c'est elle que portent le cookie et les éléments de la file. L'identifiant de
    // connexion, lui, peut être renommé par l'administrateur sans rien casser.
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsAdmin { get; set; }

    // "" = pas encore choisie : la langue suit alors le cookie, puis le navigateur.
    public string UiLanguage { get; set; } = "";

    // Apparence (Paramètres → Apparence), propre au compte. Absente de users.json tant qu'elle n'a
    // pas été choisie ; absente ou inconnue, elle vaut le réglage par défaut (Appearance), qui
    // reproduit l'affichage d'avant ces réglages. Des chaînes, pour qu'une valeur ajoutée plus tard
    // n'empêche pas une version antérieure de lire le fichier.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string? Background { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string? TextSize { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string? ListDensity { get; set; }

    // Journal de la page Téléchargement masqué (true). Absente = affiché : la propriété n'est écrite
    // que lorsqu'il est masqué. Il continue de s'enregistrer.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public bool? HideLog { get; set; }

    // Dernières recherches lancées, la plus récente en tête (UserStore.AddRecentSearch). Absentes de
    // users.json tant qu'aucune recherche n'a été lancée ; une version antérieure les ignore.
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public List<string>? RecentSearches { get; set; }

    public UserSettings Settings { get; set; } = new();
}
