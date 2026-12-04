# A Gnome Story — Notes techniques

[Retour à la présentation du projet](../README.md)

## Partie procédurale

Le menu lance `ProceduralJourney` avec huit joueurs. L’hôte choisit une seed
entière ou laisse le jeu en tirer une. La seed voyage avec les informations
de connexion EOS. Tous les clients génèrent le même terrain et les mêmes
décors avant de se connecter. Le serveur gère les moutons, la physique des
voitures et la progression des équipages.

Les places sont regroupées par deux à partir de la liste des membres du lobby.
Chaque équipe a sa voiture, ses feux de camp et sa cinématique de fin.
La réapparition et la reconnexion reprennent le dernier checkpoint de l’équipe.
Ouvrir `ProceduralJourney` directement dans Unity lance un aperçu local avec
la valeur `Preview Seed` du composant de génération.

Chaque seed compose 10 à 12 étapes à partir de neuf épreuves : chaque épreuve
apparaît au moins une fois, jamais deux fois de suite, et le barrage clôt la côte.
La route suit une grande courbe côtière, avec des lacets et des changements
d'altitude entre les sites. La couleur et le relief se mélangent aux transitions.
Les relais temporisés, les treuils, les chaînes, les lanternes et les passages de
véhicules sont validés par le serveur. Le serveur mémorise les épreuves réussies par équipe et exige leur
réussite pour l'arrivée. Les sauts disposent d'un feu de camp en amont.

Les épreuves ajoutées :

- **Pont-levis** : une douve coupe la route. Un gnome traverse à pied sur des
  pierres de gué espacées d'un petit saut et tire le levier sur l'autre rive ;
  le pont s'abaisse pour son équipage uniquement. Le conducteur traverse et
  récupère le sauteur. Une chute dans la douve le fait réapparaître près de la
  voiture.

- **Pont de corde** : un long pont suspendu au-dessus d'une gorge. Chaque planche
  craque puis tombe peu après le passage d'une voiture ou d'un gnome, et revient
  au bout de 8 à 11 s. Rouler vite suffit ; s'arrêter, non. Le pont de la première
  équipe est donc troué pour les suivantes.
- **Chasse aux lanternes** : trois lanternes cachées dans la forêt dense, reliées
  à la route par des champignons lumineux. Les trois doivent brûler dans une
  fenêtre de 75 s pour ouvrir la porte de racines ; l'équipage doit se séparer.
- **Rebond champignon** : un chapeau géant projette la voiture par-dessus un
  arbre couché. Il faut au moins 5 m/s au décollage et atterrir dans la zone.

Entre les épreuves, le planificateur de `JourneyRoute` réserve des tronçons pour :

- **Les fourches** : la route sûre fait un grand détour pendant qu'un raccourci
  file tout droit. Il peut s'agir d'un pont de corde fragile au-dessus d'un gouffre,
  d'un sentier de rondins boueux en forêt ou d'une corniche sans rambarde. Un
  panneau annonce les deux choix.
- **Les sentiers sans issue** : un trésor (avec amélioration), un belvédère, un
  pont effondré, une île flottante reliée par une passerelle, un cimetière de
  gnomes trop pressés, ou rien du tout. Les panneaux mentent parfois.
- **Les lacs** : roseaux, nénuphars, ponton, barque. L'eau profonde est mortelle
  pour les gnomes ; les berges restent sûres.

Tout est dérivé de la seed. Une même seed redonne exactement le même monde.

Couper à travers champs ne permet pas d'éviter une épreuve : un feu de camp ne
s'allume pas tant que les épreuves précédentes de l'équipe ne sont pas validées
(message « Clear stage N »), et l'arrivée exige toutes les épreuves. Hors de la
route, des sentiers et des camps, le terrain est une surface `Rough` : adhérence
réduite et freinage continu (moins marqué avec des pneus tout-terrain). Les
arbres ont un tronc solide jusqu'à 130 m de la route.

