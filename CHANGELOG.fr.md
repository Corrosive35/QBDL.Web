# Changelog

[English](CHANGELOG.md) | **Français**

Toutes les évolutions notables de QBDL.Web (anciennement QobuzDLX.Web) sont consignées dans ce
fichier.

Le format suit [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
et le projet respecte le [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **Apparence** (Paramètres → Apparence), propre à chaque compte : appliquée aussitôt, présente
  dès le premier affichage de la page, et sans effet sur l'écran de connexion, qui reste tel quel.
  - Fond : Uni (pas de mur, aucune pochette chargée), Noir et blanc (le mur actuel, toujours par
    défaut), Couleur douce (opacité .22, flou 12 px) ou Couleur marquée (.32, 5 px). Sur un mur en
    couleur, le verre est posé sur une sous-couche sombre (.10 en douce, .25 en marquée), les
    pastilles d'état de la file reçoivent leur propre fond sombre et le texte indicatif des champs
    passe à pleine opacité : tout le texte garde 4,5:1 dans le pire cas (pochette blanche). La
    couleur marquée s'arrête à .32, la plus haute opacité tenable sans voile sur tout le contenu ;
    les lignes terminées de la file y sont estompées à .9 au lieu de .7.
  - Taille du texte : Normale, Grande ou Très grande (×1, ×1,12, ×1,25), sans zoom : toutes les
    tailles de police suivent, ainsi que la hauteur des badges et des pastilles ; les libellés de
    la barre d'onglets gardent leur taille, pour que « Téléchargement » tienne.
  - Affichage des listes : Confortable (comme avant) ou Compact, avec marges et vignettes réduites
    dans les résultats de recherche, les pistes d'un album et la file ; sur écran tactile, les
    cibles restent à 44 px.
  - Page Téléchargement : « Afficher le journal », cochée par défaut. Masqué, le journal disparaît
    entièrement de la page et continue de s'enregistrer : le réafficher rend ses lignes. Un autre
    appareil du compte ouvert sur la page suit à la prochaine mise à jour de celle-ci.
  - Pendant que la rubrique est ouverte, le mur montre les pochettes de la file du compte, et deux
    lignes de file d'exemple donnent un aperçu du résultat.
- **Bibliothèque**, socle : chaque compte garde les albums et playlists dont il a obtenu des
  pistes, dans `/config/library/<compte>.json`, à part de la file : « Effacer les terminés », le
  retrait d'un élément et la limite de 5 000 éléments terminés n'y touchent pas. Elle est
  alimentée piste par piste sur tous les chemins de téléchargement : album, piste seule (rangée
  dans son album), discographie, label et favoris ; les pistes d'une playlist comptent pour la
  playlist, dont elles rejoignent le dossier. Au premier démarrage, elle est reprise de la file
  existante, une seule fois : un album entier terminé avant que la file ne retienne ses pistes
  compte comme complet, un album dont le total est inconnu affiche son nombre de pistes sans être
  annoncé complet jusqu'à ce qu'on l'ouvre ou qu'on le retélécharge, et les pistes seules et
  playlists de la file ne sont pas reprises. Une bibliothèque vidée garde son fichier : la reprise
  ne se refait pas. La suppression d'un compte supprime son fichier ; les fichiers téléchargés ne
  sont jamais touchés.
- **Page Bibliothèque** (`/bibliotheque`), dans le menu entre Téléchargement et Paramètres, au
  bureau comme sur téléphone : albums et playlists en grille ou en liste, filtrés par artiste ou
  album (sans tenir compte des accents ni de la casse), avec les capsules Tout, Complets et
  Incomplets et leurs nombres. Un album indique « Téléchargé », « 3 sur 12 » quand une partie
  seulement des pistes est obtenue, ou « 3 pistes » tant que son total est inconnu. Tri par ajout
  récent (groupé par mois, dans la langue du compte), artiste ou album ; tri et vue sont gardés
  pendant la visite, sans nouveau réglage enregistré. Affichage par tranches de 60 avec « Afficher
  plus » et pochettes chargées au fil du défilement, pour que des milliers d'albums restent fluides. La
  page fournit ses pochettes au mur du fond et suit l'apparence du compte, taille du texte et
  listes compactes comprises. Une bibliothèque vide dit ce qui s'affichera, et que la page ne lit
  pas le disque. Sur téléphone, chaque onglet prend la largeur de son libellé : les quatre tiennent
  à 360 px.
- **Album ouvert dans la Bibliothèque** : panneau à droite au bureau, plein écran sur téléphone, à
  sa propre adresse (`/bibliotheque/<id>`), pour que le retour du navigateur, et celui d'Android
  dans l'application, le ferme. Il se ferme aussi par la croix, Échap ou un clic à côté ; le focus
  entre dans le panneau, puis revient à la carte de l'album. La liste des pistes est celle de
  « Pistes » dans la Recherche : pistes déjà obtenues marquées et décochées, manquantes cochées.
  « Compléter (9 pistes) » met les pistes manquantes dans la file, ou « Télécharger 9 pistes » si
  la sélection en contient d'autres ; le bouton est inactif sans piste cochée. « Retirer de la
  bibliothèque » demande un second clic et rappelle que les fichiers restent sur le disque. Si
  Qobuz ne répond pas, ou que l'album n'y est plus proposé, le panneau s'ouvre avec ce que la
  bibliothèque connaît et un message, et le retrait reste possible. Une playlist ouvre un panneau
  simple avec « Relancer la playlist » et le retrait.
- **Écran d'ouverture de la Recherche** : sans recherche en cours, la page montre les recherches
  récentes du compte (8 au plus, la dernière en tête, gardées après un redémarrage ; enregistrées au
  lancement d'une recherche, pas à la frappe ; la même recherche écrite avec une autre casse ou
  d'autres accents n'est gardée qu'une fois) et les derniers albums obtenus, d'après la
  bibliothèque, sur une rangée au bureau et une rangée qui défile sur téléphone, chacun ouvrant son
  album ; la rangée n'apparaît pas tant que la bibliothèque est vide. La croix du champ le vide et
  ramène cet écran. Un lien Qobuz collé dans le champ ouvre son album ou la page de son artiste ;
  les autres liens partent dans la file et ne sont pas gardés comme recherches. `users.json` gagne
  un champ facultatif pour les recherches récentes.
- **Page d'un artiste** (`/recherche/artiste/<id>`), ouverte depuis les résultats ou par un lien :
  photo, nom, nombre de sorties avec celles déjà téléchargées ou incomplètes, et toute la
  discographie, les plus récentes en tête, avec « Masquer les téléchargés », le tri, et les
  capsules « Albums » / « EP et singles » quand Qobuz donne un type à chaque sortie. « Télécharger
  les 21 manquantes » met dans la file un élément par album pour chaque sortie ni complète ni déjà
  en file, quels que soient les filtres, et seulement les pistes manquantes d'une sortie
  incomplète. Vérification du streaming active, une sortie non disponible en streaming n'est pas
  comptée, et une ligne le dit. Si les pistes d'une sortie incomplète ne peuvent pas être
  chargées, les autres partent quand même et le message le dit. Le bouton devient ensuite « 21
  sorties dans la file » ou « Tout est téléchargé » ; une discographie déjà en file en un seul
  élément affiche « Discographie dans la file ». Sur téléphone, la discographie s'affiche en
  lignes.

### Changed
- **Paramètres en rubriques** : la page Paramètres devient une liste de rubriques (Compte Qobuz,
  Qualité et dossier, Noms des fichiers, Tags, Pochettes, Options avancées, Mon compte, et
  Utilisateurs pour les administrateurs), chacune à sa propre adresse (`/settings/<rubrique>`) : le
  retour du navigateur, et celui d'Android, ramène à la liste. Au-delà de 1024 px, la liste reste à
  gauche et `/settings` ouvre la première rubrique ; à 1024 px et moins, `/settings` montre la liste
  seule, avec la valeur courante à droite quand elle est utile, et chaque rubrique prend toute la
  largeur, avec un lien retour « Paramètres » ; entre 769 et 1024 px, la barre latérale reste à
  gauche. Tous les réglages restent, avec la même propriété enregistrée et le même enregistrement
  immédiat ; une rubrique inconnue ramène à `/settings`.
  - Sur téléphone, le bloc Session (langue, déconnexion, version) reste sous la liste.
  - **Utilisateurs** devient la dernière rubrique, réservée aux administrateurs, au bureau comme sur
    téléphone (`/settings/utilisateurs`), avec les mêmes formulaires et les mêmes vérifications : le
    droit est contrôlé à l'ouverture et à chaque action, et un compte non administrateur est ramené
    à `/settings` sans rien en voir. Ses champs prennent le style des autres rubriques. Le lien
    « Utilisateurs » quitte la barre latérale, où « Paramètres » reste allumé sur cette rubrique
    aussi ; `/users` reste valide et y mène sans rester dans l'historique. Dans la liste seule, sa
    ligne indique le nombre de comptes ; sur téléphone, elle remplace un onglet : avec un onglet de
    plus, « Téléchargement » serait coupé.
  - Le changement de mot de passe revient sur Mon compte, les alertes d'abonnement mènent à
    Compte Qobuz, et « modifier dans les paramètres » de Téléchargement à Qualité et dossier.
- **Noms des fichiers** : au repos, chaque modèle se lit en étiquettes (Artiste, Album, Année…)
  autour de son texte libre ; un clic ou le focus le rend au champ texte `%…%`. Sous le champ
  viennent les variables courantes pour ce modèle, puis « Toutes les variables » (l'ancienne liste,
  repliée) : toucher une variable l'insère au curseur, là où elle était copiée. Les variantes du
  contrôle parental gardent leur nom technique, et un `%Mot%` inconnu reste du texte simple. Les
  champs portent le nom de ce qu'ils produisent (Dossier de l'artiste, Fichier de piste…).
  - Un exemple en bas de la rubrique suit la frappe, sans enregistrer à chaque touche ; à 1024 px et
    moins, pendant la saisie d'un modèle, il passe juste sous ce champ, au-dessus du clavier d'un
    téléphone ou d'une tablette en portrait. Il prend le dernier album terminé du compte, lu une
    fois à l'ouverture de la rubrique (4 secondes au plus), ou un album inventé, présenté comme tel,
    s'il n'y en a pas ou que Qobuz ne répond pas ; pendant la saisie du modèle des compilations, des
    playlists ou des CD, un cas inventé le montre. L'exemple passe par le même code que le
    téléchargement et n'écrit rien sur le disque.
- **Marques « Déjà téléchargé »** de la Recherche tirées de la bibliothèque, pour que les deux
  pages s'accordent et qu'« Effacer les terminés » ne les efface plus ; un album retiré de la
  bibliothèque perd ses marques. Un album obtenu en partie affiche « 3 sur 12 » (ou « 3 pistes »
  tant que son total est inconnu) au lieu de « Déjà téléchargé ». Les pistes seules terminées
  avant la création de la bibliothèque gardent leur marque, tirée de la file.
- **Avancement réel** : le pourcentage suit la durée des pistes déjà traitées et, pour la piste en
  cours, les octets reçus, sur la durée de tout l'album, de la playlist ou des pistes favorites ; il
  n'atteint 100 % qu'à la fin. Une piste sans durée compte autant que les autres ; quand sa taille
  n'est pas annoncée, elle compte une fois terminée. Dans une discographie, un label ou les albums
  favoris, le pourcentage est celui de l'album en cours.
- **Pistes en échec retenues** avec leur élément de la file, avec une raison dans la langue du
  compte (piste que Qobuz ne propose pas en ce moment, non disponible en streaming, connexion
  interrompue, fichier impossible à enregistrer, aucune piste renvoyée, erreur inattendue) ; le
  détail technique reste au journal. Une connexion coupée ou une requête restée sans réponse compte
  comme une connexion interrompue ; un disque plein ou un dossier sans droit d'écriture, comme un
  fichier impossible à enregistrer. Un album ou une playlist dont des pistes échouent se termine en
  les listant ; sans aucune piste obtenue, il échoue avec cette raison. Une piste de playlist que
  Qobuz ne propose plus, un album non disponible en streaming et une piste seule introuvable
  comptent désormais comme des échecs, là où l'élément se terminait sans fichier. Un album passé
  avant la fin se termine annulé. Un élément incomplet ne reçoit pas la marque « Déjà téléchargé »
  de la Recherche. Le fichier de la file gagne deux champs facultatifs (pistes en échec, nombre de
  pistes de l'album entier) : une version antérieure le relit sans perdre d'élément, et y voit un
  élément terminé.
- **Page Téléchargement** : l'élément en cours devient une carte avec le disque (168 px au bureau,
  118 px sur téléphone, 104 px sous 380 px), son titre, un segment par piste, large selon sa durée,
  celui de la piste en cours se remplissant au fil des octets reçus (une barre unique au-delà de 40
  pistes), et le pourcentage avec « Passer » et la croix d'annulation, au bureau comme sur
  téléphone. Sous les segments, la vitesse à gauche (« 12,4 Mo/s ») et le temps restant estimé à
  droite (« Encore environ 35 s »), d'après le rythme des 30 dernières secondes ; rien ne s'affiche
  tant qu'ils ne peuvent pas être mesurés, la carte garde sa hauteur, et aucune des deux valeurs
  n'est annoncée en continu aux lecteurs d'écran. Une discographie, un label ou les albums favoris
  indiquent « Album 3 sur 24 · Piste 3 sur 5 · titre ». Sous 1280 px, le pourcentage et les actions
  passent sous les segments ; sous 960 px, titre et segments passent sous le disque.
  - La file prend toute la largeur, avec le journal replié dessous, et les filtres Tout, En
    attente, À reprendre et Terminés avec leur nombre ; l'élément en cours reste dans sa carte.
    « Tout reprendre » relance les éléments en échec entiers et les seules pistes manquantes des
    incomplets ; « Effacer les terminés » n'efface que ce que compte Terminés, « Vider la file »
    reste sous En attente, et « Effacer ces éléments » arrive sous À reprendre.
  - Un album ou une playlist dont des pistes ont échoué est « Incomplet » et déplie ses pistes à
    récupérer, chacune avec sa raison et « Réessayer » ; « Réessayer les 2 pistes » ne relance
    qu'elles, et « Voir les 12 pistes » ouvre l'album dans la Bibliothèque quand il y est. Une
    discographie, un label ou des favoris indiquent leur nombre d'échecs, et « Relancer » les
    reprend entiers. « Passer » n'apparaît plus pour une playlist, une piste seule ou les pistes
    favorites, où il était sans effet.
  - Sur téléphone, toucher un élément ouvre un menu en bas de l'écran avec ses seules actions
    valables : passer en premier, monter, descendre, relancer, voir les pistes, retirer.
  - Le champ de lien s'ouvre avec « + Lien Qobuz », « En lot » compris ; sous 385 px (420 px avec
    une taille de texte plus grande), le bouton ne garde que son « + ».
- **Résultats de la Recherche en onglets** : Tout, Albums, Pistes et Artistes, nourris par trois
  requêtes lancées ensemble (50 résultats chacune) ; changer d'onglet ne relance pas la recherche,
  et Entrée garde l'onglet affiché. Une requête en échec le dit dans sa section sans effacer les
  autres ; une réponse arrivée après une nouvelle recherche est ignorée. Tout montre des artistes,
  une rangée d'albums et cinq pistes, chacun avec « Voir les N » ; une section vide n'apparaît pas,
  et une recherche sans résultat le dit.
  - Les cartes d'album indiquent l'année et le nombre de pistes, la qualité (« 24bit/96kHz »)
    suivie de « Hi-Res » (quand la place manque, le badge s'efface, jamais la valeur ; sur une
    carte étroite, l'état passe sous la qualité), puis un seul état : le bouton de
    téléchargement, « Dans la file », « 3 sur 12 » ou « Téléchargé ».
    « Sélectionner » change les boutons en cases, sur tous les onglets et d'une recherche à
    l'autre ; la sélection part dans la file dans l'ordre affiché. L'onglet Albums gagne un filtre
    Hi-Res et, quand chaque album a un type, un filtre par type.
  - Un album s'ouvre dans le panneau de la Bibliothèque, à sa propre adresse
    (`/recherche/album/<id>`, ou sous celle de son artiste), même s'il n'est pas dans la
    bibliothèque : les pistes déjà obtenues sont décochées, et le pied indique « 3 pistes déjà
    téléchargées » à côté de « Télécharger 9 pistes ». Le retour, celui d'Android dans
    l'application compris, ferme le panneau, puis la page de l'artiste ; les résultats reviennent
    avec leur onglet, leur tri et leur position de défilement, et le focus revient à la carte ou à
    l'artiste.
  - La liste « Pistes » dépliée sous une carte d'album et l'artiste déplié en ligne disparaissent.
  - Les messages d'ajout restent 5 secondes et proposent « Voir la file ». Le lien Recherche reste
    allumé sur les nouvelles adresses.

### Fixed
- Dans Firefox, les barres de défilement prennent les couleurs du thème sur toutes les pages et
  dans toutes les zones qui défilent (barre latérale, journal, panneaux, listes, champs de texte
  longs), au lieu de la barre blanche par défaut ; celles qui sont masquées exprès le restent.
  Chrome, Safari et l'application Android ne changent pas.
- Une requête à Qobuz restée sans réponse (délai dépassé) ne termine plus un élément « Annulé » sans
  que personne l'ait annulé : c'est un échec, « Connexion interrompue pendant le téléchargement »,
  après les essais habituels pour une piste.
- « Passer » pendant la dernière piste d'un album d'une discographie, d'un label ou des albums
  favoris ne saute plus aussi l'album suivant.

## [1.11.0] - 2026-12-22

### Added
- **Choix des pistes d'un album depuis la Recherche** : un bouton « Pistes » sur chaque carte
  d'album déplie sa liste de pistes (numéro, disque quand l'album en compte plusieurs, titre, durée,
  qualité quand elle est connue), chargée seulement à l'ouverture. Les pistes pas encore
  téléchargées sont cochées ; « Tout cocher » / « Tout décocher » et « Télécharger la sélection »
  ajoutent l'album à la file avec les seules pistes cochées. Toutes cochées, c'est un album complet
  ordinaire.
  - La sélection garde le comportement d'un album : mêmes dossiers, modèles, pochette, tags et
    bonus (livrets), et chaque fichier garde son vrai numéro de piste (les pistes 3 et 7 donnent 03
    et 07).
  - La file affiche « 3 pistes sur 12 » sous le titre d'un album partiel.
  - Même album déjà dans la file : la nouvelle demande ajoute ses pistes à la sélection, sans
    doublon, et la file affiche la sélection cumulée. En attente, l'album garde sa place et prendra
    aussi les pistes ajoutées ; en cours, la demande est refusée (« Déjà dans la file ») ; terminé
    (ou en échec, ou annulé), il est remis en attente et ne télécharge que les pistes nouvellement
    demandées, dans le même dossier. « Relancer » reprend toute la sélection cumulée.
  - Les pistes déjà téléchargées portent la mention « Déjà téléchargé » sous leur titre et sont
    décochées à l'ouverture ; si toutes le sont, rien n'est coché et « Tout cocher » reste
    disponible. La marque vient de la file du compte, pas du disque : les pistes réellement
    obtenues par un élément album ou piste (fichier écrit, ou déjà présent avec « Ignorer le
    téléchargement » pour les fichiers en double). Elles restent marquées après « Relancer » ou une
    nouvelle demande ; une piste en échec n'est pas marquée. Liste ouverte, la mention suit la file
    à chaque piste terminée, mais les cases ne changent pas.
- **Journal de téléchargement conservé d'un redémarrage à l'autre** : chaque compte retrouve son
  journal après un redémarrage du conteneur ou une mise à jour de l'image, mêmes lignes dans le même
  ordre. Il est enregistré dans `/config/logs/<identifiant du compte>.jsonl`, un fichier par compte,
  nommé d'après l'identifiant interne du compte : un renommage n'y change rien. La limite ne change
  pas : au-delà de 1 200 lignes, les 400 plus anciennes partent, sur le disque comme en mémoire.
  « Effacer le journal » vide aussi le fichier, et la suppression d'un compte le supprime.
- **File d'attente conservée d'un redémarrage à l'autre** : chaque compte retrouve toute sa file
  après un redémarrage du conteneur ou une mise à jour de l'image : éléments en attente, terminés,
  en échec et annulés, dans le même ordre, avec leur état, leur erreur, leurs dates, leur titre,
  leur sous-titre, leur pochette, leur sélection de pistes et les pistes déjà obtenues. La
  progression en direct (pourcentage, vitesse) n'est pas conservée.
  - Un élément en cours à l'arrêt du conteneur repasse en attente et reprend depuis le début. La
    file reprend toute seule au démarrage s'il reste des éléments en attente, sauf si les
    téléchargements sont bloqués faute d'abonnement.
  - Pour cela, la connexion Qobuz enregistrée est rétablie dès le démarrage du serveur, avec la
    vérification du compte (abonnement, offre) qui se faisait jusqu'ici à la première page ouverte.
  - Enregistrée dans `/config/queue/<identifiant du compte>.json`, un fichier par compte, nommé
    comme le journal. Les changements sont écrits par rafales, à quelques secondes d'intervalle et à
    l'arrêt du serveur, dans un fichier temporaire qui remplace ensuite l'ancien. Un fichier absent
    ou illisible donne une file vide ; un compte supprimé entre-temps ne télécharge rien.
  - Aucune limite sur les éléments en attente. Jusqu'à 5 000 éléments terminés, en échec ou
    annulés sont gardés par compte ; au-delà, les plus anciens (par heure de fin) partent.
  - « Vider la file », « Effacer les terminés », le retrait d'un élément et la suppression d'un
    compte s'appliquent aussi au fichier.
- **« Afficher plus » dans la file** : la page Téléchargement affiche tous les éléments en cours et
  en attente, puis les 100 terminés, en échec ou annulés les plus récents ; « Afficher plus » en
  ajoute 100 à chaque clic et indique combien il en reste. Les éléments masqués comptent toujours
  pour les marques « Déjà téléchargé » et le grisage des boutons de la Recherche.

### Changed
- **Pastilles d'état colorées dans la file** : en cours en orange, en attente en bleu clair, terminé
  en vert, échec en rouge, annulé en gris et barré. Les formes ne changent pas (plein, point
  pointillé, verre, contour, barré) : l'état se lit toujours sans les couleurs. Les teintes gardent
  un contraste AA sur le fond de pochettes ; les lignes terminées ou annulées restent estompées,
  mais plus leur pastille.
- **Journal de téléchargement repliable** : sur la page Téléchargement, le journal devient un
  panneau replié par défaut à chaque ouverture de la page. Son en-tête (titre, nombre de lignes,
  flèche) le déplie ou le replie d'un clic ou d'un tap ; « Effacer le journal » reste accessible
  replié. Déplié, il défile jusqu'à la dernière ligne, comme avant. Replié, ses lignes ne sont ni
  affichées ni défilées.

### Fixed
- Interface non rafraîchie après une mise à jour : le navigateur, et le WebView de l'application
  Android, pouvaient garder l'ancienne feuille de style, dont l'adresse ne changeait pas d'une
  version à l'autre, et afficher les nouveaux éléments avec l'apparence par défaut du navigateur
  jusqu'à un rechargement sans cache. L'adresse de la feuille de style porte maintenant une
  empreinte de son contenu (`css/app.css?v=…`) : elle change à chaque mise à jour qui touche le
  fichier. De même pour l'icône, l'icône d'écran d'accueil et le manifeste de l'application web.
- Album reçu sans pistes : Qobuz renvoie parfois un album dont la liste de pistes est vide, puis la
  liste complète quelques minutes plus tard. Le téléchargement créait alors le dossier, enregistrait
  la pochette et finissait « Terminé » sans une ligne au journal. Il s'arrête désormais avant
  d'écrire quoi que ce soit, consigne « Aucune piste reçue pour cet album ; réessayez plus tard. »,
  et l'élément de la file finit en « Échec », prêt à être relancé. Dans une discographie, l'album
  est signalé en échec et les suivants continuent.

## [1.10.2] - 2026-12-15

### Fixed
- Journal de téléchargement : au passage à une qualité inférieure, la ligne de repli déclarait
  « indisponible » la qualité qui allait être essayée, avant même de l'avoir demandée. Elle annonce
  désormais l'essai (« Essai en qualité inférieure : FLAC 24bit/96kHz... ») ; l'issue de la
  qualité précédente reste indiquée sur la ligne d'avant. Le repli lui-même ne change pas.
- Écran de connexion : l'identifiant et le mot de passe remplis automatiquement au chargement de la
  page s'effaçaient souvent, et les textes indicatifs réapparaissaient. Le démarrage de Blazor
  remplaçait les champs déjà remplis par des champs neufs. Sans compte connecté, la page est
  désormais rendue sans Blazor : le déverrouillage et la création du premier compte sont de simples
  formulaires, et leurs champs restent remplis.

## [1.10.1] - 2026-11-28

### Added
- **Retour dans l'application Android après la connexion Qobuz** : une fois le compte connecté sur
  qobuz.com, le navigateur du téléphone rouvre aussitôt l'application, et propose un bouton
  « Revenir à l'application » si cette ouverture automatique est bloquée. Il faut l'application
  1.3.0 ou suivante ; avec une version antérieure, la page invite à revenir dans l'application.

### Fixed
- Connexion Qobuz lancée depuis l'application Android : la page de retour proposait « Ouvrir
  QBDL », qui menait à l'écran de connexion QBDL du navigateur du téléphone au lieu de
  l'application.
- De retour dans l'application Android après la connexion Qobuz, l'écran de connexion ne se
  rechargeait pas, et il fallait toucher le bouton une seconde fois. Il se recharge désormais au
  retour, comme l'écran d'attente des comptes non administrateurs.

## [1.10.0] - 2026-11-24

### Added
- **« Se connecter avec Qobuz »** : l'administrateur se connecte sur la page de Qobuz, comme dans
  le lecteur web, puis revient dans QBDL avec le compte connecté. QBDL ne voit jamais le mot de
  passe. Dans l'application Android, cette page s'ouvre dans le navigateur du téléphone ; la page
  de connexion restée ouverte dans l'application se recharge quand la connexion aboutit. Le retour
  arrive sur une nouvelle adresse, `/auth/qobuz/callback`, valable une seule fois et dix minutes.
  Aucune adresse n'est à configurer : c'est celle par laquelle QBDL est ouvert. Au bureau, on
  revient directement dans l'application, dont la barre latérale nomme le compte ; dans le
  navigateur du téléphone, une page nomme le compte connecté. qobuz.com redonne sans rien demander
  le compte déjà ouvert dans le navigateur : la page de connexion rappelle de s'en déconnecter
  avant de changer de compte. La connexion par jeton reste disponible en secours, dans un second
  cadre : les deux sont côte à côte sur ordinateur, empilés sur mobile.

### Changed
- **Fin de la connexion par e-mail et mot de passe** : Qobuz la refuse aux applications tierces
  depuis avril 2026 environ, même avec des identifiants corrects, et la page affichait
  « Identifiants invalides ». « Se connecter avec Qobuz » la remplace. L'e-mail enregistré par une
  version précédente est effacé à la connexion suivante. Un refus de Qobuz est journalisé avec son
  code et son message, sans jamais le code de retour ni le jeton.

### Fixed
- Textes indicatifs des champs : le champ identifiant de l'écran de connexion à QBDL n'en avait
  pas, ni aucun champ de l'écran de création du premier administrateur (identifiant, mot de passe,
  confirmation).
