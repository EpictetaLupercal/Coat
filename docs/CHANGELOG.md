# Coat 2.0.0 — Epicteta Lupercal

Dans **Fichier → Enregistrer sous**, choisis un projet Coat ou une carte Valve 220. **Ctrl+S** met à jour le fichier actif. Utilise **.coat** pour conserver le plan 2D éditable, les groupes, annotations, arches paramétriques, images intégrées et la progression. Une carte **.map** conserve les brushes, les références de matériaux, les UV, les entités et les patches pris en charge. **Exporter en .map** crée une copie et garde le projet actif.

## Clavier en 3D

Dans **Préférences → Raccourcis clavier → Disposition du clavier**, le mode automatique suit Windows. Utilise ZQSD en AZERTY ou WASD en QWERTY. Maintiens Maj pour accélérer de 50 % jusqu’à 4×. Ctrl+G groupe la sélection et Ctrl+Maj+G la dissocie dans les deux vues. Choisis Personnalisée pour retrouver tes touches de déplacement.

# Coat 2.0.0-preview.37 — Epicteta Lupercal

La vue 3D regroupe les dessins opaques par matériau et par distance et écarte les brushes entièrement masqués dans les zones partiellement visibles. Un anticrénelage léger (FXAA) peut être désactivé dans les préférences graphiques.

# Coat 2.0.0-preview.36 — Epicteta Lupercal

Maj actualise le surlignage des faces même lorsque la souris reste immobile. Le contour s’affiche aussi si la face traverse le plan de coupe proche. Les brushes se dessinent depuis l’extérieur, y compris avec un matériau translucide. Les pilotes OpenGL compatibles utilisent une profondeur inversée à virgule flottante de 32 bits en perspective afin de mieux distinguer les surfaces éloignées.

# Coat 2.0.0-preview.35 — Epicteta Lupercal

La vue 3D écarte les faces arrière des brushes opaques et les zones entièrement masquées par une surface opaque. Les zones proches sont dessinées en premier. Les patches à deux faces et les surfaces translucides gardent leur apparence.

# Coat 2.0.0-preview.34 — Epicteta Lupercal

Les axes du monde restent visibles pendant les mouvements de caméra dans OpenGL. Les brushes continuent de masquer les axes selon leur profondeur.

# Coat 2.0.0-preview.33 — Epicteta Lupercal

La vue 3D éditable utilise OpenGL, des buffers de maillage réutilisables, un regroupement par matériau et un filtrage des zones hors champ. La grille des faces est calculée dans le shader et la sélection utilise toujours la géométrie éditable. Le rendu précédent sert de solution de secours si OpenGL ne peut pas démarrer.

# Coat 2.0.0-preview.32 — Epicteta Lupercal

Ouvrez les cartes Quake et Valve 220 depuis Fichier → Ouvrir. Coat reconstruit les brushes et les patches Quake III éditables et conserve leurs matériaux, leurs UV et les propriétés des entités. Enregistrez le projet en .coat ou exportez-le en .map.

# Coat 2.0.0-preview.31 — Epicteta Lupercal

La synchronisation Unreal transmet les textures et les UV des faces à Coat Bridge 0.2.0. Les pavés qui utilisent la même image partagent une instance de matériau, y compris les instances compatibles de TrenchBridgePython. La barre d’état signale les images ou le matériau parent manquants.

# Coat 2.0.0-preview.30 — Epicteta Lupercal

Options → Unreal Engine → Synchronisation Unreal envoie les pavés droits à Coat Bridge 0.1.0 dans le niveau ouvert. L’envoi couvre la scène initiale, les modifications validées, l’annulation, le rétablissement et la suppression. La barre d’état signale les formes ignorées. Le guide explique la connexion et le renvoi manuel.

# Coat 2.0.0-preview.29 — Epicteta Lupercal

Fichier → Exporter en OBJ permet de choisir le fichier de destination et d’exporter la sélection ou toute la scène. Les groupes de brushes deviennent des objets nommés dans le fichier Wavefront.

# Coat 2.0.0-preview.28 — Epicteta Lupercal

Construire reste le premier mode de Sélection et celui rétabli par Échap. Le cadre est réservé aux modes Objet, Sommet, Arête et Face. En mode Objet, le cadre peut sélectionner des groupes de brushes.

# Coat 2.0.0-preview.27 — Epicteta Lupercal

L’onglet Objets de l’inspecteur accepte les fichiers OBJ, FBX, GLB et STL jusqu’à 20 000 triangles après triangulation. Choisissez la taille du plus grand côté puis glissez l’aperçu dans la vue 3D ou le plan. Les fichiers importés sont conservés dans Assets/Models.

Coat convertit la géométrie en brushes éditables, regroupés à la pose et inclus dans le projet et l’export .map. Le navigateur signale les conversions approximatives et permet de comparer le résultat à la source. Les surfaces ouvertes peuvent recevoir une épaisseur et les détails fins peuvent être simplifiés. Choisissez les textures dans Face.

# Coat 2.0.0-preview.26 — Epicteta Lupercal

Le survol en mode Sélection affiche un contour fin et uniforme. Les préférences graphiques règlent désormais la luminosité de la scène et la transparence de la grille sur les surfaces 3D.