Le terrain utilise des colonnes espacées de 2,5 m jusqu'à 112 m de la route, puis
de plus en plus larges. Un plancher doux empêche les creux intérieurs de passer
sous la mer. Les gouffres et les lacs sont creusés volontairement. La route
porte des ondulations, deux ornières et quelques bosses qui font décoller les
voitures rapides ; les sites d'épreuve et les jonctions restent plats.
Le terrain est rendu en facettes (shader `JourneyTerrain`, normales calculées
par pixel) ; sa collision ne couvre que ±175 m autour de la route. Les berges
plongent franchement sous l'eau pour éviter le scintillement. Il n'y a plus de
plan de mer global : la mer est une bande maillée au-delà du rivage, les lacs et
les rivières des gorges ont leur propre maillage (`JourneyWater`, écume selon la
profondeur), et un unique volume `Fall catcher` sous le monde récupère les chutes.

La ville de départ : une place pavée avec fontaine, marché et café, un parking
où chaque équipe a sa place colorée (voitures garées autour), puis une rue
commerçante bordée de boutiques surmontées d'appartements avant la sortie de
ville. Les bâtiments sont alignés par leurs bounds réels, façade côté rue.
Les accessoires sont posés au sol en fonction de la pente (`Settle`, `SlopeDrop`) ;
les arbres n'ont plus qu'une capsule de tronc, solide seulement près de la route.

Les camps sont des clairières aplanies : quatre places de parking numérotées le
long de la route, le feu, les tentes et les caches d'amélioration derrière les
places, sans chevauchement avec le décor.

`JourneyCulling` masque les rendus éloignés par cellules de 64 m sans désactiver
les collisions, pour que le serveur simule toujours tous les équipages. La
distance dépend du réglage **Distance d'affichage** (240 à 720 m) ; le brouillard
et le plan de coupe des caméras Cinemachine la suivent. **Végétation** réduit la
portée et la densité des petits détails. **Ombres**, **Résolution de rendu**
(FSR en dessous de 100 %) et **Occlusion ambiante** modifient une copie runtime
de l'asset URP, jamais l'asset du projet. Les petites configurations démarrent
un cran plus bas.

## Chat vocal

Le mode initial est la détection de voix. Un choix de transmission déjà
enregistré est conservé ; le push-to-talk reste disponible dans Settings > Audio.