- Recherche : la flèche des listes de tri ne chevauche plus le texte (« Pertinence » dans l'onglet
  Artistes). Les quatre listes avaient perdu la place réservée à la flèche.

## [1.9.0] - 2026-11-23

### Added
- **PUID et PGID** : l'application peut tourner sous un autre utilisateur que 1000:1000, par
  exemple `PUID=99` et `PGID=100` (nobody:users) sous Unraid. Le démarrage reprend `/config` et le
  dossier `/downloads` pour cet utilisateur, comme il le faisait pour 1000. Sans ces variables,
  rien ne change. Une valeur invalide ou 0 (root) empêche le démarrage, avec un message clair.
  Quand une installation existante change d'utilisateur (de 1000 à 99:100, par exemple), ce que
  l'ancien possédait dans `/downloads` passe au nouveau, une seule fois et sans toucher aux droits,
  pour que les nouveaux albums puissent s'écrire dans les dossiers d'artistes existants.
- **Gabarit Unraid** pour Community Applications : `ca_profile.xml` et `templates/qbdl-web.xml`.

### Changed
- Le compte système de l'image s'appelle désormais `qbdl` (auparavant `qbdlx`), avec le même UID
  et GID 1000. La propriété des fichiers, qui se règle sur l'UID, ne change pas : seul un
  conteneur lancé avec `--user qbdlx` (par le nom) doit passer à `--user qbdl` ou `--user 1000`.