# Coat 2.0.0-preview.25 — Epicteta Lupercal

Les brushes texturés, les aperçus de construction et les patches utilisent un éclairage doux lié à la caméra dans la vue 3D.

# Coat 2.0.0-preview.24 — Epicteta Lupercal

- Un clic sur un matériau dans Face texture les objets sélectionnés. Les faces sélectionnées explicitement restent prioritaires.
- Dans le plan, Espace alterne entre dessus (XY), face (XZ) et droite (YZ). Espace maintenu avec un glisser conserve le panoramique. Un repère dans le coin indique les axes visibles.
- La caméra 3D démarre en perspective avec un champ horizontal de 95°, réglable dans les préférences de caméra. Le 5 du pavé numérique alterne entre perspective et projection orthographique. Les flèches déplacent la caméra de la vue active.
- Les deux vues partagent un fond gris foncé. Les contours de sélection suivent le panoramique du plan. En 3D, le survol d’une face souligne aussi le reste du brush avec un trait plus fin.
- Déplacer, Pivoter et Redimensionner rejoignent la barre supérieure. Les icônes ont un intérieur gris clair et les commandes indisponibles restent visibles en gris.
- Une nouvelle Box mesure initialement un pas de grille en épaisseur. Alt permet toujours de régler sa hauteur pendant un tracé horizontal en 3D.

# Coat 2.0.0-preview.23 — Epicteta Lupercal

Les icônes de la barre d’outils, des transformations et des commandes ont un trait plus fin, des angles nets et des extrémités plates.

# Coat 2.0.0-preview.22 — Epicteta Lupercal

Les lignes de grille sont plus fines sur les surfaces des brushes et leurs aperçus en 3D.

# Coat 2.0.0-preview.21 — Epicteta Lupercal

Les brushes sélectionnés affichent toutes leurs arêtes en 3D. Les portions masquées par la géométrie restent visibles avec un trait atténué.

# Coat 2.0.0-preview.20 — Epicteta Lupercal

Les deux barres d’outils disposent de verrous indépendants pour la projection de texture et les UV, ainsi que de deux commandes de cadrage. Le bouton souris 5 cadre la sélection dans la vue active. Le bouton 4 permute les vues.

# Coat 2.0.0-preview.19 — Epicteta Lupercal

L’outil Sélection crée des arches en plein cintre paramétriques dans les deux vues. Choisissez Box ou Arche, réglez le nombre de coupes dans la barre et les dimensions et l’orientation dans l’inspecteur. L’export crée un brush convexe par claveau. La conversion rend les claveaux éditables indépendamment.

# Coat 2.0.0-preview.18 — Epicteta Lupercal

Le repère central respecte la profondeur de la scène 3D. Les guides de déplacement suivent le centre de l’objet ou de la sélection. L’onglet Face affiche la galerie complète avec une sélection directe par miniature.

# Coat 2.0.0-preview.17 — Epicteta Lupercal

Dans l’aperçu UV, le glisser déplace la texture, le cercle la fait pivoter et la molette règle son échelle. Le repère central reste visible devant la géométrie 3D. Des guides en pointillés suivent la sélection pendant un déplacement.

# Coat 2.0.0-preview.16 — Epicteta Lupercal

Le navigateur de matériaux découvre les images dans Assets/Textures. Les curseurs U et V affichent l’échelle et la texture en direct. Le cadenas conserve les proportions. Le modificateur Miroir reflète les brushes autour du pivot actif selon X, Y ou Z. Deux thèmes rejoignent les préférences, Clair et Synthwave.

# Coat 2.0.0-preview.15 — Epicteta Lupercal

Les deux fenêtres partagent le même inspecteur à onglets. La vitesse de vol se règle de 0,25× à 4× autour de 480 unités par seconde, diagonales comprises. Dans Modificateurs, Différence utilise le brush sélectionné pour découper tous les brushes recoupés. Une découpe réussie consomme le brush de découpe et s’annule en une étape.

# Coat 2.0.0-preview.14 — Epicteta Lupercal

Le tracé 3D s’ancre à la face touchée ou au plan Z=0 dans le vide. Le plan reste fixe pendant le glisser. Les tracés sur un mur s’étendent d’un pas de grille vers l’extérieur. La vue de dessus reprend les bornes Z de la dernière sélection.

# Coat 2.0.0-preview.13 — Epicteta Lupercal

Les axes du monde X (rouge), Y (vert) et Z (bleu) se croisent à l’origine dans la vue 3D. Ils suivent la perspective de la caméra.

# Coat 2.0.0-preview.12 — Epicteta Lupercal

La vue 3D utilise un fond gris et la grille des surfaces. Le survol d’un brush sélectionné affiche les axes et les dimensions à ses coins. Sélection crée les blocs et permet de régler leur hauteur. L’inspecteur Face affiche la projection UV et le navigateur de matériaux même sans sélection. Les thèmes Classique et Bordeaux sont fournis en JSON.

# Coat 2.0.0-preview.11 — Epicteta Lupercal

Dans l’outil Coupe, Ctrl+Entrée parcourt les modes Garder l’arrière, Garder l’avant et Garder les deux. Entrée applique la coupe affichée. Les deux vues partagent le même aperçu.

