# dwarf-simulator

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
référence les fichiers fournis pour la musique et le ramassage. Les autres sons
sont une première palette synthétique originale, placée dans
`Assets/Audio/SFX/Generated`, remplaçable dans ce catalogue par des enregistrements.
Le script `python3 Tools/Audio/generate_placeholders.py` permet de les régénérer.
Les pas distinguent terre, pierre, bois, métal et eau d'après le collider et son
matériau ; ajouter `SurfaceAudio` à un sol ou à son parent permet de choisir
explicitement sa surface. Les terrains utilisent la terre par défaut.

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