## [1.8.1] - 2026-11-22

### Fixed
- **Mobile** : plus de cadre bleu au tapotement, ni de menu de lien à l'appui long, et
  l'interface n'est plus sélectionnable par erreur ; les champs, le journal et les erreurs le
  restent. Un léger retour en verre marque désormais l'appui sur les boutons, onglets et liens.
- Sur un écran de 380 px de large ou moins, le bouton Télécharger des pistes avait perdu son
  icône.

## [1.8.0] - 2026-11-22

### Added
- **Image de développement `:dev`.** Chaque push sur la branche `dev` construit, teste puis publie
  `thimble9057/qobuzdlx.web:dev` (amd64 et arm64). Elle ne publie jamais `latest` ni de tag de
  version. Une image dev s'annonce `1.8.0-dev+<commit>` dans la barre latérale et dans `/healthz` ;
  une release continue d'afficher la version seule.
- **Barre d'onglets sur mobile** : Recherche, Téléchargement (avec le nombre d'éléments restants),
  Paramètres, et Utilisateurs pour un administrateur. Elle remplace le menu latéral escamotable et
  se retire pendant la saisie au clavier. Langue, déconnexion et version passent en bas des
  Paramètres.
- **Mini-carte « En cours »** dans la barre latérale du bureau : pochette, titre et progression du
  téléchargement en cours.
