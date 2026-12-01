# Low Poly World Builder

## Utilisation directe

1. Ouvrir `Tools > Dwarf Simulator > Low Poly World Builder`.
2. Sculpter normalement un `Terrain` Unity puis le selectionner dans la Hierarchy.
3. Cliquer sur **Convertir le Terrain selectionne**.
4. Depuis `LP Terrain Mesh`, cliquer sur **Sculpter / peindre le Terrain avec l'apercu low-poly**. Utiliser les outils Unity **Raise or Lower Terrain**, **Paint Texture**, etc. Le mesh suit les coups de pinceau avec `Live Sync`, sans regeneration manuelle. L'Inspector du Terrain propose aussi les boutons pour basculer entre le rendu Unity et le rendu low-poly.
5. Sélectionner le Terrain ou son objet `LP Terrain Mesh`, puis créer une route **Ville**, **Terre**, **Montagne**, **Fissurée** ou **Neige**.
6. Modifier le tracé avec les outils **Splines** de Unity. Pour utiliser une spline existante, ajouter **Low Poly Road** au même objet que son `SplineContainer`.
7. Avec `Live Sync`, le tracé et la route suivent les modifications automatiquement. **Régénérer la route** permet aussi de lancer une mise à jour manuelle ; l’Inspector indique le résultat.

Lors de la première génération d’une ancienne route dépourvue de spline Unity, son tracé est transféré vers un `SplineContainer`. Toutes les splines du conteneur possédant au moins deux nœuds sont générées.

Pour déplacer toute la route, déplacer son GameObject. Les nœuds et le mesh se déplacent ensemble. Avec `Live Sync`, déplacer la route recalcule son raccord au sol. Les nouvelles routes sont créées sous leur Terrain source.

Quand une portion quitte le terrain, le générateur prolonge la route à la hauteur du raccord ou de la spline. L’Inspector indique les échantillons sans appui.

Avec `Follow Terrain`, la spline guide le tracé horizontal. La chaussée suit les grandes variations du relief et limite son dévers sur la largeur. `Profile Smoothing` règle l’adoucissement des bosses, `Maximum Crossfall` règle le dévers, et `Terrain Sample Spacing` règle la finesse des mesures. Renseigner `Terrain Source` pour imposer un terrain précis, ou laisser le champ vide pour la détection automatique. `Snap Spline To Terrain` place les nœuds de toutes les splines du conteneur sur la surface visible, en conservant leurs positions horizontales. Les modifications faites avec l’outil Splines sont reprises automatiquement. Désactiver cette option pour conserver les hauteurs des nœuds ; désactiver `Follow Terrain` pour un pont entièrement libre. Désactiver `Follow Terrain` pour utiliser la hauteur de la spline, par exemple pour un pont.

Dans les virages serrés, le bord intérieur se resserre progressivement. Le marquage des routes de ville reste sur l’axe de la spline. Près d’un obstacle latéral, le bord de l’asphalte peut aussi se resserrer pour limiter la bosse.

## Direction artistique

- Le rendu utilise des couleurs de sommets et des normales plates, sans textures photo.
- `Use Source Painting` reprend les poids des couches peintes sur le Terrain Unity, y compris au-delà de quatre couches. Chaque texture fournit sa couleur diffuse moyenne et chaque facette reçoit le mélange peint en son centre. Le détail photographique, les normal maps et les détails d'herbe Unity ne sont pas transférés.
- Si aucune couche diffuse n'est disponible, ou si `Use Source Painting` est désactivé, la palette d'altitude et de pente est utilisée.
- Palette par defaut : herbe vert olive claire, roche gris desature, neige bleu-blanc froid.
- `Resolution 65` donne de grandes facettes ; `129` donne davantage de detail.
- La taille physique est celle du Terrain source. Elle est affichee et modifiable dans l'Inspector de `LP Terrain Mesh`.
- La génération tient compte de la position du Terrain et du placement du GameObject de sortie. `Adaptive Detail` est actif par défaut : il lit les hauteurs et les poids peints entre les sommets de la grille de base, puis ajoute des facettes localement. Un petit coup de pinceau ne disparaît plus dans une cellule de 15 mètres. `Height Error` règle la tolérance en mètres (0,05 par défaut), `Detail Resolution` la finesse maximale des données lues (513 par défaut). Les subdivisions voisines partagent leurs raccords pour éviter les fissures. `Vertex Jitter` concerne la grille uniforme lorsque le raffinement est désactivé. **Mieux suivre le relief du Terrain source** règle la précision sur la heightmap, jusqu’à 1025 échantillons par côté.
- `Rock Slope 35-45` et `Snow Height 0.68-0.78` conviennent a la plupart des montagnes.
- La variation de couleur doit rester faible (`0.04-0.08`) pour conserver une palette propre.

