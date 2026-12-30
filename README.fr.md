# QBDL.Web

[English](README.md) | **Français**

Application web auto-hébergée pour télécharger de la musique en haute qualité depuis Qobuz. Construite avec Blazor Server (.NET 8) et conçue pour tourner dans Docker.

[![GitHub](https://img.shields.io/github/v/tag/Corrosive35/QBDL.Web?sort=semver&logo=github&label=GitHub)](https://github.com/Corrosive35/QBDL.Web)
[![Docker Hub](https://img.shields.io/docker/v/thimble9057/qobuzdlx.web?sort=semver&logo=docker&label=Docker%20Hub)](https://hub.docker.com/r/thimble9057/qobuzdlx.web)
[![Docker pulls](https://img.shields.io/docker/pulls/thimble9057/qobuzdlx.web?logo=docker)](https://hub.docker.com/r/thimble9057/qobuzdlx.web)
[![QBDL.Remote](https://img.shields.io/github/v/tag/Corrosive35/QBDL.Remote?sort=semver&logo=android&label=QBDL.Remote)](https://github.com/Corrosive35/QBDL.Remote)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)
[![License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

---

## Fonctionnalités

- **Interface web** — Thème sombre, adaptée à toutes les tailles d'écran, accessible depuis
  n'importe quel navigateur
- **Application Android** — Une coquille WebView qui pointe vers votre propre serveur
  ([QBDL.Remote](https://github.com/Corrosive35/QBDL.Remote)), ainsi qu'une PWA installable si
  vous préférez le navigateur
- **Plusieurs types de téléchargement** — Albums, pistes, playlists, artistes, labels, favoris
- **Comptes utilisateurs** — Des comptes gérés par un administrateur, qui partagent un seul
  abonnement Qobuz ; chaque utilisateur a son propre dossier de téléchargement, sa qualité, ses
  modèles, ses options de tagage, sa langue et sa file d'attente
- **Téléchargements en parallèle** — Tous les utilisateurs téléchargent en même temps, sans attendre
  les autres
- **Interface bilingue** — Français et anglais, au choix de chaque utilisateur ; la langue du
  navigateur s'applique tant qu'aucun choix n'est fait
- **Recherche** — Recherche sur Qobuz depuis l'interface, avec des résultats en onglets Tout,
  Albums, Pistes et Artistes, tri par titre, artiste, date de sortie, qualité ou nombre de pistes,
  et recherches récentes ; un album s'ouvre pour ne télécharger que les pistes cochées, et la page
  d'un artiste télécharge d'un clic toutes les sorties manquantes
- **Bibliothèque** — Les albums et playlists téléchargés par chaque utilisateur, avec les pistes
  obtenues (« 3 sur 12 ») ; un album s'ouvre pour télécharger les pistes qui manquent
- **Téléchargements en lot** — Collez plusieurs URL et téléchargez-les toutes d'un coup
- **4 niveaux de qualité** — MP3 320, FLAC 16 bits, FLAC 24 bits (jusqu'à 96 kHz), FLAC 24 bits
  (jusqu'à 192 kHz)
- **Tags complets** — ID3v2.4 (MP3) et Vorbis Comments (FLAC), avec plus de 25 tags configurables
- **Nommage personnalisable des fichiers et dossiers** — Plus de 60 variables de modèle pour nommer
  artistes, albums et pistes
- **Pochettes** — Pochette intégrée aux fichiers et enregistrée sur le disque, tailles configurables
- **Bonus** — Télécharge les contenus bonus (livrets, etc.) quand il y en a
- **Correction des MD5 FLAC** — Réparation automatique facultative de la somme de contrôle MD5
- **Progression en temps réel** — Avancement mesuré sur la durée des pistes et les octets reçus,
  vitesse, temps restant et journal en direct ; les pistes en échec sont listées avec leur raison et
  se réessaient seules
- **État du compte** — Formule d'abonnement, date d'expiration et droits de streaming affichés dans
  les Paramètres (y compris avec une connexion par jeton) ; quand l'abonnement a expiré, les
  téléchargements s'arrêtent sur un message clair au lieu d'échouer piste après piste
- **Réglages persistants** — Toute la configuration est enregistrée en JSON et survit aux
  redémarrages
- **Connexion** — Identifiant et mot de passe propres à chaque compte ; une connexion dure 30 jours
  par appareil et survit aux redémarrages du conteneur
- **Prêt pour Docker** — Image Alpine multi-étapes, légère et portable

---

## Captures d'écran

| Téléchargement | Recherche |
|:---:|:---:|
| ![Téléchargement](screenshots/downloader.png) | ![Recherche](screenshots/search.png) |
| **Paramètres** | **Utilisateurs** |
| ![Paramètres](screenshots/settings.png) | ![Utilisateurs](screenshots/users.png) |

---

## Démarrage rapide (Docker)

### Avec Docker Run

```bash
docker run -d \
  --name qobuzdlx \
  -p 8080:8080 \
  -v /path/to/downloads:/downloads \
  -v /path/to/config:/config \
  --restart unless-stopped \
  thimble9057/qobuzdlx.web
```

### Avec Docker Compose

Créez un fichier `docker-compose.yml` :

```yaml
services:
  qobuzdlx:
    image: thimble9057/qobuzdlx.web
    container_name: qobuzdlx
    ports:
      - "8080:8080"
    volumes:
      - /path/to/downloads:/downloads
      - /path/to/config:/config
    restart: unless-stopped
```

Puis lancez :

```bash
docker-compose up -d
```

Ouvrez ensuite votre navigateur à l'adresse **http://localhost:8080**

---

## Volumes

| Chemin | Description |
|------|-------------|
| `/downloads` | Dossier où sont enregistrés les fichiers musicaux téléchargés |
| `/config` | Configuration persistante : `settings.json` (compte Qobuz partagé), `users.json` (comptes et leurs réglages), `logs/` (journal de téléchargement de chaque compte), `queue/` (file d'attente de chaque compte) et `library/` (bibliothèque de chaque compte) |

### Droits sur les fichiers

L'application ne tourne jamais en root. Par défaut, elle tourne sous l'**UID 1000** et le
**GID 1000** ; `PUID` et `PGID` permettent de choisir un autre utilisateur, par exemple
`-e PUID=99 -e PGID=100` (`nobody:users`) sur Unraid.

Au démarrage, le conteneur prend possession de `/config` (récursivement) et du dossier `/downloads`
lui-même (jamais de son contenu) quand cet utilisateur ne peut pas y écrire, par exemple un dossier
que Docker vient de créer en root. S'il n'y parvient pas, il s'arrête et affiche la commande `chown`
à lancer sur l'hôte. Quand une installation existante passe à un autre utilisateur (de 1000 à
99:100, par exemple), ce que l'utilisateur précédent possédait dans `/downloads` est transféré au
nouveau une seule fois, permissions inchangées. Un conteneur lancé avec `--user` tourne sous cet
utilisateur et ignore `PUID` et `PGID`.

---

## Configuration

### Comptes

Sur une nouvelle installation, la première visite demande de **créer le compte administrateur**.
Les administrateurs gèrent ensuite les autres comptes depuis **Paramètres → Utilisateurs** :
création, renommage, changement de rôle, réinitialisation du mot de passe, choix du dossier de
téléchargement (`/downloads/<identifiant>` par défaut) ou suppression. Supprimer un compte ne
supprime jamais ses fichiers.

- **Dossier de téléchargement** — Fixé par un administrateur uniquement, en lecture seule pour
  l'utilisateur. Ce doit être un chemin absolu, qui ne peut être ni `/` ni situé dans `/config`.
- **Paramètres** — Qualité, modèles, tagage, pochette et options avancées sont propres à chaque
  utilisateur.
- **File d'attente** — Chaque utilisateur ne voit et ne pilote que sa propre file et son propre
  journal. Les utilisateurs téléchargent en parallèle ; dans une même file, les éléments sont
  traités un par un, dans l'ordre.
- **Langue** — Le choix de chaque utilisateur est enregistré sur son compte.
- **Mot de passe** — Chacun change le sien depuis Paramètres → *Mon compte*. Le changer déconnecte
  les autres appareils de cet utilisateur, pas ceux des autres.

**La mise à jour depuis la 1.6 ou une version antérieure** est automatique. Si un mot de passe
d'accès était défini, il devient le mot de passe d'un compte administrateur nommé **`admin`**, qui
conserve vos réglages, votre dossier et votre langue. Sinon, la première visite affiche l'écran
*créez le compte administrateur*, et le compte que vous créez hérite de ces réglages. Une copie de
la configuration précédente est conservée sous `settings.json.pre-1.7.0.bak`. Chaque appareil doit
se connecter une fois après la mise à jour.

### Connexion

Seul un administrateur peut connecter ou déconnecter le compte Qobuz, que tous les utilisateurs
partagent ensuite. Tant qu'il n'est pas connecté, les autres utilisateurs voient un message
d'attente. Deux façons de le connecter :

- **Se connecter avec Qobuz** — Ouvre la page de connexion de Qobuz ; vous vous y connectez, puis
  revenez avec le compte connecté. QBDL ne voit jamais votre mot de passe. Qobuz renvoie le
  navigateur à l'adresse par laquelle QBDL est ouvert : il n'y a donc rien à configurer. Dans
  l'application Android, la page s'ouvre dans le navigateur du téléphone, qui rouvre ensuite
  l'application (application 1.3.0 ou ultérieure).
  Sur un ordinateur, vous revenez directement dans l'application ; dans le navigateur du téléphone,
  une page indique le compte connecté. Qobuz fournit le compte déjà connecté dans ce navigateur :
  pour changer de compte, déconnectez-vous d'abord de qobuz.com dans ce navigateur.
- **Jeton** — Collez un jeton d'authentification utilisateur existant dans le cadre *Jeton* ; c'est
  la solution de secours

Qobuz n'accepte plus la connexion par e-mail et mot de passe depuis des applications tierces : cette
option a donc disparu.

L'application récupère automatiquement les `app_id` et `app_secret` nécessaires depuis le lecteur
web de Qobuz. Pour un jeton, vous pouvez aussi indiquer vos propres valeurs dans
*App ID / Secret personnalisés*.

Un jeton n'est accepté qu'avec l'`app_id` pour lequel il a été émis. Si Qobuz le refuse — invalide,
expiré ou émis pour une autre application, la réponse ne précise pas laquelle de ces causes —,
utilisez *Se connecter avec Qobuz*, copiez un jeton depuis play.qobuz.com, ou renseignez l'App ID
et l'App Secret de l'application qui l'a émis dans *App ID / Secret personnalisés*. Les échecs de
connexion sont journalisés en avertissement (`docker logs`), jamais avec le jeton, le secret ou le
mot de passe.

### Qualité

Choisissez la qualité audio souhaitée dans la page Paramètres :

| Option | Format | ID de qualité |
|--------|--------|------------|
| MP3 320 | `.mp3` | 5 |
| FLAC 16bit | `.flac` | 6 |
| FLAC 24bit ≤96kHz | `.flac` | 7 |
| FLAC 24bit 192kHz | `.flac` | 27 |

### Modèles

Personnalisez l'arborescence des dossiers et des fichiers à l'aide de variables de modèle.
Structure par défaut :

```
/downloads/{ArtistName}/{AlbumTitle}/{TrackNumber} - {TrackTitle}.flac
```

Modèles disponibles :

| Modèle | Par défaut | Description |
|----------|---------|-------------|
| Artiste | `%ArtistName%` | Nom du dossier de l'artiste |
| Album | `%AlbumTitle%` | Nom du dossier de l'album |
| Piste | `%TrackNumber% - %TrackTitle%` | Nom du fichier de la piste |
| Piste (V/A) | `%TrackNumber% - %TrackArtist% - %TrackTitle%` | Nom du fichier de la piste pour les compilations |
| Playlist | `%PlaylistTitle%` | Nom du dossier de la playlist |
| Favoris | `Favorites` | Nom du dossier des favoris |
| CD | `CD %DiscNumber%` | Sous-dossier des albums à plusieurs disques |

<details>
<summary><strong>Toutes les variables de modèle</strong></summary>

**Spécifique à la sortie :**
`%AlbumID%`, `%AlbumURL%`, `%AlbumTitle%`, `%AlbumGenre%`, `%AlbumComposer%`, `%Label%`, `%Copyright%`, `%UPC%`, `%ReleaseDate%`, `%Year%`, `%ReleaseType%`, `%ArtistName%`, `%Format%`, `%FormatWithQuality%`, `%FormatWithHiResQuality%`, `%BitDepth%`, `%SampleRate%`

**Spécifique à la piste :**
`%TrackID%`, `%TrackNumber%`, `%TrackTitle%`, `%TrackArtist%`, `%TrackComposer%`, `%ISRC%`, `%TrackFormat%`, `%TrackFormatWithQuality%`, `%TrackFormatWithHiResQuality%`, `%TrackBitDepth%`, `%TrackSampleRate%`

**Spécifique à la playlist :**
`%PlaylistID%`, `%PlaylistTitle%`

**Spécifique au CD :**
`%DiscNumber%`

**Contrôle parental :**
`%TrackPA%`, `%TrackPAShort%`, `%TrackPAifEx%`, `%TrackPAEnclosed%`, `%AlbumPA%`, `%AlbumPAShort%`, `%AlbumPAifEx%`, `%AlbumPAEnclosed%` *(et d'autres variantes)*

</details>

### Tagage

Activez ou désactivez chaque tag de métadonnées depuis la page Paramètres :

Titre de l'album, Artiste de l'album, Artiste de la piste, Titre de la piste, Numéro de piste, Total des pistes, Numéro de disque, Total des disques, Genre, Année, Date de sortie, Compositeur, Copyright, Label, ISRC, UPC / Code-barres, Type de sortie, Avertissement explicite, Pochette, URL, Commentaire personnalisé

Autres options de tagage :
- Fusionner les noms d'artistes, quand une piste en a plusieurs
- Tags 'Explicit' et 'Clean' dans le titre des pistes
- Texte de commentaire personnalisé, avec la variable `%description%`

### Pochette

| Réglage | Par défaut | Description |
|---------|---------|-------------|
| Taille pochette intégrée | 600px | Taille de la pochette intégrée aux fichiers audio |
| Taille pochette sauvegardée | 600px | Taille du `cover.jpg` enregistré sur le disque |
| Sauvegarde sur le disque | Activée | Enregistre un fichier `cover.jpg` à part |

### Options avancées

| Réglage | Par défaut | Description |
|---------|---------|-------------|
| Vérification de disponibilité | Activée | Ignore les pistes non disponibles en streaming |
| Corriger auto. les MD5 manquants | Désactivée | Répare les sommes de contrôle MD5 des FLAC (nécessite la commande `flac`) |
| Télécharger les bonus | Activée | Télécharge les livrets et autres contenus bonus |
| Afficher la vitesse | Désactivée | Affiche la vitesse de téléchargement dans le journal |
| Fichiers en double | Ignorer le téléchargement | Ignore (`skip`), renomme (`rename`) ou écrase (`overwrite`) les fichiers existants |
| Journaliser les échecs | Activée | Consigne les erreurs dans le journal |

---

## Types d'URL pris en charge

| Type | Forme de l'URL | Action |
|------|-------------|--------|
| Album | `https://play.qobuz.com/album/{id}` | Télécharge toutes les pistes |
| Piste | `https://play.qobuz.com/track/{id}` | Télécharge la piste seule |
| Playlist | `https://play.qobuz.com/playlist/{id}` | Télécharge toutes les pistes de la playlist |
| Artiste | `https://play.qobuz.com/artist/{id}` | Télécharge toute la discographie |
| Label | `https://play.qobuz.com/label/{id}` | Télécharge toutes les sorties du label |
| Favoris | `https://play.qobuz.com/user/{id}/albums` | Télécharge les albums favoris |
| Favoris | `https://play.qobuz.com/user/{id}/tracks` | Télécharge les pistes favorites |
| Favoris | `https://play.qobuz.com/user/{id}/artists` | Télécharge les artistes favoris |

Les liens de la boutique Qobuz (par exemple `https://www.qobuz.com/fr-fr/album/...`) sont aussi pris en charge et convertis automatiquement.

---

## Android

Deux façons d'avoir l'application sur votre téléphone, toutes deux pointant vers votre propre
serveur.

**Installer depuis le navigateur.** Ouvrez votre instance dans Chrome et choisissez *Ajouter à
l'écran d'accueil*. Vous obtenez l'icône et une fenêtre sans barre d'adresse. Rien à compiler.

**Ou installer l'APK.** [QBDL.Remote](https://github.com/Corrosive35/QBDL.Remote) est un projet
distinct : une petite coquille WebView autour de la même interface, si bien qu'il n'y a pas de
seconde interface à maintenir. Elle apporte ce qu'un onglet de navigateur ne sait pas faire :
l'adresse du serveur est mémorisée, la rotation du téléphone ne recharge plus la page, et
l'application se rétablit d'elle-même après un passage en arrière-plan.

L'écran de configuration accepte `192.168.1.42`, `qobuz.mondomaine.fr` ou une URL complète, essaie
HTTPS puis HTTP (avec et sans le port 8080), et n'enregistre une adresse qu'une fois que `/healthz` a
répondu. Depuis la 1.7.0, le serveur exige la version **1.1.2 ou ultérieure** de QBDL.Remote :
`/healthz` annonce désormais `QBDL.Web`, et les versions antérieures refusent l'adresse lors de la
configuration. Une application déjà configurée continue de fonctionner. L'APK signée se trouve sur
sa page [Releases](https://github.com/Corrosive35/QBDL.Remote/releases), et l'application apparaît
sur le téléphone sous le nom **QobuzDL** ; les
[instructions de compilation](https://github.com/Corrosive35/QBDL.Remote/blob/main/README.fr.md#compiler-depuis-les-sources)
se trouvent dans son propre `README.fr.md`.

> **Reverse proxy :** vérifiez que les WebSockets passent par le proxy. Sans eux, SignalR se rabat
> silencieusement sur le long polling — l'application fonctionne toujours, mais chaque clic prend
> 300 à 800 ms de plus et la batterie se vide. Cherchez un `101 Switching Protocols` sur `/_blazor`
> dans DevTools › Réseau.

---

## Compiler depuis les sources

### Prérequis

- [SDK .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0)

### Lancer en local

```bash
cd QBDL.Web
dotnet run
```

L'application est alors disponible sur `http://localhost:8080`.

### Construire l'image Docker

```bash
cd QBDL.Web
docker build -t thimble9057/qobuzdlx.web .
```

---

## Pile technique

| Composant | Technologie |
|-----------|------------|
| Framework | Blazor Server (.NET 8) |
| Exécution | ASP.NET Core Kestrel |
| Tags audio | TagLibSharp 2.3.0 |
| JSON | Newtonsoft.Json 13.0.3 |
| Conteneur | Alpine Linux (build multi-étapes) |
| Outils FLAC | Commande `flac` (installée dans le conteneur) |

---

## Structure du projet

```
QBDL.Web/
├── Pages/
│   ├── Login.razor          # Connexion du compte Qobuz (administrateurs)
│   ├── Downloader.razor     # File d'attente, progression et journal
│   ├── Library.razor        # Bibliothèque : albums et playlists obtenus par le compte
│   ├── Search.razor         # Recherche, page d'artiste et album ouvert (page d'accueil)
│   ├── Settings.razor       # Réglages par utilisateur, compte Qobuz partagé, son mot de passe
│   └── Users.razor          # Ancienne adresse /users, mène à Paramètres → Utilisateurs
├── Shared/
│   ├── AlbumPanel.razor     # Panneau d'album ouvert, commun à la Bibliothèque et à la Recherche
│   ├── AlbumTrackList.razor # Pistes d'un album à cocher (Bibliothèque, Recherche)
│   ├── AppearanceSection.razor # Paramètres → Apparence : fond, taille du texte, listes, journal
│   ├── FileNamesSection.razor # Paramètres → Noms des fichiers, avec un exemple
│   ├── LibraryStatus.razor  # État d'un album de la bibliothèque (« 3 sur 12 »…)
│   ├── MainLayout.razor     # Barre latérale, écrans de connexion et de premier lancement
│   ├── SearchAlbumCard.razor # Carte d'album des résultats et des pages d'artiste
│   ├── TemplateField.razor  # Champ de modèle, lu en étiquettes
│   └── UsersSection.razor   # Gestion des comptes, dans les Paramètres (administrateurs)
├── Models/
│   ├── AppSettings.cs       # Compte Qobuz partagé
│   ├── UserAccount.cs       # Un compte de l'application
│   ├── Appearance.cs        # Apparence d'un compte et ses classes CSS
│   ├── UserSettings.cs      # Réglages de téléchargement par utilisateur (60+ propriétés)
│   └── QobuzModels.cs       # Modèles des réponses de l'API Qobuz
├── Services/
│   ├── QobuzApiService.cs   # Client de l'API Qobuz
│   ├── QobuzSignInService.cs # Connexion du compte Qobuz (Se connecter avec Qobuz, jeton)
│   ├── DownloadService.cs   # Moteur de téléchargement, une file par utilisateur
│   ├── LibraryService.cs    # Bibliothèque de chaque compte
│   ├── LibraryStore.cs      # library/<compte>.json
│   ├── LibraryViewState.cs  # Tri et vue de la Bibliothèque, gardés pendant la visite
│   ├── SettingsService.cs   # settings.json
│   ├── UserStore.cs         # users.json, règles des comptes, mise à jour depuis la 1.6
│   ├── TemplateService.cs   # Modèles de chemins et de noms de fichiers
│   ├── TemplateVariables.cs # Variables des modèles, pour les Paramètres
│   ├── TaggingService.cs    # Tags ID3v2 et Vorbis
│   ├── LocalizationService.cs # Catalogues FR/EN, langue par requête
│   ├── SearchStateStore.cs  # Dernière recherche, par utilisateur
│   ├── AppGuardService.cs   # Utilisateur courant, hachage des mots de passe
│   └── AppAccessGate.cs     # Limitation des tentatives de connexion, pour toute l'application
├── wwwroot/css/app.css      # Styles du thème sombre
├── Program.cs               # Point d'entrée de l'application
├── Dockerfile               # Build Docker multi-étapes
└── docker-compose.yml       # Configuration Compose
```

---

## Configuration requise

- Un **compte Qobuz** valide (abonnement nécessaire pour le streaming Hi-Res)
- Docker (recommandé) ou le runtime .NET 8

---

## Avertissement

**Projet personnel et non officiel.** Il n'a aucun lien avec Qobuz : il n'est ni affilié, ni
approuvé, ni soutenu, ni sponsorisé par Qobuz ou par son propriétaire. « Qobuz » est une marque de
son titulaire, employée ici à titre purement descriptif. Toutes les marques citées appartiennent à
leurs titulaires respectifs.

**Ce que contient ce dépôt.** Le code source d'un serveur que l'utilisateur héberge et administre
lui-même, et qui ne fonctionne qu'avec **son propre compte Qobuz** — un abonnement en cours est
nécessaire pour télécharger. Ce dépôt ne contient :

- aucun identifiant, jeton, clé ou secret d'application ;
- aucun contenu protégé : ni musique, ni pochette, ni logo ou élément graphique d'un tiers.

**Responsabilité de l'utilisateur.** Chacun est seul responsable de l'usage qu'il fait de ce
logiciel. Il lui appartient de respecter les conditions d'utilisation des services tiers concernés,
ainsi que la législation sur le droit d'auteur en vigueur dans son pays. Les auteurs n'encouragent
ni ne cautionnent aucun usage qui y contreviendrait, et déclinent toute responsabilité à cet égard.
Le logiciel est fourni « tel quel », sans garantie d'aucune sorte (voir [LICENSE](LICENSE)).

**Titulaires de droits.** Si vous estimez qu'un élément de ce dépôt porte atteinte à vos droits,
ouvrez une [issue](https://github.com/Corrosive35/QBDL.Web/issues) : la demande sera examinée, et
l'élément retiré promptement s'il y a lieu.

## Disclaimer

**Unofficial personal project.** It is not affiliated with, endorsed, supported or sponsored by
Qobuz or its owner. "Qobuz" is a trademark of its respective owner and is used here for
descriptive purposes only. All trademarks mentioned belong to their respective owners.

**What this repository contains.** The source code of a server that users host and run
themselves, and that only works with **their own Qobuz account** — an active subscription is
required to download. This repository contains:

- no credentials, tokens, keys or application secrets;
- no copyrighted content: no music, artwork, or third-party logos or graphics.

**User responsibility.** Users are solely responsible for how they use this software, and must
comply with the terms of service of any third-party service involved and with the copyright laws
of their country. The authors do not encourage or condone any use that would violate them, and
disclaim all liability in that regard. The software is provided "as is", without warranty of any
kind (see [LICENSE](LICENSE)).

**Rights holders.** If you believe anything in this repository infringes your rights, please
open an [issue](https://github.com/Corrosive35/QBDL.Web/issues); the request will be reviewed,
and the material promptly removed where appropriate.