- **Police Space Grotesk**, seule police de l'interface (titres et texte), auto-hébergée dans
  `wwwroot/fonts` avec sa licence SIL OFL 1.1 : aucune requête vers un service tiers. Échelle
  resserrée : titres de page de 27 à 34 px, texte courant à 14 px, graisses de 400 à 600.
  Chiffres tabulaires pour les valeurs qui changent en direct (pourcentages, compteurs, débit).

### Changed
- **Nouvelle interface, première étape : les fondations.** Fond nuit gravé de sillons de disque,
  verre dépoli, actions en blanc ; le rose-rouge disparaît. Les pages gardent leur disposition en
  attendant leur refonte, page par page.
- **Barre latérale du bureau redessinée** : navigation avec icônes, puis bloc Session en bas
  (compte, compte Qobuz et abonnement, langue, déconnexion, version).
- **Reconnexion discrète** : un bandeau en haut de page remplace l'écran plein. Mêmes messages, et
  le bouton « Recharger » est disponible dès la première tentative.
- **Recherche en grille.** Les albums s'affichent en grandes pochettes (deux colonnes sur
  téléphone), avec sous chacune titre, artiste, date, pistes, format, et une capsule « choisir |
  Télécharger ». « Dans la file » et « Déjà téléchargé » restent visibles. Pistes et artistes en
  listes denses ; un artiste déplié montre sa discographie en grille, avec « Tout télécharger ».
  La barre de sélection ne masque plus la dernière rangée.