Le traitement de la voix est activé par défaut. RNNoise réduit le bruit ambiant
et estime la probabilité de parole sur des trames de 10 ms. Seules les trames
identifiées comme de la parole recalibrent le gain du micro (jusqu'à +30 dB).
Le gain reste figé pendant les bruits et pauses, puis la transmission se ferme
progressivement ; les fins de mots bénéficient d'une courte temporisation.
Un limiteur protège les crêtes. Le traitement précède l'encodage réseau et le
seuil de détection, dans le lobby comme en partie. Le volume d'écoute de chaque
joueur reste indépendant.

Dans Settings > Audio, « Voice enhancement » permet de désactiver ce traitement
et affiche le gain en cours. La jauge utilise la même chaîne que la capture
envoyée. Si RNNoise est indisponible sur la plateforme, le micro passe sans
amplification automatique et les paramètres le signalent. Les plugins natifs
fournis couvrent les éditeurs et builds Windows 64 bits, Linux 64 bits et macOS.

## Audio

La musique de `Assets/Audio/Music` accompagne le menu et le lobby, avec un fondu
vers l'ambiance du monde en entrant en partie. Les volumes musique, effets,
ambiance et voix sont disponibles dans Settings > Audio ; le volume principal
agit sur l'ensemble. Les clics de l'interface suivent le volume des effets.

Les pas, sauts, réceptions, chocs, ramassages, lâchers, montées/descentes de
voiture et manipulations d'améliorations sont des sons 3D. Le propriétaire prédit
ses sons de déplacement puis le serveur les relaie aux autres observateurs ;
les interactions avec le butin et la voiture émettent uniquement après validation
du serveur. Chaque événement transporte la même variante et la même hauteur
de lecture pour tous, sans rejouer les événements anciens à la connexion. Le
volume dépend ensuite de la distance de chaque auditeur et des obstacles.
Les boucles moteur, roulement et dérapage suivent un état compact de la voiture
publié par le serveur dix fois par seconde, avec des transitions lissées.

Le catalogue [GameAudioLibrary](../Assets/Resources/Audio/GameAudioLibrary.asset)
utilise les enregistrements fournis dans `Assets/Audio`. Les MP3 originaux sont
conservés ; les extraits prêts pour le jeu sont dans `Assets/Audio/SFX/Prepared`.
Les pistes contenant plusieurs événements sont découpées : chaque pas,
réception ou geste de cliquet possède son propre clip, choisi par la variante
déjà synchronisée sur le réseau. Les boucles utilisent des fondus aux raccords.

| Usage | Enregistrement et préparation |
| --- | --- |
| Pas | 12 impacts individuels de la piste woodland/run/steps/skip/jump |
| Saut et réception | Décollage woodland et 5 réceptions isolées de jump-landing |
| Eau | Attaque du splash, raccourcie pour un pas sans longue traîne |
| Chocs, lâcher de butin, sièges | Body-fall, avec des volumes adaptés à chaque usage |
| Installer/démonter | 3 gestes séparés de ratchet/socket-wrench |
| Collision de voiture | Car-crash, silence et traîne superflue retirés |
| Moteur | Attaque car-engine, puis boucle stable de engine-47745 |
| Ambiance | Les deux prises forêt/vent/oiseaux assemblées avec des fondus |
| Ramassage et musique | Les fichiers d'origine déjà intégrés |

Les surfaces terre, pierre, bois et métal partagent pour l'instant les pas
woodland, faute de prises dédiées. L'eau dispose de son splash. `SurfaceAudio`
sur un sol ou son parent permet toujours de choisir le profil. Les deux boucles
de pneus et de dérapage dans `Assets/Audio/SFX/Generated` sont provisoirement
synthétiques, en attendant des enregistrements adaptés. Tous les autres effets
utilisent les prises fournies.

Les identifiants de sons transitent comme des octets dans les RPC : le catalogue
audio reste indépendant de PurrNet et ne nécessite pas de sérialiseur réseau
pour son enum. Les boucles de voiture continuent à être mises à jour avant
l'émission des effets ponctuels.

Les sources, les intervalles exacts et les affectations sont documentés dans
`Tools/Audio/recordings.json`. Pour reconstruire les extraits :
`python3 Tools/Audio/prepare_recordings.py` (libsndfile et libsamplerate requis,
sans paquet Python). Pour contrôler les empreintes des sources, les clips et
les références du catalogue : `python3 Tools/Audio/prepare_recordings.py --check`.

Pour vérifier en multijoueur : avec un hôte et un client, marcher, courir,
sauter, ramasser et lâcher un objet, installer une amélioration, entrer dans
la voiture puis rouler/freiner. Les deux joueurs doivent entendre une seule
occurrence par événement, avec l'atténuation et la direction correspondant
à leur position. Vérifier aussi un client arrivant en cours de partie et les
allers-retours menu/partie pour la musique et l'arrêt des boucles.

## Interactions et HUD

Les textes en jeu sont en anglais. Le HUD affiche des touches visuelles selon
le périphérique actif et les raccourcis configurés. Un appui court sur Interact
exécute l'action proposée ; maintenir ouvre la roue, relâcher confirme.
La souris ou le stick droit choisissent un secteur de la roue. Places et
améliorations sont affichées ensemble dans le même anneau. La molette ou
Previous/Next parcourent aussi les actions, sans changer de catégorie.
Clic droit ou le bouton Est de la manette annulent la roue.
Les choix indisponibles restent lisibles avec leur raison, et sont vérifiés de
nouveau au moment de confirmer.

Seats propose Steering, Pedals, Passenger et, une fois assis, Exit vehicle.
Jump permet aussi de descendre directement. Une place de contrôle occupée
nécessite l'accord de l'autre joueur : sa roue affiche Accept swap. Le serveur
arbitre les demandes. La jauge de vision du conducteur est partagée avec son
partenaire ; le HUD alerte quand il est temps d'échanger. Upgrades montre les
pièces disponibles, leurs effets et ce qui sera remplacé ou rendu en main.

## Feux de camp et réapparition

Le prefab `Assets/Resources/prefabs/fire.prefab` porte `CampfireCheckpoint`.
Dans MenuScene il reste allumé. Dans le monde il est éteint jusqu'à ce qu'un
joueur arrive dans son rayon (6 m par défaut). Le serveur valide la proximité,
active le feu et enregistre le point de retour pour tout l'équipage. L'historique
des feux est transmis aux joueurs qui rejoignent en cours de partie.
La progression dure le temps de la partie, sans sauvegarde entre deux sessions.

Les champs `Respawn Points` et `Vehicle Respawn Point` permettent de placer des
points précis sur un terrain dégagé. Sans point explicite, le système cherche
un sol praticable autour du feu, en évitant les volumes dangereux et obstacles.
Les clés des feux dépendent de leur scène et position. Éviter de déplacer un feu
pendant une partie réseau. Le checkpoint d’arrivée sur la plage déclenche la
cinématique de fin pour l’équipage. Le serveur note aussi l’ordre d’arrivée des
équipes (`Player.JourneyFinished` → `JourneyChallengeBoard`, liste synchronisée),
et le podium de la plage (`JourneyPodium`) affiche le drapeau et le nom des trois
premières équipes.

Les surfaces d’eau de la scène portent `JourneyHazard`, qui crée un volume
sous leur surface. Pour une autre étendue d'eau, ajouter ce
composant ; pour un piège, désactiver Water Surface et fournir un Collider
Trigger. `Player.Kill()` est le point d'entrée d'un futur système de santé.
Une chute sous -30 m déclenche aussi un retour de secours ; le seuil à pied
est configurable sur `JourneyPlayer` dans le prefab du joueur.

La mort à pied ramène d'abord le joueur auprès de son coéquipier vivant : s'il
conduit, le joueur est replacé directement à la place libre de la voiture ; s'il
est à pied, à côté de lui sur un sol sûr. Sinon, retour au dernier feu partagé,
ou au point de départ si aucun feu n’est activé. Une récupération de voiture ne
concerne que la voiture de l'équipe (`CanRecoverFor`) : celle d'une équipe
adverse n'est jamais téléportée. Au feu, chaque voiture revient sur la place
de son équipe, ou la première place libre. Une voiture libre est ramenée au checkpoint, avec
priorité à la dernière voiture utilisée. Si elle est encore occupée, le jeu
cherche un véhicule de réserve. Si la voiture tombe dans l’eau, elle revient
avec ses occupants. L'écran existant avec le nain animé couvre la transition, puis le
serveur valide la téléportation et remet les vitesses à zéro. Un délai de secours
évite qu'un client déconnecté bloque le retour de la voiture.

Vérification en hôte + client : activer un feu avec un seul joueur, vérifier les
deux flammes et le HUD, rejoindre ensuite avec un client tardif, tester la mort
à pied et la chute de la voiture dans l'eau. Vérifier également l'échange de
places accepté/refusé et le remplacement d'une amélioration avec les mains
pleines. Les tests EditMode `JourneyHudTests` couvrent les directions de la roue,
les références de prefabs et les volumes de retour.

## EOS dans l'éditeur Linux

La connexion réutilise les identifiants Device ID déjà présents ; elle ne les
crée que lorsque Login renvoie NotFound. Les demandes de connexion concurrentes
partagent la même opération et le statut natif est vérifié avant de réutiliser
une session.

`Assets/EOSFixes/EOS.Core.asmref` compile l'extension de cycle de vie dans
l'assembly EOS Core, sans modifier PackageCache. Sous Linux, l'extension libère
la plateforme native et ses notifications à l'arrêt du Play Mode ou avant un
rechargement de scripts. Le SDK reste chargé, conformément à sa contrainte de
réinitialisation. Cela évite de conserver les anciennes connexions de messagerie
avec leurs jetons expirés. Après installation de cette correction, redémarrer
Unity une fois pour éliminer les anciennes plateformes déjà abandonnées.
Si un refus STOMP 401 persiste dans une nouvelle session propre, vérifier la
configuration/politique du client EOS et l'utilisation simultanée du même Device
ID ; la correction locale ne modifie pas les droits dans le portail Epic.

## Dégâts, éjection et dangers

La voiture a une santé synchronisée (`CarPlace.Health`, de 0 à 1). Un choc dont
la vitesse perpendiculaire dépasse 4 m/s l'endommage (`CarDamage.FromImpact`),
sauf contre un joueur ou un objet léger (masse sous `damageIgnoredMass`).
Plus la santé baisse, plus le couple (jusqu'à -85 %) et la vitesse max
(jusqu'à -60 %) diminuent, en s'ajoutant aux bonus des améliorations. Une fumée
apparaît sous 70 % de santé et s'épaissit, et un message prévient les occupants
et les joueurs proches aux seuils 60 %, 30 % et 0 %.

Pour réparer, un joueur à pied s'approche de la voiture, maintient Interagir et
choisit « Reparer la voiture » : +15 % par action, avec un court délai. Il faut
donc que quelqu'un descende pendant que les autres attendent.

Un choc à plus de 11 m/s éjecte les passagers, un choc à plus de 16 m/s éjecte
aussi le conducteur et le pédalier. Les gnomes éjectés quittent leur siège avec
la vitesse de la voiture et passent en ragdoll (`Player.Eject`), puis se
relèvent seuls. Le serveur arbitre le choc, chaque client applique l'éjection.

Tous les seuils sont dans `CarDamage` ; les réglages d'inspecteur de `CarPlace`
sont `damageIgnoredMass`, `damageCooldown`, `repairAmount` et `repairCooldown`.

### Klaxon et phares

Assis dans la voiture (n'importe quelle place), maintenez **H** (épaule droite
à la manette) pour klaxonner et appuyez sur **L** (croix haut) pour allumer ou
éteindre les phares. Elles sont rappelées dans l'aide à l'écran quand on est assis. Ces touches sont rebindables dans Settings > Controls >
Vehicle. Le klaxon est un son 3D synthétisé en code, entendu avec la distance ;
il s'arrête si le joueur se lève ou après 8 secondes. Les phares sont deux
projecteurs créés au-dessus des roues avant.

### Obstacles et dangers

Les composants de `Assets/Scripts/Car/Hazards` sont à poser dans la scène :

- `CarHazardZone` : ajoutez-le à un objet avec un collider (il passe en trigger).
  Il freine la voiture (`dragPerSecond`), peut limiter sa vitesse (`maxSpeed`) et
  l'abîme (`damagePerSecond`). Pour une rivière, de la boue ou du sable.
- `CarLaunchPad` : trigger qui ajoute `launchVelocity` (repère local) à la
  voiture, avec un délai par voiture. À placer en haut d'une rampe.
- `Sheep` : mouton géré par le serveur (il ajoute `NetworkTransform` et
  `Rigidbody`). Il broute, se promène autour de son point de départ, fuit les
  voitures en mouvement, le klaxon et les joueurs à pied, et il est projeté en
  ragdoll quand une voiture le percute. Créez un prefab avec le modèle du pack
  Goat/Sheep, ajoutez `Sheep` et un collider, déclarez-le dans
  `NetworkPrefabs.asset` puis placez-en plusieurs pour former un troupeau.

Les zones et les rampes n'ont pas besoin d'identité réseau : elles agissent
uniquement sur le serveur, qui possède la physique de la voiture.

Pour vérifier en multijoueur : provoquer un choc à vitesse moyenne et regarder la
fumée chez les deux joueurs ; un choc violent doit éjecter un passager chez tous ;
un joueur à pied répare la voiture ; le klaxon est entendu par l'autre joueur et
disperse les moutons.

### Objets déplaçables

`Draggable` (`Assets/Scripts/Player/Interactor`) rend un objet poussable et
tirable par un joueur. Sélectionnez l'objet dans la scène puis lancez
`DwarfSimulator > Interaction > Make Selection Draggable` : le menu ajoute
`Draggable`, qui ajoute à son tour `Interactable`, `Rigidbody` et
`NetworkTransform`. Les `MeshCollider` de l'objet et de ses enfants passent en
convexe à l'exécution, ce que Unity exige pour un corps dynamique.

- Interagir avec l'objet l'attrape ; interagir de nouveau ou appuyer sur
  Accroupi le relâche. Le joueur garde le regard sur l'objet, marche à moitié
  vitesse, ne court pas et ne saute pas.
- Le serveur possède la physique : il déplace le corps pour garder le décalage
  pris à l'attrapage, donc l'objet est bloqué par les murs et le terrain. Les
  clients reçoivent sa position par `NetworkTransform`.
- L'objet est relâché si le joueur s'assoit, meurt, se déconnecte ou si l'objet
  reste coincé à plus de `breakDistance` pendant `breakDelay` secondes.
- Tout ce qui doit suivre l'objet (comme le `CarLaunchPad` d'une rampe) doit en
  être un enfant.

### Éléments placés dans GameScene

- `Troupeaux réseau` regroupe les moutons contrôlés par le serveur près de la ferme et du camping.
- Les troncs placés sur la route utilisent `Draggable`.
- `Stunt Ramp` et `Stunt Ramp Launch Pad` forment la rampe et son déclencheur.
