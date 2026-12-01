# Driftless

Driftless est un projet que je développe pour avoir une application Windows qui permet de personnaliser ses manettes PlayStation directement depuis son PC.

L'idée est de pouvoir gérer facilement la lumière de sa manette, créer différents profils et ajouter progressivement d'autres fonctionnalités comme le remapping des touches, la gestion des zones mortes, des actions automatiques (anti-inactivité, auto-clic) ou une lumière qui suit la musique et l'écran.

Le projet prend en charge les **DualShock 4** et **DualSense**, en USB comme en Bluetooth.

> Projet indépendant, non affilié à Sony Interactive Entertainment.  
> « PlayStation », « DualShock » et « DualSense » sont des marques de Sony.

## Fonctionnalités actuelles (Phase 1)

Pour cette première phase, je me suis concentré sur la personnalisation de la manette et la gestion des profils.

- Compatibilité DualShock 4 et DualSense (USB et Bluetooth).
- Gestion de plusieurs manettes en même temps.
- Personnalisation de la couleur de la lightbar.
- 8 effets lumineux : fixe, respiration, arc-en-ciel, battement, batterie, flamme, gyrophare et dégradé.
- Création de profils personnalisés.
- Possibilité d'avoir un profil différent pour chaque manette.
- Gestion de la LED joueur sur DualSense.
- Alerte lorsque la batterie est faible.
- Vue de la manette avec les touches, les sticks, les gâchettes et le pavé tactile.
- Application accessible depuis la barre des tâches Windows.
- Possibilité de lancer automatiquement l'application au démarrage de Windows.

## Fonctionnalités de la phase 2

- **Remap** de chaque touche vers une autre touche de manette, une touche clavier, un clic souris, ou désactivée.
- **Manette virtuelle** vue par les jeux : Xbox 360 (compatible avec presque tous les jeux PC) ou DualShock 4.
- **Vibrations** des jeux renvoyées vers la vraie manette.
- **Zones mortes** par stick (intérieure, extérieure, anti-zone morte, zone ronde ou en croix) et **courbe de réponse**.
- **Calibration du drift** : 2,5 s de mesure stick lâché, recentrage automatique et zone morte juste suffisante.
- Visualisation en direct : position brute de la manette et position envoyée aux jeux.
- Zones mortes des **gâchettes**, inversion des sticks et de l'axe vertical.
- **Profils par jeu** : le profil s'active tout seul quand le jeu associé est au premier plan.
- Option pour **cacher la vraie manette** aux jeux (HidHide) et éviter les doubles commandes.

## Fonctionnalités de la phase 3

Deux actions automatiques, intégrées directement dans Driftless (code natif, aucun langage de script) et réglables par profil dans l'onglet **Scripts** :

| Action | Ce qu'elle fait |
|---|---|
| **Anti-inactivité** | Dès que tu ne touches plus à rien pendant quelques secondes (5 s par défaut), fait tourner un stick en continu, sans pause, pour ne pas être exclu pour inactivité. S'arrête dès que tu reprends la manette. Stick gauche, droit ou les deux ; amplitude et vitesse réglables. |
| **Auto-clic** | Clique sur une touche à intervalle régulier (toutes les 0,25 s par défaut), tant que tu la maintiens ou en continu après un appui. La touche se choisit dans la liste ou en appuyant directement dessus sur la manette. |

- Chaque action peut avoir un raccourci clavier global (ex. Ctrl + Alt + T) pour l'activer ou la couper en plein jeu, même quand Driftless est en arrière-plan.
- Les touches sont affichées avec leurs symboles (✕ ○ □ △, flèches) plutôt qu'avec des mots.