- **Téléchargement.** Carte « En cours » avec la pochette et le disque qui en sort (il tourne
  pendant le téléchargement, sauf si l'appareil demande moins d'animations), grand pourcentage et
  un segment par piste pour les albums et playlists. File avec badges d'état et boutons ronds ;
  Annuler et Passer passent dans la carte « En cours ». Journal à côté de la file sur grand écran.
- **Paramètres** en colonnes (trois au bureau), **Utilisateurs** et écrans de **connexion**
  habillés dans le nouveau style ; les formulaires de connexion ne changent pas.
- **Fond animé par les pages** : les pochettes affichées (résultats, file) tapissent le fond, en
  gris et floutées.
- **Nouvelle icône d'application**, aux couleurs de l'interface : une flèche posée sur les
  sillons, pour l'onglet du navigateur comme pour l'écran d'accueil, aux bords arrondis là où le
  système ne découpe pas l'icône.

### Fixed
- **Plantage en boucle au démarrage quand le dossier de configuration n'existait pas sur
  l'hôte.** Docker le créait au nom de root, et l'application, qui tourne en `qbdlx` (UID 1000),
  ne pouvait pas y écrire. L'image démarre désormais en root le temps de reprendre `/config` et le
  seul dossier `/downloads` (jamais son contenu), puis lance l'application en `qbdlx`. Rien ne
  change quand les droits sont déjà bons, ni quand le conteneur est lancé avec `--user`. Si la
  correction est impossible (partage réseau, par exemple), un message indique la commande
  `chown` à lancer sur l'hôte.
- Dans les Paramètres, cliquer sur le libellé d'une case la coche désormais (il n'y était pas
  relié).
- Les variables de modèle (Paramètres → Modèles) se copient aussi au clavier.
- Focus clavier visible sur tous les boutons ; la bascule FR | EN annonce la langue et son état.
- **Image testée avant publication.** Avant de publier, la construction démarre l'image, vérifie
  que `/healthz` annonce `QBDL.Web` avec la version attendue et que la page d'accueil répond. En
  cas d'échec, elle affiche les journaux du conteneur et ne publie rien.

## [1.7.0] - 2026-11-16

### Added
- **Comptes utilisateurs.** L'instance n'a plus un mot de passe unique mais des comptes, gérés par un
  ou plusieurs administrateurs depuis la nouvelle page **Utilisateurs** : création, renommage, rôle,
  réinitialisation du mot de passe, dossier de téléchargement, suppression. Supprimer un compte ne
  supprime aucun fichier.
  - **Un seul compte Qobuz, partagé.** L'administrateur le connecte ; tous les utilisateurs
    téléchargent avec. Tant qu'il n'est pas connecté, les autres voient un message d'attente.
  - **Un dossier par utilisateur**, fixé par l'administrateur (`/downloads/<identifiant>` par défaut)
    et en lecture seule pour l'utilisateur. Le serveur refuse `/` et tout chemin sous `/config` :
    un modèle de nom ne peut pas aller écraser `users.json`.
  - **Des réglages par utilisateur** : qualité, modèles, étiquetage, pochettes, options avancées.
  - **Une langue par utilisateur**, enregistrée sur le compte — journal de téléchargement compris.
    Avant la connexion, la langue suit le choix fait sur l'écran, sinon le navigateur.
  - **Une file par utilisateur**, que lui seul voit et pilote, avec sa progression et son journal.
- **Téléchargements en parallèle.** Chaque utilisateur télécharge en même temps que les autres, sans
  attendre son tour. Au sein d'une même file, les éléments restent traités un par un, dans l'ordre.
