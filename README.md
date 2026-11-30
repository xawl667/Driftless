# Driftless

Driftless est un projet que je développe pour avoir une application Windows qui permet de personnaliser ses manettes PlayStation directement depuis son PC.

L'idée est de pouvoir gérer facilement la lumière de sa manette, créer différents profils et ajouter progressivement d'autres fonctionnalités comme le remapping des touches, la gestion des zones mortes et les scripts Lua.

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

## Roadmap

Voici les prochaines étapes que je prévois pour le projet.

| Phase | Objectif | État |
|---|---|---|
| 1 | Gestion de la lumière, profils, DualShock 4, DualSense et barre des tâches | Terminé |
| 2 | Remapping des touches, zones mortes, calibration du drift et profils par jeu | Terminé |
| 3 | Intégration de scripts Lua avec un environnement sécurisé | À venir |
| 4 | Synchronisation musicale, mode Ambilight, raccourcis globaux, mises à jour automatiques et traduction anglaise | À venir |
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

Il faut ensuite servir le contenu de `src/Driftless/wwwroot`.

## Organisation du projet

Voici comment le projet est organisé actuellement :

```text
src/Driftless/
    Core/               Gestion des manettes, HID, éclairage et paramètres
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

## Scripts et utilisation

Les scripts Lua prévus pour la phase 3 pourront être créés et partagés par les utilisateurs.

L'objectif est de garder un environnement isolé pour ces scripts, sans accès direct aux fichiers ou au système.

Attention : certains jeux en ligne interdisent les macros ou l'utilisation de manettes virtuelles. Il appartient à chaque utilisateur de vérifier les règles des jeux auxquels il joue.

## Crédits

Quelques ressources utilisées dans le projet :

- [Gamepad Asset Pack](https://github.com/AL2009man/Gamepad-Asset-Pack) par AL2009man (MIT).
- [Lucide](https://lucide.dev) pour les icônes (ISC).
- [HidSharp](https://www.zer7.com/software/hidsharp) pour la communication avec les périphériques HID (Apache 2.0).
- [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) pour la manette virtuelle (MIT).

Les licences sont conservées dans le projet.

L'ancienne interface 3D est également conservée dans `archive/3d/`, avec ses propres crédits dans le README correspondant.