## Routes de montagne

- Garder `Follow Terrain` et `Generate Embankment` actifs.
- Tracer des lacets sur les flancs raides. L’Inspector signale une pente supérieure ou égale à 45 % après génération.
- `Maximum Fill Depth` limite la hauteur des soutènements avec un appui au sol.
- `Shoulder Width` règle la largeur de l’accotement. `Maximum Embankment Width` limite l’étendue du talus.
- Pour une boucle, activer `Closed` sur la spline Unity.
- Pour un pont ou une portion volontairement surelevee, desactiver `Follow Terrain` puis regler la hauteur des points.

## Peindre des chemins sans modifier le relief

1. Selectionner `LP Terrain Mesh`.
2. Choisir `Paint Layer` : Path, Dirt, Grass, Rock ou Snow.
3. Regler `Brush Radius`, `Brush Opacity` et `Brush Hardness`.
4. Cliquer sur **Peindre dans la Scene**, puis dessiner au clic gauche.
5. Utiliser `Alt + souris` pour continuer a deplacer la camera.

Les coups de pinceau sont conserves et reappliques lors d'une regeneration du terrain.
Ils sont également réappliqués après chaque mise à jour automatique, au-dessus de la peinture du Terrain source.

## Sculpture et peinture en direct

`Live Sync` est activé par défaut dans l'éditeur et fonctionne même si le Terrain source est sélectionné et si la fenêtre Low Poly World est fermée. Pendant un coup de pinceau, seules les portions recouvertes par sa région sont recalculées, avec un intervalle minimal de 0,08 seconde entre les mises à jour. Un cache préparé au repos fournit l’aperçu local. Les limites des portions partagent leurs sommets pour garder des raccords fermés. La vitesse effective dépend de la surface du pinceau, de la résolution et du GPU. Les données GPU des pinceaux sont synchronisées avant lecture, y compris lors des régénérations manuelles. Les gestes de sculpture et les révisions du Terrain assurent aussi une reprise lorsque les notifications du pinceau sont retardées. Undo/Redo, les changements de réglages, de taille et les déplacements du Terrain sont également repris. À la fin du geste, les portions sont réunies dans l’asset du terrain, puis les champs, les arbres et les routes concernés sont recalés. Les champs et routes éloignés de la région modifiée restent inchangés. L’aperçu temporaire est exclu des sauvegardes et du jeu ; une sauvegarde ou le passage en Play Mode valide les modifications en attente. L’Inspector affiche le résultat ou une erreur de génération ; le Terrain source propose également **Regenerer le terrain low-poly maintenant**.

Le bouton d'édition avec aperçu conserve le TerrainCollider source pour les outils Unity. Le rendu low-poly reste visible. **Afficher le rendu Terrain Unity** permet de comparer avec la source ; une mise à jour automatique conserve l'aperçu choisi. **Régénérer le terrain low-poly** réaffiche le résultat low-poly et applique à nouveau les options de collider et d'arbres.

Désactiver `Live Sync` pour travailler uniquement par régénération manuelle. Cette synchronisation est un outil d'édition ; elle ne s'exécute pas en Play Mode ni dans le jeu exporté.

## Arbres peints

La liste des arbres reste dans le Terrain Unity. Quand le rendu source est masque, la conversion instancie les prefabs dans `LP Trees` avec leurs colliders, leurs positions horizontales, leurs rotations et leurs tailles. Le pied de chaque arbre suit la facette sous lui. Après la sculpture, les arbres générés sont recalés à la fin du coup de pinceau. Les ajouts et suppressions au pinceau Arbres du Terrain source sont repris automatiquement apres le geste, sans regenerer le terrain ni les champs. Les prefabs inchanges sont reutilises. Depuis le mesh low-poly, le bouton **Selectionner le Terrain pour planter des arbres** ouvre la source et conserve son collider pour le pinceau Unity.

## Champs au contour libre