# Coat 2.0.0-preview.10 — Epicteta Lupercal

Les préférences réunissent apparence, raccourcis, graphismes, caméra 3D, plan 2D et sons. La recherche couvre les réglages et les commandes. Le profil est transférable en JSON et la vitesse de la barre caméra est mémorisée entre les sessions.

# Coat 2.0.0-preview.9 — Epicteta Lupercal

Les six faces du bloc sont visibles dans l’aperçu de construction. Pendant une transformation, les surfaces gardent leurs couleurs, leurs textures et leur grille. À droite de la barre d’options 3D, le curseur caméra règle la vitesse de déplacement en unités par seconde.

# Coat 2.0.0-preview.8 — Epicteta Lupercal

Coat s’ouvre sur la perspective 3D. ZQSD déplace la caméra quand la vue 3D a le focus. Échap désactive l’outil modal et revient à la sélection. Les outils utilisent des icônes colorées. Pendant une modification, le volume est affiché avec un aperçu mat. À la validation, une onde brève parcourt les surfaces modifiées.

# Coat 2.0.0-preview.7 — Epicteta Lupercal

Un trait fin rouge-orangé souligne les objets sélectionnés en 3D. La jauge d’XP reste dans la fenêtre principale, même après permutation des vues. Un nouveau projet ou un projet ouvert démarre en mode Sélection dans le plan. La sortie de l’onglet Modificateurs rétablit l’inspecteur sans erreur d’indice.

# Coat 2.0.0-preview.6 — Epicteta Lupercal

Le plan XY et la perspective partagent les outils de brush. Déplacez ou dupliquez un objet en le glissant, extrudez une face et placez un plan de coupe depuis les deux vues. Les poignées de rotation et d’échelle, le balayage et les patches Quake III utilisent l’historique du projet. L’inspecteur Face propose le transfert par projection, par rotation ou du matériau seul. Le profil clavier TrenchBroom AZERTY est facultatif.

# Coat 2.0.0-preview.5 — Epicteta Lupercal

Le parallélépipède se pose sur la grille ou sur un bloc existant. Relâcher termine la construction. Sa hauteur suit le pas de grille et peut être réglée manuellement. Maj + clic sélectionne une face depuis les outils 3D et son contour reste visible. La barre 3D regroupe les commandes de construction et de modification.

# Coat 2.0.0-preview.4 — Epicteta Lupercal

## Édition des brushes et des surfaces

Créez, coupez et cisaillez les brushes dans la vue du projet. Les poignées permettent de déplacer sommets, arêtes et faces sur la grille des surfaces. L’onglet Face règle les matériaux et les UV Valve 220. Alt-clic transfère la projection de la source sur une autre face.

# Coat 2.0.0-preview.3 — Epicteta Lupercal

## Barres d’outils communes en double vue

Les deux vues utilisent la même barre et les mêmes commandes de sélection et de transformation. La fenêtre détachée suit le thème actif, y compris au survol. Le parallélépipède se trouve dans Formes et conserve ses réglages lors des permutations.


## Édition en double vue

Tracez la base aimantée d’une boîte en 3D et saisissez sa hauteur. Les deux vues partagent la sélection, les transformations, l’historique et l’XP du projet. Les raccourcis de grille fonctionnent depuis la vue 3D. F11 bascule le plein écran dans la fenêtre active.


## Double vue du projet

Le menu Options ouvre le plan 2D et l’aperçu 3D côte à côte ou dans deux fenêtres. Les deux boutons latéraux permutent les vues. L’aperçu 3D affiche la géométrie exportable et la sélection, avec le pas de grille du plan.


## 1.7.2 — Réouverture des plans allégée

Rouvrir le plan actif conserve son état dans l’éditeur. Le contexte OpenGL est réutilisé lors des changements d’interface et les entrées d’annulation partagent les données de l’image de référence.


## 1.7.1 — Zoom à la molette plus fluide

Le rendu OpenGL réutilise le dessin pendant les zooms rapides et restitue les détails à l’échelle finale après l’arrêt de la molette.


## 1.7 — Vues OpenGL

Le plan et le cube en orbite utilisent OpenGL. Le panoramique réutilise la scène enregistrée et les pixels en mémoire GPU. La minicarte garde sa topologie en cache et actualise le cadre de caméra pendant le déplacement.

## 1.6.5 — Panoramique et minicarte allégés

- Pendant un panoramique, les mouvements de souris sont regroupés en une mise à jour de la vue par image.
- Les animations décoratives des menus se mettent en pause pendant le panoramique et reprennent à la même position au relâchement.
- La minicarte affiche une silhouette monochrome approximative du plan. Le cadre de caméra et les marqueurs se déplacent par-dessus cette silhouette mise en cache.

## 1.6.4 — FPS affichés de l’application

- La barre d’état utilise les événements PresentMon du processus Coat pour mesurer ses images affichées. Elle indique que la mesure est indisponible lorsque Windows refuse la trace graphique.

## 1.6.3 — Compteur FPS

- La barre d’état affiche la fréquence de rafraîchissement de la vue 2D.

## 1.6.2 — Minicarte à plat et halo des pings