- Les actions passent par la manette virtuelle : les activer active aussi le remap.
- Le bloc **« Prêt à fonctionner ? »** vérifie la manette, le remap, et signale si la vraie manette est encore visible
  (dans ce cas, selon le jeu, il peut l'écouter et ignorer les actions : un clic suffit pour la cacher).
- Sur la manette à l'écran, ce que les actions envoient au jeu apparaît en orange.
- Le bouton **« Vérifier que ça marche »** crée une manette virtuelle temporaire et lit ce que Windows transmet
  réellement aux jeux (XInput). Même test en ligne de commande : `Driftless.exe --selftest rapport.txt`.
- Les erreurs éventuelles sont écrites dans `%APPDATA%\Driftless\driftless.log`.

> La version précédente utilisait des scripts Lua ; ils ont été remplacés par ces actions natives, plus simples et plus fiables.
> Les réglages des anciens scripts sont repris automatiquement.

Attention : certains jeux en ligne interdisent ce genre d'automatisation. Il appartient à chacun de vérifier leurs règles.

## Fonctionnalités de la phase 4

- **Synchro musicale** (effet *Musique*) : la lightbar suit le son du PC, quel que soit le logiciel (musique, jeu, vidéo).
  Trois modes : *Volume* (la luminosité suit le volume), *Basses / aigus* (basses dans la première couleur, aigus dans la deuxième)
  et *Rythme* (nouvelle couleur à chaque battement). Le curseur *Sensibilité* règle la réaction ; le gain est automatique.
- **Mode Ambilight** : la lightbar prend la couleur dominante de l'écran principal, avec une *Réactivité* réglable.
  Les jeux en plein écran exclusif peuvent apparaître noirs : le mode « plein écran fenêtré » fonctionne.
- Le son et l'écran ne sont lus que lorsqu'un profil utilisé a l'un de ces effets (moins de 1 % de processeur).
- **Mises à jour automatiques** : Driftless vérifie au démarrage puis toutes les 6 h s'il existe une nouvelle version
  sur GitHub, la télécharge en arrière-plan (taille et empreinte SHA-256 vérifiées) et l'installe d'un clic
  (*Réglages → Mises à jour*, ou la notification). Les réglages sont conservés. La vérification automatique peut être coupée.
- **Interface en anglais** : *Réglages → Langue* (Système, Français, English). « Système » suit la langue de Windows.
  La zone de notification et les messages suivent aussi la langue choisie.

## Roadmap

Voici les prochaines étapes que je prévois pour le projet.

| Phase | Objectif | État |
|---|---|---|
| 1 | Gestion de la lumière, profils, DualShock 4, DualSense et barre des tâches | Terminé |
| 2 | Remapping des touches, zones mortes, calibration du drift et profils par jeu | Terminé |
| 3 | Actions automatiques : anti-inactivité et auto-clic | Terminé |
| 4 | Synchronisation musicale, mode Ambilight, mises à jour automatiques et traduction anglaise | Terminé |
| 5 | Autres manettes : 8BitDo, Xbox et autres modèles compatibles | À venir |

## Installation et compilation

Pour compiler le projet, il faut avoir installé :

- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org)
- Le runtime WebView2 (normalement déjà présent sur Windows 11).

Pour utiliser le remap (pas pour compiler) :

- le pilote [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) (manette virtuelle) ;
- en option, [HidHide](https://github.com/nefarius/HidHide/releases) pour cacher la vraie manette aux jeux.
  Driftless s'y ajoute comme application autorisée et ne cache que ses propres manettes ; Windows peut demander une autorisation.

Depuis le dossier du projet, lancer PowerShell :

```powershell
.\build.ps1
```

Cela permet de générer `dist\Driftless.exe`, une version autonome de l'application.

Pour lancer directement la version de développement :

```powershell
.\build.ps1 -Run
```

Il est également possible de travailler uniquement sur l'interface depuis un navigateur :

```powershell
cd ui
npm run watch
```

Il faut ensuite servir le contenu de `src/Driftless/wwwroot` (ajouter `?lang=en` à l'adresse pour l'interface en anglais).

## Publier une nouvelle version

Les mises à jour automatiques lisent la dernière *release* GitHub du dépôt :

1. Changer `<Version>` dans `src/Driftless/Driftless.csproj` (ex. `0.4.1`).
2. Lancer `.\build.ps1`.
3. Créer une release GitHub avec le tag `v0.4.1` et y joindre le fichier `dist\Driftless.exe` (le nom doit rester `Driftless.exe`).

Les versions déjà installées la proposeront dans les 6 heures (ou tout de suite avec *Rechercher maintenant*).
Pour tester sans GitHub, la variable d'environnement `DRIFTLESS_UPDATE_FEED` peut pointer vers un autre fichier JSON au même format.

## Traduction

Le français est la langue source. Les textes de l'interface sont traduits dans `ui/src/i18n-en.js`
(texte français → texte anglais) ; ceux du cœur C# s'écrivent directement dans les deux langues avec `Lang.T("…", "…")`.

## Organisation du projet

Voici comment le projet est organisé actuellement :

```text
src/Driftless/
    Core/               Gestion des manettes, HID, éclairage, son, écran, mises à jour et paramètres
    TrayApp.cs          Gestion de l'icône et de l'application en arrière-plan
    MainForm.cs         Fenêtre principale et communication avec l'interface

ui/                     Interface HTML et visuels SVG des manettes
tools/make_icon.py      Génération de l'icône de l'application
```

L'application utilise **.NET 8, WinForms et WebView2** pour la partie Windows, avec une interface HTML intégrée.

Les paramètres de l'utilisateur sont enregistrés ici :

```text
%APPDATA%\Driftless\settings.json
```

## Crédits

Quelques ressources utilisées dans le projet :

- [Gamepad Asset Pack](https://github.com/AL2009man/Gamepad-Asset-Pack) par AL2009man (MIT).
- [Lucide](https://lucide.dev) pour les icônes (ISC).
- [HidSharp](https://www.zer7.com/software/hidsharp) pour la communication avec les périphériques HID (Apache 2.0).
- [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) pour la manette virtuelle (MIT).
- [NAudio](https://github.com/naudio/NAudio) pour la capture du son (MIT).

Les licences sont conservées dans le projet.

L'ancienne interface 3D est également conservée dans `archive/3d/`, avec ses propres crédits dans le README correspondant.
