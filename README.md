# dwarf-simulator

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

Le catalogue [GameAudioLibrary](Assets/Resources/Audio/GameAudioLibrary.asset)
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

## Interactions

Approchez-vous d'un objet et regardez dans sa direction : le nom de l'action
apparaît lorsqu'il est accessible. Un cadre peut aussi signaler certains objets,
mais pas la voiture. Un appui court sur Interagir
exécute l'action proposée ; maintenez la touche pour afficher les choix, puis
relâchez-la pour confirmer. Dans le menu, utilisez la souris ou les commandes
Précédent/Suivant (1 et 2 au clavier, croix directionnelle à la manette).
Les touches configurées sont affichées à l'écran.

La voiture propose les places Direction et Pédales, avec leur disponibilité.
Une fois assis, un appui court sur Interagir demande l'autre place, et Saut
permet de sortir. Si l'autre place est occupée, l'interaction échange
immédiatement les deux joueurs. Un joueur à pied ne peut pas prendre une place
occupée. Le serveur arbitre les demandes simultanées.