1. Sélectionner le Terrain ou `LP Terrain Mesh` et ouvrir **Low Poly World Builder**.
2. Choisir **Champ laboure** ou **Champ de mais**. Le mode dessin démarre directement, sans déplacer la vue. Ces commandes se trouvent aussi dans `GameObject > Dwarf Simulator > Low Poly Field`.
3. Cliquer successivement sur le terrain pour poser les points dans leur ordre (3 à 128 points). **Entrée**, un **double-clic** ou un clic sur le **premier point** ferme le contour et génère le champ. **Retour arrière** retire le dernier point ; **Échap** annule. **Alt + souris** garde le contrôle de la caméra. Le contour est prévisualisé et le mesh est généré une seule fois à la validation.
4. Pour un champ existant, **Dessiner un nouveau contour par clics** permet de le redessiner ; annuler conserve son ancien contour. Les poignées et **Maj + clic** restent disponibles pour les retouches. Les contours peuvent être concaves, mais leurs bords ne doivent pas se croiser.
4. Régler `Row Angle`, `Row Spacing` et les couleurs du sol et des sillons.
5. Activer ou désactiver `Plant Corn`. `Plant Spacing`, `Edge Margin`, `Corn Height`, `Plant Variation` et `Seed` règlent les rangées et l'aspect du maïs.
6. `Border Blend Width` règle la largeur du fondu avec le terrain (2 mètres par défaut). `Border Irregularity` rend la lisière moins régulière. `Thin Plants At Border` éclaircit le maïs dans cette bande. Une largeur de 0 conserve un bord net.

Le champ découpe les triangles du terrain low-poly visible selon son contour : le sol et les sillons épousent ses facettes. Les plants sont placés sur cette même surface, restent verticaux et respectent la marge intérieure du contour. Le sol et les sillons disparaissent progressivement en bordure pour laisser apparaître le terrain réel, y compris ses textures. Le maïs conserve son matériau opaque. Aucune modification du TerrainData ni modèle externe de maïs n'est nécessaire. Sans terrain low-poly visible, le sol utilise les triangles de la heightmap Unity.

Avec `Live Sync`, le contour, les réglages, Undo/Redo et la sculpture du terrain recalent le champ automatiquement dans l'éditeur, avec un intervalle de 0,2 seconde entre les mises à jour. Pendant la sculpture du Terrain, ce recalage attend la fin du geste pour garder le pinceau réactif. Le bouton **Regenerer le champ** valide les modifications du terrain en attente avant de recalculer la parcelle. Le sol, les deux modeles de mais et leurs positions sont enregistres pour le jeu exporte. Les collisions restent celles du terrain.

Le contour accepte de 3 à 128 points. `Maximum Plants` limite le nombre de plants (150000 par defaut) : la densite est adaptee automatiquement a ce budget. Un contour invalide conserve le dernier resultat valide et affiche une indication dans l'Inspector. Augmenter les espacements réduit le coût d'affichage. Chaque champ dupliqué reçoit ses propres assets à la génération suivante.

## Optimisations appliquees

- Routes et splines recalées automatiquement après les changements de terrain ; `Follow Terrain` désactivé conserve les ponts et les hauteurs libres.
- Aperçu de sculpture par portions : seul le secteur touché est reconstruit, sans réécriture de l’asset complet ni recalcul des champs et routes pendant le geste.
- Les champs, arbres et routes partagent le même index de surface au lieu de reconstruire chacun cet index.
- Subdivision adaptee a la longueur des portions pour garder les virages propres sans surcharger les petites sections.
- Le mesh du terrain reutilise par defaut le `TerrainCollider` source au lieu de dupliquer un lourd `MeshCollider`.
- Les assets ne sont plus forces a etre sauvegardes sur disque a chaque deplacement.
- Les mises à jour automatiques réutilisent l'asset du mesh, sans optimisation complète du maillage, sans recréation des prefabs d'arbres et sans ajouter d'étapes Undo. Un objet dupliqué reçoit son propre asset à la prochaine génération.
- La reception des ombres URP est desactivee par defaut sur le materiau low-poly afin d'eviter les anneaux noirs des cascades d'ombres.

Les meshes et le materiau generes sont conserves dans `Assets/LowPolyWorld/Generated`.

Les sillons des champs sont filtres dans le shader pour rester stables a distance. Les nouvelles plantations utilisent des rangs espaces de 0,7 m et des pieds espaces de 0,3 m, pour un couvert dense. Maximum Plants (150000 par defaut) limite la generation ; la densite ne diminue que si la surface reelle de la parcelle depasse ce budget.

Le mais utilise des instances GPU regroupees en zones de 12 m preparees une seule fois. La camera teste ces zones au lieu de chaque pied. Les plants proches conservent leurs feuilles detaillees (Corn Detail Distance, 48 m par defaut). Au-dela, un modele de canopee de 54 sommets, ferme jusqu'a une base enfoncee dans le sol, garde le volume du couvert et reste enracine sur les pentes ; a plus de 120 m avec les reglages par defaut, une instance elargie represente quatre pieds voisins. Les matrices sont reutilisees sans allocation par image. Corn View Distance (380 m par defaut) limite les zones visibles. Les zones hors camera sont ignorees ; le sol assure la couverture a tres longue distance.