- **Changement de son propre mot de passe**, dans Paramètres → *Mon compte*. Les autres appareils de
  ce compte sont déconnectés ; celui qui fait le changement reste connecté.
- **Écran « Créer le compte administrateur »** à la première visite d'une instance sans compte.

### Changed
- **Le projet devient QBDL.Web.** Le nom affiché passe à « QBDL » (titre, logo, écran d'accueil
  du téléphone), le projet et ses espaces de noms à `QBDL.Web`, et `/healthz` répond
  `"app": "QBDL.Web"` — QobuzDL.Remote accepte les deux noms. Rien ne change côté Docker : même
  image, même conteneur, même volume `/config`. Les identifiants persistants restent eux aussi
  inchangés (cookie `qbdlx_access`, `window.qbdlxResume()`, utilisateur `qbdlx`, dossier
  `qbdlx-temp`, fichiers de `/config`). Le nom d'application Data Protection change avec le projet :
  sans effet supplémentaire, la reconnexion par appareil étant déjà imposée par cette version.
- **Échecs de connexion Qobuz explicites.** L'échec de la récupération automatique des
  identifiants d'application n'est plus avalé avant un repli silencieux : il s'affiche, et il est
  journalisé en *warning*, visible dans `docker logs` — sans jeton, secret ni mot de passe. Un jeton
  refusé par Qobuz a son propre message : invalide, expiré ou émis pour une autre application, la
  réponse ne permettant pas de les distinguer, avec les trois façons d'en sortir (e-mail, jeton
  copié depuis play.qobuz.com, identifiants personnalisés correspondants).
- **Migration automatique depuis la 1.6.** Avec un mot de passe d'accès, il devient celui d'un compte
  administrateur nommé **`admin`**, qui reprend les réglages, le dossier et la langue de l'instance.
  Sans mot de passe, ces réglages attendent le premier administrateur créé, qui en hérite. Une copie
  de l'ancienne configuration est conservée : `settings.json.pre-1.7.0.bak`.
- **Une reconnexion par appareil** après la mise à jour : les cookies de la 1.6 ne désignent aucun
  compte et sont refusés.
- **« Déconnexion » déconnecte de l'application, et d'elle seule.** Elle vidait jusqu'ici le compte
  Qobuz — ce qui couperait désormais tout le monde. La déconnexion du compte Qobuz est passée dans
  Paramètres → *Compte Qobuz*, réservée aux administrateurs et confirmée par un second clic.
- **La bascule FR | EN recharge la page.** La langue est fixée à chaque requête ; ce rechargement ne
  redemande pas le mot de passe, la connexion vivant dans un cookie depuis la 1.6.0.
- **La recherche n'est plus partagée** : chacun retrouve la sienne d'une page à l'autre.

### Removed
- La carte **« Mot de passe d'accès »** des Paramètres, et avec elle le mode sans mot de passe :
  l'accès passe toujours par un compte.
- **Les identifiants d'application intégrés au code.** Les couples `app_id` / `app_secret` de repli
  disparaissent : la connexion repose sur la récupération automatique depuis le lecteur web Qobuz,
  ou sur les identifiants personnalisés. Conséquence : un jeton émis pour une application absente
  du lecteur web — le cas du quatrième couple ajouté en 1.5.1 — ne se connecte plus qu'avec les
  identifiants personnalisés de cette application. Une session déjà établie n'est pas touchée :
  elle réutilise les identifiants enregistrés dans `settings.json`, qui pré-remplissent aussi les
  champs personnalisés.
- **La lecture directe du secret dans le lecteur web**, dernier recours adopté sans validation : le
  secret qu'elle renvoyait est refusé par Qobuz, et il figure déjà parmi les candidats testés.

### Fixed
- **Une connexion Qobuz échouée ne laisse plus l'application à moitié connectée.** Un jeton refusé,
  ou un jeton obtenu sans que le secret d'application soit trouvé, restait en mémoire : au
  rechargement suivant, l'application paraissait connectée pour tous les utilisateurs, mais
  recherches et téléchargements échouaient. Après un échec, les derniers identifiants valides
  enregistrés sont rétablis — aucun sur une installation neuve.
- **Un mauvais mot de passe Qobuz ne s'affiche plus comme une panne réseau.** Avec les identifiants
  personnalisés, tout refus HTTP de Qobuz donnait « Impossible de joindre les serveurs Qobuz ».

### Security
- **Champ App Secret masqué** dans les identifiants personnalisés. Il est pré-rempli depuis
  `settings.json` : seul l'affichage est masqué, la valeur reste dans la page de l'administrateur.
- **Les fragments du secret ne sont plus journalisés.** Une trace de débogage écrivait les trois
  morceaux qui, mis bout à bout, redonnent le secret d'application.
- **La langue ne s'écrit plus dans la configuration partagée sans être connecté.** Le sélecteur de
  l'écran de verrouillage modifiait `settings.json` ; il ne pose plus qu'un cookie sur le navigateur
  du visiteur.
- **Un identifiant inexistant répond aussi lentement qu'un mauvais mot de passe** : la durée de la
  réponse ne permet pas de dresser la liste des comptes.
- **`users.json` est écrit de façon atomique**, et un fichier illisible bloque le démarrage plutôt
  que de rouvrir l'écran de création d'administrateur au premier venu.

## [1.6.0] - 2026-10-11

### Added
- **Section « Compte » dans les Paramètres.** L'abonnement Qobuz y est affiché tel que le serveur
  le voit : offre, date d'expiration, droits de streaming (Hi-Res, sans perte, avec perte) et pays
  du compte. L'information est lue à la connexion, y compris **par jeton** — l'appel `user/get`
  répond de la même façon dans les deux cas.
  - Un bouton **« Actualiser »** relit la fiche sans passer par une déconnexion. C'est ce qu'il faut
    cliquer après un renouvellement : il remet aussi la file d'attente en marche.
- **Pastille dans la barre latérale** quand l'abonnement manque (« Sans abonnement ») ou qu'il a
  expiré (« Expiré »). Elle mène d'un clic à la section « Compte ». Jusqu'ici, un compte sans
  abonnement n'affichait *rien* à cet endroit : le libellé d'offre étant vide, la barre latérale
  paraissait normale.
- **Relecture de l'état du compte au démarrage.** Le jeton enregistré était réutilisé sans aucune
  vérification : un abonnement arrivé à échéance restait invisible jusqu'au premier téléchargement.
  L'appel est borné à 10 secondes et **ne conditionne pas l'accès** — si Qobuz est injoignable,
  l'application démarre avec le dernier état connu.