- La minicarte suit les axes du plan. Une petite flèche sur son bord indique la direction de la caméra quand son centre sort de la carte.
- Chaque nouveau ping déclenche un halo qui s’agrandit avant de s’effacer dans le plan et la minicarte.

## 1.6.1 — Volet de la minicarte

- La poignée descend jusqu’aux boutons de ping quand la carte se replie et retrouve le sommet à la réouverture.

## 1.6 — Minicarte, pings et progression par projet

- La minicarte repliable à 45°, en bas à gauche, montre les niveaux visibles. Cliquez sur la carte ou glissez le cadre pour centrer la vue sans changer le zoom.
- Posez un ping Repère, À revoir ou À tester depuis les deux vues. Le clic droit permet d’épingler le ping en marqueur modifiable. Les raccourcis de ping sont libres et leur son se règle dans les préférences.
- Le HUD affiche le niveau, l’XP précise au survol et les commandes contextuelles. La sauvegarde, la création, l’export et les quêtes font progresser chaque projet séparément.

## 1.5.5 — Halo sur toute la sélection

- Le halo illumine immédiatement toute l’arête ou tout le contour de la zone sélectionnée. L’effet est plus marqué sur les zones et suit le bord de leurs trous.

## 1.5.4 — Sélection d’arêtes et de zones

- Un halo se resserre au clic sur une arête ou une zone. L’arête s’illumine dans les deux sens et la surbrillance de la zone suit aussi le contour de ses trous.

## 1.5.3 — Retour visuel de l’extrusion

- Valider une extrusion par Maj+glisser ou par décalage déclenche l’impulsion de construction lorsqu’elle crée une zone fermée.

## 1.5.2 — Retour visuel des interactions

- De brèves surbrillances accompagnent la sélection de points, d’arêtes et de zones, la sélection au rectangle et les déplacements validés.
- Une impulsion accompagne la fermeture d’un contour ou la création d’une forme. Elle remonte les marches dans le sens de la montée.
- **Préférences → Retour visuel des interactions** permet de régler séparément la sélection et la construction. Les effets respectent le réglage Windows des animations et restent hors des exports.

## 1.5.1 — Modes de sélection

- Les boutons Points, Arêtes et Zones se trouvent au début de la barre contextuelle de Sélection, devant les transformations.

## 1.5 — Barre d’options contextuelle

- Une barre sous les outils rapproche du plan les transformations, les formes et leurs réglages numériques courants.
- L’inspecteur conserve les propriétés de la sélection, les groupes, l’extrusion et les réglages détaillés des escaliers.

## 1.4.3 — Barre d’outils et inspecteur

- La barre d’outils regroupe les commandes et donne un accès direct à la sélection de points, d’arêtes et de zones. **Cotation** reste entre **Dessin** et **Gomme**.
- En mode Sélection, le clic droit permet aussi de grouper, de changer de niveau, d’isoler la sélection et d’ouvrir le miroir.
- L’inspecteur propose les onglets **Plan**, **Sélection** et **Modificateurs**. **Plan** regroupe les réglages des niveaux, leur aperçu repliable et l’image de référence.

## 1.4.2 — Mode Focus

- Appuyez sur **/** avec une sélection pour l’isoler et la cadrer dans la vue 2D. Appuyez de nouveau sur **/** pour retrouver le cadrage précédent. Le raccourci est configurable dans les préférences.

## 1.4.1 — Miroir et booléen

- **Miroir** retourne la sélection autour d’un axe horizontal ou vertical. Activez **Conserver l’original** pour créer une copie symétrique.
- L’onglet **Modificateurs** affiche un aperçu de l’union, de la différence ou de l’intersection. Choisissez deux zones fermées du niveau actif ou tracez un rectangle temporaire comme deuxième opérande. L’application du résultat s’annule en une étape.

## 1.4 — Sons de l’éditeur

- La sélection et le dessin jouent chacun un clic bref. Dans **Options → Sons de l’éditeur**, réglez le volume, activez chaque son séparément, écoutez-le ou choisissez un WAV local. Coat utilise son son intégré si le fichier personnalisé est absent ou illisible.

## 1.3.9 — Vue 3D

- **Options → Vue 3D** ouvre une fenêtre avec un cube centré. Maintenez le clic gauche pour tourner autour du cube et utilisez la molette pour zoomer. Dans cette fenêtre, **F** recadre le cube. Le raccourci est personnalisable dans les préférences.

## 1.3.8 — Fond de l’inspecteur

- Le fond de l’inspecteur adopte une teinte plus froide et des formes plus discrètes dont les faces ombrées donnent du relief.

## 1.3.7 — Aperçu des niveaux

- L’aperçu en trois quarts des niveaux gagne un peu de hauteur dans les deux dispositions de fenêtre.

## 1.3.6 — Décorations animées des menus

- Un seul tracé cyberpunk anime les deux barres. Les facettes de l’inspecteur reprennent le thème actif et défilent à partir d’une image mise en cache. Désactivez les deux fonds dans **Préférences → Apparence**.
- Les motifs restent fixes lorsque les animations sont désactivées dans Windows.

## 1.3.5 — Logo dans l’en-tête

- Le fond transparent du logo laisse apparaître le thème et le nom Coat s’affiche une seule fois.

## 1.3.4 — Logo officiel

- Le logo officiel de Coat apparaît dans l’en-tête, sur l’icône Windows et dans le README.

## 1.3.3 — Raccourcis des boutons

- Les infobulles affichent le raccourci actif entre parenthèses après le nom du bouton. Maintenez Maj pour lire la description.

## 1.3.2 — Plugins Lua

- Le menu Plugins détecte les fichiers `.lua` et les extensions dont le dossier contient un `main.lua`. Il permet d’ouvrir le dossier, de lire le code et de lancer une extension.
- L’API Lua donne accès à la grille et aux niveaux. Elle permet d’ajouter des contours rectangulaires en une opération annulable. Le plugin Plan summary est fourni.

## 1.3.1 — Panneau droit et raccourcis de transformation

- Glissez le bord gauche du panneau droit pour régler sa largeur. L’aperçu des niveaux est plus haut et les commandes utilisent des icônes compactes.
- Les menus déroulants utilisent du texte noir sur blanc. La barre de menus suit le thème choisi.
- Avec une sélection, S, R et T activent la mise à l’échelle, la rotation et le déplacement. Les textes et jetons se redimensionnent et pivotent sur le plan.

## 1.3 — Interface compacte et thème Bordeaux

Les outils et transformations utilisent des icônes. Maintenez Maj au survol pour lire leur description. Les sections Groupes et Export .map mémorisent leur ouverture pendant la session. Le thème Bordeaux se choisit dans Préférences → Apparence.


## 1.2 — Export .map selon la couleur

- Les formes imbriquées ou voisines ne fusionnent que si leurs couleurs RVB, niveau et extrusion sont compatibles. Deux couleurs de sol différentes restent distinctes.
- Les piliers blancs dans un sol orange conservent leur géométrie et leurs hauteurs. Le sol est découpé autour des formes intérieures pour éviter les solides superposés.
- Les zones vides restent des trous. Les morceaux compatibles de même couleur continuent à fusionner ; une forme convexe intérieure conserve un brush unique.
- Les couleurs source sont indiquées dans les commentaires des brushes. Les textures `__TB_empty` restent inchangées : ces commentaires ne créent pas de matériaux colorés dans l’éditeur de carte.
- Les fichiers `.coat` existants restent compatibles. Le titre affiche **Coat — v1.2**, depuis la configuration du projet.

## 1.1.7 — Ignorer les groupes

- Bouton Ignorer les groupes dans Select → Groupes, disponible même sans sélection et mis en évidence lorsqu’il est actif.
- Activez pour sélectionner individuellement points, arêtes et zones. La sélection courante est effacée à l’activation ; les groupes restent intacts.
- Le mode persiste après désélection, Échap, changement de mode et modifications. Recliquez pour réactiver les groupes et étendre la sélection courante à leurs membres.
- Le bouton reflète aussi le mode individuel du double-clic et permet d’en sortir.
- Aucun changement du document ou de l’historique. Un projet s’ouvre avec la sélection normale des groupes. Commande configurable sans touche par défaut.

## 1.1.6 — Validation du texte et sélection mixte

- Entrée valide le texte ; Maj+Entrée ajoute un retour à la ligne au curseur. Les textes multilignes existants restent pris en charge.
- En sélection, le rectangle depuis le vide inclut textes et jetons entièrement contenus, dans les modes Points, Arêtes et Zones.
- Textes, jetons et géométrie se déplacent, se dupliquent, se copient/collent, se coupent, se suppriment et se transfèrent de niveau ensemble. Annulation en une étape.
- Ctrl+clic et Ctrl+rectangle ajoutent à la sélection. Échap désélectionne tout. Les niveaux masqués restent exclus ; la sélection entre niveaux inclut les annotations inférieures visibles.
- Les nouveaux jetons restent désélectionnés après leur pose.

## 1.1.5 — Couleurs en direct et pose rapide des jetons

- Un nouveau jeton reste désélectionné. Changer de symbole prépare le suivant ; un jeton existant reste sélectionnable pour modification.
- Bouton avec icône de roue et aperçu de la couleur courante. Bulle ancrée avec roue, HSV, Hex, RGB, couleurs enregistrées, ajout et icône de pipette.
- Valeurs valides appliquées immédiatement, sans Accepter. Fermer par clic extérieur ou Échap conserve la couleur courante. Une saisie incomplète conserve la dernière couleur valide.
- Une session de couleur sur un objet du plan s’annule en une étape. Changer seulement la couleur du pinceau ne crée pas d’entrée dans l’historique.
- Pipette directement sur le canvas, image de référence comprise. Clic pour prélever ; Échap ou clic droit pour annuler et revenir à la bulle.
- Couleurs enregistrées : ajout avec + et suppression au clic droit conservés.

## 1.1.4 — Outil Jetons et palette de symboles

- Bouton Jetons à côté de Texte, sans ancien sélecteur Texte/Jeton dans le panneau.
- Palette de 22 icônes : rond, carré, triangle, croix, validation, crâne, étoile, cœur, armure, explosion, munitions, fusée et chiffres 0 à 9. Noms au survol uniquement.
- Choix de forme, couleur et taille avant placement ; sélection pour modifier un jeton existant. Aimantation, déplacement, duplication, presse-papiers et annulation conservés.
- Dessins vectoriels et chiffres en contours, exports PNG/SVG et sauvegarde des formes. Les anciens jetons restent ronds.
- Commande Jeton configurable ouvrant le nouvel outil, sans touche attribuée automatiquement.