### Fixed
- **Un compte sans abonnement remplissait le journal de `FLAC stream not found at starting
  position`**, une ligne par piste, sans jamais nommer la cause. Qobuz ne renvoie pas d'erreur dans
  ce cas : l'appel aboutit avec un **extrait de 30 secondes en MP3**, que l'application téléchargeait
  dans un fichier `.flac` avant de le confier à l'étiqueteur, qui n'y trouvait évidemment aucun flux
  FLAC. L'extrait est désormais reconnu — explicitement (`sample`) ou par un type MIME qui ne
  correspond pas à la qualité demandée — et l'élément échoue sur **« Abonnement requis ou expiré »**.
  - La **file se bloque alors au premier élément** au lieu de dérouler toute la liste pour le même
    résultat. Les éléments suivants restent *en attente*, prêts à repartir : il suffit d'actualiser
    le compte depuis les Paramètres, ou de cliquer « relancer », pour que le traitement reprenne.
  - Un extrait n'est plus réessayé : les deux tentatives suivantes renverraient le même extrait.
    Une piste coûtait jusqu'à **douze appels** à l'API pour rien, elle en coûte au plus quatre.
  - Un extrait sur une seule qualité ne bloque rien. Un compte sans Hi-Res en reçoit un pour le
    24 bits puis est servi en FLAC 16 bits sans broncher : seul un extrait sur **toute** la chaîne,
    MP3 320 compris, signe une absence de droits.
- **Un MP3 pouvait être écrit dans un fichier `.flac`.** Lorsque toutes les qualités FLAC échouent
  pour une piste, le téléchargement se replie sur le MP3 320 — mais l'extension était choisie avant
  la première tentative, d'après la qualité demandée. Le fichier produit était donc mal nommé, et
  l'étiqueteur, qui choisit son analyseur sur l'extension, y écrivait des commentaires Vorbis au
  lieu de balises ID3. La réparation des sommes MD5, elle, lançait `flac` sur un MP3. L'extension
  suit désormais la qualité réellement servie. Cas rare — il faut que les trois paliers FLAC
  échouent — mais le fichier restait silencieusement inexploitable.

### Security

- **Redirection ouverte depuis l'écran de verrouillage.** Le champ caché qui mémorise la page
  d'origine n'acceptait qu'un chemin local, mais le test laissait passer `/\exemple.com` : les
  navigateurs normalisent l'antislash en barre oblique, et la redirection partait hors du site.
  Un mot de passe valide n'était même pas nécessaire — un échec redirige aussi. Le chemin est
  désormais filtré comme le fait `Url.IsLocalUrl`.
- **Le mot de passe d'accès hérité est enfin remigré.** Les installations antérieures stockaient
  une empreinte SHA256 sans sel et sur un seul tour, à la portée d'une table précalculée si
  `settings.json` venait à fuir. Elle est maintenant remplacée par du PBKDF2 au premier
  déverrouillage réussi, le seul instant où l'application détient le mot de passe en clair. La
  comparaison héritée se fait de surcroît en temps constant. Les autres appareils déjà
  déverrouillés redemandent le mot de passe une fois après cette migration.

## [1.5.1] - 2026-09-28

### Changed
- **L'application Android quitte ce dépôt.** Le dossier `android/` devient le projet autonome
  `QobuzDL.Remote`, à côté de celui-ci, et son identifiant d'application passe de
  `com.qobuzdlx.app` à `com.qobuzdl.remote`. Rien ne change côté serveur : la coquille WebView
  n'affiche que l'interface web et n'a jamais rien partagé avec le projet .NET. Les liens
  `android/…` des entrées antérieures de ce fichier ne sont donc plus valides — ils sont conservés
  tels quels, l'historique décrivant l'arborescence de l'époque.
  - Conséquence côté téléphone : l'identifiant ayant changé, Android y voit une nouvelle
    application. Elle s'installe à côté de l'ancienne, l'adresse du serveur est à ressaisir, et
    l'ancienne APK reste à désinstaller à la main.

### Fixed
- **Un quatrième couple `app_id` / `app_secret` de repli** à l'essai automatique lors de la
  connexion par jeton, pour les comptes que les trois précédents n'authentifient pas. Toujours
  aucune saisie demandée à l'utilisateur.
- **Séparateur décimal dans les noms de fichiers.** Depuis la 1.3.0, la culture du processus suit
  la langue de l'interface : en français, `%SampleRate%` et `%FormatWithQuality%` écrivaient
  `44,1kHz` au lieu de `44.1kHz`. Les gabarits sont désormais formatés en culture invariante,
  indépendamment de la langue choisie.

## [1.5.0] - 2026-09-07

### Added
- **Application Android** (`android/`). Une coquille WebView qui affiche l'interface web de votre
  instance : aucune interface n'est dupliquée, l'application suit donc chaque évolution du site.
  - **Écran de configuration** : saisir `192.168.1.42`, `qobuz.mondomaine.fr` ou une URL complète.
    L'adresse est essayée en HTTPS et en HTTP, avec et sans le port 8080 — les quatre en
    parallèle — et n'est enregistrée qu'une fois `/healthz` confirmé. En cas d'échec, le message
    liste les adresses tentées : un port publié autre que 8080 ne peut pas être deviné et doit
    être saisi.
  - **Changer de serveur** par appui long sur l'icône du lanceur, sans avoir à effacer les
    données de l'application.
  - **Avertissement en clair** : une adresse `http://` vers un hôte qui n'est ni sur un réseau
    privé ni dans un tunnel (Tailscale, WireGuard) déclenche une confirmation explicite, le mot
    de passe d'accès circulant alors en clair.
  - Rotation et bascule clair/sombre **ne rechargent plus la page** ; retour arrière, insets et
    clavier gérés nativement ; écran d'erreur avec « Réessayer » et « Changer de serveur ».
  - Compilation depuis Android Studio, voir [android/README.md](android/README.md).
- **Déverrouillage persistant.** Le mot de passe d'accès n'est plus redemandé à chaque
  rechargement : il est échangé contre un cookie de 30 jours à expiration glissante, qui survit à
  la fermeture du navigateur **et au redémarrage du conteneur**.
  - Changer ou retirer le mot de passe dans les Paramètres **déverrouille tous les appareils**.
- **Reconnexion automatique.** Quand le circuit tombe (mise en veille, coupure Wi-Fi, redémarrage
  du serveur), un bandeau aux couleurs de l'application remplace l'overlay gris illisible de
  Blazor, et la page se recharge d'elle-même si les tentatives échouent. Aucun état n'est perdu :
  recherche, tris et file de téléchargement sont restitués tels quels.
- **Icône et manifeste web** : l'application peut être ajoutée à l'écran d'accueil et s'ouvre
  alors sans barre d'adresse.
- Sonde **`/healthz`** exposant le nom et la version de l'application.

### Fixed
- L'écran de verrouillage **répond immédiatement**. Le formulaire attendait l'établissement du
  circuit SignalR : sur un réseau lent, le bouton restait inerte plusieurs secondes alors que la
  page était visible. C'est désormais un formulaire HTML classique, qui fonctionne dès le
  prérendu — et que le gestionnaire de mots de passe du téléphone sait remplir.
- La **limite de tentatives** de déverrouillage était décorative : son compteur vivait dans le
  circuit, donc ouvrir un nouvel onglet le remettait à zéro. Il est maintenant global à
  l'application, avec un délai qui double à chaque série d'échecs (30 s, 1 min, 5 min, 15 min).
- Un changement de langue n'est plus interrompu à mi-chemin lorsqu'un onglet fermé se trouve
  parmi les abonnés.

## [1.4.0] - 2026-08-25