## 1.1.3 — Outil Cote indépendant

- Bouton Cote entre Draw et Erase. Retiré de la liste des styles de Draw. Deux clics terminent chaque cote.
- Sélectionner une cote pour modifier Taille de police et Taille des flèches à droite. Valider par Entrée ou Appliquer la cote.
- Réglages également disponibles pour les nouvelles cotes dans l’outil Cote. Taille de police de 4 à 256, calculs acceptés, sauvegarde et exports PNG/SVG compris.
- Anciennes cotes : police 12 par défaut. Commande configurable sans raccourci attribué automatiquement.

## 1.1.2 — Cotes et extrémités indépendantes

- Draw : deux listes visuelles Début/Fin avec Aucune, Triangle, Diamant, Ronde et Ouverte. Les formes se règlent séparément.
- Taille des flèches validée par Entrée ou en quittant le champ. Suppression des anciens boutons et cases du panneau.
- Style Cote dans la liste des traits : double flèche triangulaire, deux barres perpendiculaires et distance centrée en unités du plan, incluse dans PNG/SVG. La distance suit les transformations.
- Une cote utilise une arête normale : les intersections peuvent la découper en segments, chacun avec sa distance. Revenir à Continu/Long/Court pour personnaliser les extrémités.
- Compatibilité des anciens styles, sauvegarde et copie des réglages indépendants. Nouvelles commandes configurables sans touche attribuée par défaut.

## 1.1.1 — Sélection individuelle dans les groupes

- Double-clic en sélection : isoler un point, une arête ou une face sans dissocier le groupe.
- Clics suivants, Ctrl+clic, déplacements et transformations restent individuels jusqu’à la désélection.
- Échap ou clic dans le vide : retour à la sélection normale des groupes.

## 1.1.0

- Version de la barre de titre, de l’en-tête et de la fenêtre À propos issue du projet.
- Remplissages avec trous par contours Even-Odd, exports PNG/SVG cohérents et niveaux indépendants.
- Dézoom étendu à 1 %, y compris lors de la réouverture d’un projet.
- Un brush pour chaque contour convexe sans trou, même après rotation ou mise à l’échelle.
- Fusion convexe des morceaux issus des formes concaves, sans combler les trous.
- Nettoyage des sommets colinéaires ; format .coat et règles de murs/sols conservés.

## 1.0.8 — Sélection et dessin

- Champs X/Y regroupés pour le déplacement, les coordonnées et les facteurs d’échelle ; boutons Grouper/Dissocier sur une ligne.
- Huit poignées d’échelle : côtés pour un axe, coins pour deux axes, Maj sur un coin pour conserver les proportions. Le côté opposé reste fixe. La saisie numérique utilise toujours le centre.
- Clic droit simple : menu contextuel blanc ; clic droit glissé : déplacement de la vue conservé.
- Dissoudre les sommets reconnecte les sommets à deux arêtes. Les jonctions, extrémités, triangles qui seraient aplatis et nouveaux croisements sont conservés. Dissoudre les arêtes fusionne les faces adjacentes en retirant leurs frontières intérieures ; les frontières extérieures restent intactes.
- Couleurs, motifs, dégradés et groupes conservés lorsque possible. Une face fusionnée reprend le remplissage ayant le plus grand recouvrement ; une égalité est départagée par la clé de face. Annulation en une étape.
- Réglages Arrow déplacés dans Draw, sélecteur visuel déroulant du style du trait et aperçu sur le canvas. Pour modifier des flèches existantes, sélectionner les arêtes puis ouvrir Draw.
- Commandes de dissolution configurables dans les préférences, sans raccourci attribué par défaut.

## 1.0.7

- Jetons colorés et aimantation des annotations aux sommets, milieux et à la grille.
- Remplissage uni ou en dégradé à deux couleurs, angle configurable.
- Flèches au début, à la fin ou aux deux extrémités, trois styles et taille réglable.
- Molette dans les champs numériques actifs et icônes pour les motifs de remplissage.
- Sauvegarde, duplication, presse-papiers et exports PNG/SVG des nouveaux éléments.
- Nouvelles commandes configurables, sans raccourci attribué par défaut.

## 1.0.6

- Raccourcis facultatifs et effaçables, sans nouvelle attribution automatique ; conflits explicites.
- Calculs arithmétiques dans les champs et validation contextuelle par Entrée.
- Sélections et groupes sur plusieurs niveaux, renommage et panneau Organisation.
- Fichiers récents et sauvegarde complète des paramètres d’affichage.
- Optimisation du rendu, de la navigation et des recherches d’intersections.


## 1.0.5

- Échap annule le geste, retire la sélection et revient à Sélection, y compris sans sélection.
- Préférences par catégories, avec recherche et préréglages Ergonomique / Classique. La capture d’un raccourci nécessite un clic explicite.
- Raccourcis ergonomiques : Z/X/F pour la sélection, A pour cadrer, W pour déplacer, Maj+R pour tourner, Maj+S pour redimensionner, Maj+H pour les niveaux inférieurs et Ctrl+, pour les préférences.
- Migration des anciennes valeurs par défaut, en conservant les raccourcis personnalisés et en évitant les conflits.
- Cercles et escaliers : saisie manuelle, petites flèches et touches Haut/Bas pour ajuster les valeurs, avec respect des limites.
- Livraison sans fichiers d’exemple, application dans app/, ZIP dans dist/, guides dans docs/, anciennes versions dans archive/ et résultats des tests dans artifacts/.
- Format .coat 6 et export .map inchangés.
- Vérification de publication : messages de compilation et de tests en anglais, liens du README adaptés à GitHub et prérequis Windows explicites.
- Mesures de l’aperçu selon la langue de l’interface et titre SVG en anglais. Paramètres régionaux et noms Unicode vérifiés par les tests.

# Coat 1.0.4 — Epicteta Lupercal

- Numérotation corrigée : les correctifs précédents sont 1.0.1, 1.0.2 et 1.0.3.
- Panneau de droite allégé : réglages, actions et mesures restent visibles. Les explications sont regroupées dans le bouton ? de chaque outil, au survol ou au clic.
- Suppression des titres redondants et des paragraphes permanents dans les panneaux des outils et des niveaux.
- Elevation Z devient Height en anglais, Hauteur en français. Calcul des altitudes et exports inchangés.

# Coat 1.0.3 — Epicteta Lupercal

- Export .map : la couleur des murs crée les murs, les autres remplissages créent des sols et les zones sans remplissage ne créent aucun objet.
- Sols de 16 unités d’épaisseur, surface au Z du niveau. Les zones vides imbriquées restent des trous ; murs et sols restent séparés.
- Libellés génériques « Exporter en .map » et « Export .map » dans les menus, panneaux et guides. Exemple renommé Example-Map.
- Contours orthogonaux décomposés en rectangles, diagonales et courbes conservées. Format de projet 6 inchangé.

# Coat 1.0.2 — 23 octobre 2026 — Epicteta Lupercal

- Export .map Valve 220 au format .map depuis le menu Fichier : les zones remplies en blanc deviennent des murs. Couleur configurable dans l’outil Couleur.
- Hauteur Z réglable dans le cadre Niveaux. Base du mur au Z du niveau, sommet au Z du niveau supérieur existant, ou +192 unités au dernier niveau.
- Décomposition des contours orthogonaux en brushes rectangulaires, conservation des diagonales, courbes et ouvertures. Tous les niveaux sont exportés indépendamment de leur visibilité.
- Z et couleur des murs sauvegardés dans le format .coat 6, avec Annuler/Rétablir. Lecture des formats 1 à 5 conservée.
- Exemple .coat et .map fourni. L’export porte sur la géométrie des murs ; les matériaux et autres éléments du jeu se règlent dans un éditeur de cartes.

# Coat 1.0.1 — 22 octobre 2026 — Epicteta Lupercal

- Correction des ralentissements lors de l’ajout de géométrie : index locaux des points et des arêtes, rejet des segments éloignés avant calcul des intersections, recherches limitées au niveau concerné.
- Affichage → Afficher les niveaux inférieurs : masque ou réaffiche les points, arêtes, remplissages et annotations des niveaux inférieurs, indépendamment des contours des niveaux supérieurs.
- Le cadrage, le PNG et le SVG respectent les deux options de visibilité. Le niveau actif reste visible. Le choix est conservé lors d’un changement de langue pendant la session.
- Format .coat inchangé ; aucune conversion des plans existants nécessaire.

# Coat 1.0 — 22 octobre 2026 — Epicteta Lupercal

- Anglais par défaut, choix English / Français dans les préférences. Application immédiate à l’enregistrement, sans redémarrage.
- Traduction des menus, panneaux, raccourcis, messages, confirmations, aide et indications de la grille avec une terminologie cohérente de level design.
- Conservation des raccourcis existants ; sauvegarde atomique de la langue avec les raccourcis.
- Plan, sélection, vue, historique et palette conservés lors du changement de langue. Textes et noms de groupes des utilisateurs inchangés.
- Guide anglais et exemple d’escaliers légendé en anglais. Format de projet 5 inchangé.

# Coat 0.8 — 22 octobre 2026 — Epicteta Lupercal

- Suppression des 12 couleurs prédéfinies : palette personnelle de 12 cases vides.
- Carré + dans la roue pour enregistrer la couleur dans la première case libre ; clic droit → Supprimer pour libérer une case. Couleurs conservées entre les lancements.
- Pipette dans la roue pour prélever les couleurs visibles du plan et des images de référence, avec aperçu, code hexadécimal et annulation par Échap ou clic droit.
- Escaliers : contours continus et marches au style natif Long dans l’aperçu, le plan et les exports. Styles conservés par l’historique, les transformations et le presse-papiers.
- Format de projet 5 inchangé ; les projets existants gardent leurs styles.

# Coat 0.7 — Epicteta Lupercal