### Added
- **File d'attente de téléchargement.** Cliquer sur « Télécharger » n'attend plus la fin du
  téléchargement en cours : la demande est **empilée** et traitée dès que possible. On peut donc
  lancer l'intégrale d'un artiste, continuer à chercher, et ajouter trois albums au passage sans
  jamais bloquer l'interface.
  - La page **Téléchargement** affiche la file : vignette, titre, artiste, état
    (*En attente*, *En cours*, *Terminé*, *Échec*, *Annulé*) et actions.
  - Actions sur les éléments **en attente** : monter, descendre, retirer.
  - Actions sur les éléments **terminés** : relancer, retirer. Ils restent visibles jusqu'à
    « Effacer les terminés ».
  - **Pastille** sur « Téléchargement » dans le menu : nombre d'éléments restants.
  - Côté **Recherche**, un **toast** confirme l'ajout, le bouton d'un élément déjà en file est
    **grisé**, et un **✓** discret marque ce qui a déjà été téléchargé. Le bouton reste cliquable
    une fois l'élément terminé, pour retélécharger si besoin.
  - La file vit **en mémoire** : elle est perdue au redémarrage du conteneur, comme les résultats
    de recherche.
- **Trois gestes d'interruption distincts**, là où il n'y avait qu'un bouton « ANNULER » :
  - **PASSER** saute l'album en cours et poursuit le même élément (utile sur un artiste de vingt
    albums) ;
  - **ANNULER** abandonne l'élément entier et enchaîne sur le suivant ;
  - **VIDER LA FILE** retire les éléments en attente, sans toucher à celui qui tourne.
- Bouton **« Effacer le journal »**.
- **Adaptation mobile.** L'interface est utilisable sur téléphone : barre supérieure avec menu
  tiroir sous 768 px, listes de résultats densifiées, boutons tactiles élargis, prise en compte
  des encoches et barres système (`safe-area`), et plus de zoom intempestif au focus sur iOS.

### Changed
- Le **journal ne s'efface plus automatiquement** au début d'un téléchargement : avec une file
  qui enchaîne, tout effacement automatique serait arbitraire. Il est borné à 1200 lignes, séparé
  par un en-tête à chaque élément, et effaçable à la demande.
- Le journal **défile automatiquement** vers les nouvelles lignes (il ne défilait pas du tout).
- La carte album et la vitesse sont **remises à zéro** en fin de file, au lieu de rester
  affichées indéfiniment.
- Les boutons **ANNULER** et **PASSER** quittent la barre d'URL pour la ligne de l'élément en
  cours, où ils désignent sans ambiguïté ce sur quoi ils agissent.
- Le **téléchargement en lot** depuis la Recherche et la zone multi-URL alimentent la file au
  lieu de bloquer l'interface jusqu'au dernier élément.

### Fixed
- Les URL portant une **chaîne de requête** (`.../album/abc?utm_source=share`) échouaient : le
  `?utm_source=share` finissait dans l'identifiant envoyé à l'API. Elles sont désormais
  normalisées à l'ajout, ce qui les rend aussi reconnaissables comme doublons.
- **Tempête d'événements** pendant les téléchargements : la progression était signalée à chaque
  bloc de 80 Ko reçu — des dizaines de fois par seconde, sur tous les onglets ouverts. Elle est
  maintenant cadencée à 200 ms. Le calcul de vitesse, lui, reste une moyenne depuis le début du
  fichier.
- L'arrêt du conteneur (`docker stop`) interrompt immédiatement le téléchargement en cours au
  lieu d'attendre l'expiration du délai de grâce.
- Un échec sur un élément n'interrompt plus la suite : le traitement se poursuit avec l'élément
  suivant, l'élément fautif étant marqué *Échec* avec son message d'erreur.

## [1.3.0] - 2026-08-23

### Added
- **Interface multilingue français / anglais.** Une bascule `FR | EN` est disponible dans la
  barre latérale, sur l'écran de connexion et sur l'écran de mot de passe. Le changement est
  immédiat, sans rechargement de page : les résultats de recherche, un téléchargement en cours
  et le déverrouillage par mot de passe sont conservés.
  - La langue est un réglage **global**, enregistré dans `settings.json` comme le reste.
  - Au tout premier lancement, la langue du navigateur est détectée via l'en-tête
    `Accept-Language` : anglais si le navigateur est anglophone, **français dans tous les
    autres cas**. Le choix explicite de l'utilisateur prime ensuite.
  - Les installations existantes démarrent en français.
- **Tri des résultats de recherche** : pertinence, titre, artiste, date de sortie, qualité,
  nombre de pistes (albums) ou d'albums (artistes), en ordre croissant ou décroissant.

### Changed
- La page d'accueil (`/`) ouvre désormais sur la **Recherche** plutôt que sur le téléchargeur.
- « Téléchargeur » est renommé **« Téléchargement »** et accessible sur `/telechargement` ;
  l'ancienne adresse `/downloader` reste valide.
- Le **sélecteur de qualité** quitte la page Téléchargement pour rejoindre les **Paramètres**,
  aux côtés des autres réglages. La page Téléchargement n'en affiche plus qu'un rappel, avec un
  lien direct vers les paramètres.
- Le **journal de téléchargement**, jusqu'ici toujours en anglais alors que l'interface était en
  français, suit maintenant la langue choisie. Les lignes déjà affichées conservent leur langue
  d'origine après une bascule ; le journal n'est pas réécrit rétroactivement.
- **Image Docker** : ICU est installé (`icu-libs`, `icu-data-full`) et le
  *globalization-invariant mode* désactivé. Les nombres sont formatés selon la langue
  (`1,23 Mo/s` en français) et le tri alphabétique tient compte des accents. L'image gagne
  environ 30 Mo.

### Removed
- Le réglage `Language`, vestige inutilisé du portage depuis l'application desktop, remplacé par
  `UiLanguage`. L'ancienne clé est ignorée au chargement et disparaît à la première sauvegarde.

## [1.2.52] - 2026-07-17

### Fixed
- **Nettoyage des caractères interdits dans les noms de fichiers/dossiers.**
  Les caractères non autorisés sous Windows/NAS (`* : ? | " < > \ /`) présents dans les
  titres d'albums ou de pistes étaient auparavant remplacés par des homoglyphes Unicode
  obscurs (`:` → `∶`, `?` → `ʔ`, `|` → `ǀ`, `"` → `″`, `<`/`>` → `˂`/`˃`, `\` → `⧹`,
  `*` → `∗`), produisant des noms illisibles. Ils sont désormais remplacés par des
  substituts ASCII lisibles :
  - `:` → ` -` (ex. `Song: Intro` → `Song - Intro`)
  - `/` et `\` → `-` (ex. `AC/DC` → `AC-DC`)
  - `* ? | " < >` → supprimés (ex. `Who? What!` → `Who What!`)
- Un `/` provenant d'un **titre** (ex. `AC/DC`, `24/7`) créait un sous-dossier
  involontaire. Il est maintenant converti en `-`. Le `/` saisi dans les **modèles**
  de nommage reste bien un séparateur de dossier.
- Normalisation des espaces multiples et suppression des séparateurs superflus en début/fin
  de nom, y compris pour les fichiers bonus (goodies).

### Changed
- La version de l'application est désormais affichée dans la barre latérale.