- Panneau Transformations dans Sélection : Translation, Rotation et Échelle, avec icônes vectorielles dédiées.
- Rotation et échelle à la souris autour du centre de la sélection, ou par saisie numérique ; facteurs X/Y indépendants et miroir disponibles.
- Annulation des gestes, historique, couleurs, motifs et groupes conservés.
- Shapes → Escaliers : droits, L, U et colimaçon. Orientation selon le déplacement de la souris, aperçu, nombre de marches, largeur, sens de virage et angle du colimaçon.
- Génération des contours, traits de marches et paliers dans un groupe. Exemple des quatre types fourni.
- Format de projet 5 inchangé. Export PNG limité à la grille et au plan avec échelle.

# Coat 0.6 — 22 octobre 2026 — Epicteta Lupercal

- Copier, couper et coller la sélection via Ctrl+C, Ctrl+X, Ctrl+V et le menu Édition. Presse-papiers Windows, collage au centre de la vue sur le niveau actif, conservation des groupes, couleurs, motifs et annotations, annulation/rétablissement.
- Déplacement d’une forme fermée entièrement sélectionnée depuis sa surface en mode Points ou Arêtes ; déplacement précis et extrusion par arête conservés.
- Affichage optionnel des niveaux supérieurs en traits rouges très fins, via Affichage ou H. Repères non modifiables, sans remplissage ni texte, repris dans les exports.
- Mise à niveau des préférences sans perdre les raccourcis existants.
- Format de projet 5 pour conserver les points indépendants collés ; lecture des formats 1 à 4.

# Coat 0.5.1 — 22 octobre 2026 — Epicteta Lupercal

- Correction de l’export PNG : uniquement la grille et le plan avec l’échelle, sans menus, barre d’outils, panneau latéral ni badge de vue.
- Le cadrage et le zoom affichés sont conservés. L’option d’export de la fenêtre complète est retirée.

# Coat 0.5 — 22 octobre 2026 — Epicteta Lupercal

- Bouton Roue de couleurs dans les outils Couleur et annotations : disque de teinte/saturation, luminosité, hexadécimal, aperçu avant/après, validation ou annulation.
- Export PNG de la fenêtre complète de Coat par défaut, avec une option pour la vue du plan seule dans le champ Type.
- Cadrage et zoom actuels conservés, règles de coordonnées et barre d’échelle incluses dans les deux exports PNG.
- Le document, la sélection et le zoom restent inchangés après l’export ; les surbrillances d’édition ne sont pas imprimées.
- Format de projet inchangé (4).

# Coat 0.4 — Epicteta Lupercal

- Préférences de raccourcis clavier persistantes, validation des doublons et restauration des valeurs par défaut.
- Menus Fichier, Édition, Affichage et Aide blancs avec texte noir.
- Annotations multilignes avec taille, couleur, position, déplacement, duplication, niveaux et annulation.
- Lignes continues, tirets longs ou courts ; styles préservés lors du découpage, de la duplication et des transferts de niveau.
- Remplissages unis, à bandes verticales plus sombres ou petits points, conservés lors du découpage des zones.
- Export PNG/SVG des annotations et motifs. Format de projet 4, lecture des formats 1 à 3.

# Coat — historique des versions

Epicteta Lupercal

## 0.3 — 21 octobre 2026

- Suppression d’un niveau et de son contenu, avec annulation et rétablissement. La navigation saute les niveaux supprimés.
- Opacité progressive des niveaux inférieurs selon leur distance, toujours supérieure à 12 %. Niveaux supérieurs toujours masqués.
- Remplissages du niveau actif à 88 % d’opacité, y compris dans les exports.
- Outil Shapes (`R`) : rectangles de quatre points et cercles réguliers de 3 à 128 points, par deux clics ou cliquer-glisser, avec aperçu.
- Groupes avec `Ctrl+G`, dissociation avec `Ctrl+Maj+G`, sélection et déplacement de l’ensemble, sauvegarde, duplication et affectation de niveau.
- Champs Décalage X/Y conservés après application et lors des changements d’outil ou de sélection pendant la session.
- Aperçu des niveaux plus compact sur les petites fenêtres ; réduction des étiquettes de longueur automatiques pour les grandes sélections.
- Format de projet version 3, avec lecture des projets 0.1 et 0.2.

## 0.2 — 21 octobre 2026

- Grille vide sans message de bienvenue.
- Attribution Epicteta Lupercal dans les sources, les métadonnées, l’en-tête et À propos.
- Échap retire la sélection ou le point de tracé, puis désactive l’outil s’il n’y a plus de sélection.
- État sans outil actif au démarrage ; cliquer à nouveau sur un outil le désactive.
- Suppression de Document dans le panneau de droite. Image de référence et Repères apparaissent uniquement sans outil actif.
- Cadre Niveaux toujours présent, avec aperçu non interactif en trois quarts : fond noir, plans gris, plan actif rouge.
- Navigation entre niveaux, dessin indépendant et affectation des sélections avec leurs couleurs.
- Niveaux inférieurs à 23 % d’opacité, niveaux supérieurs masqués ; édition limitée au niveau actif.
- Sauvegarde des niveaux, migration des anciens plans au niveau 0, annulation et rétablissement des affectations.
- Exports PNG et SVG conformes à la visibilité des niveaux.

## 0.1 — 21 octobre 2026

Première version Windows : grille, dessin aimanté, sélection de points/arêtes/zones, extrusion, gomme, couleurs, image de référence, sauvegarde et exports.
