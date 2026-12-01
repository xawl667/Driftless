# Driftless

Driftless est une application Windows que j'ai développée pour personnaliser ses manettes directement depuis son PC : la lumière, les touches, les sticks, et quelques actions automatiques pour les jeux.

Elle prend en charge les manettes **PlayStation** (DualShock 4, DualSense), **Xbox**, **Switch Pro** et **8BitDo**, en USB comme en Bluetooth.

> Projet indépendant, non affilié à Sony, Microsoft, Nintendo ni 8BitDo.
> « PlayStation », « DualShock » et « DualSense » sont des marques de Sony ; « Xbox » de Microsoft ;
> « Nintendo Switch » de Nintendo ; « 8BitDo » de 8BitDo.

## Installation

1. Télécharger `Driftless-Setup-x.y.z.exe` depuis la page [Releases](https://github.com/xawl667/Driftless/releases).
2. Lancer l'installateur : il s'installe pour l'utilisateur courant (aucun droit administrateur), crée un raccourci sur le Bureau et dans le menu Démarrer, et se désinstalle depuis **Paramètres → Applications**.
3. Au premier lancement, Driftless vérifie que le PC a tout ce qu'il faut et propose d'installer ce qui manque en un clic :

| Élément | Rôle |
|---|---|
| **ViGEmBus** (requis) | Manette virtuelle : sans lui, le remap, les zones mortes et les actions n'arrivent pas aux jeux. |
| **HidHide** (recommandé) | Cache la vraie manette aux jeux pour qu'ils n'en voient pas deux. |
| WebView2 | L'affichage de l'interface (déjà présent sur Windows 11). |
| Logiciels en conflit | Signale DS4Windows, DSX ou reWASD s'ils sont ouverts (ils bloquent les manettes). |

Les pilotes sont téléchargés depuis leurs publications officielles (github.com/nefarius) et leur signature Windows est vérifiée avant installation. Cet écran se rouvre depuis **Réglages → Installation**.

## Manettes compatibles

| Manette | Connexion | En plus du remap, des zones mortes et des actions |
|---|---|---|
| DualSense (et DualSense Edge) | USB, Bluetooth | Lumière, LED joueur, vibrations, batterie, pavé tactile |
| DualShock 4 (v1, v2, adaptateur sans fil Sony) | USB, Bluetooth, sans fil | Lumière, vibrations, batterie, pavé tactile |
| Manettes Xbox (Series X\|S, One, Elite, 360) | USB, Bluetooth, sans fil | Vibrations, batterie |
| Manettes compatibles Xbox (8BitDo en mode X, PowerA, Logitech…) | USB, sans fil | Vibrations |
| 8BitDo Ultimate 2C filaire, mode D-input (B) | USB | Palettes L4 / R4 |
| Manette Switch Pro (et 8BitDo en mode Switch) | USB, Bluetooth | Batterie — *expérimental* |

Chaque manette s'affiche avec son vrai dessin et ses vrais noms de touches (✕ ○ □ △, A B X Y, B A Y X chez Nintendo). La liste complète est aussi dans **Réglages → Manettes compatibles**.

## Fonctionnalités

### Lumière
- Couleur de la lightbar, 10 effets : fixe, respiration, arc-en-ciel, battement, batterie, flamme, gyrophare, dégradé, **musique** et **Ambilight**.
- **Musique** : la lumière suit le son du PC (volume, basses / aigus ou rythme), quel que soit le logiciel.
- **Ambilight** : la lumière prend la couleur dominante de l'écran.
- LED joueur sur DualSense, alerte de batterie faible, luminosité égale entre les couleurs.

### Touches et sticks
- **Remap** de chaque touche vers une autre touche de manette, une touche clavier, un clic souris, ou désactivée (y compris les palettes L4 / R4 des 8BitDo).
- **Manette virtuelle** vue par les jeux : Xbox 360 (reconnue par presque tous les jeux) ou DualShock 4.
- **Zones mortes** par stick (intérieure, extérieure, anti-zone morte, ronde ou en croix), **courbe de réponse**, zones des gâchettes.
- **Calibration du drift** : 2,5 s de mesure stick lâché, recentrage automatique et zone morte juste suffisante.
- Vibrations des jeux renvoyées vers la vraie manette.

### Profils
- Plusieurs profils, un profil différent par manette.
- **Profils par jeu** : le profil s'active tout seul quand le jeu associé est au premier plan.

### Actions automatiques
| Action | Ce qu'elle fait |
|---|---|
| **Anti-inactivité** | Dès que tu ne touches plus à rien, fait tourner un stick pour ne pas être exclu ; s'arrête dès que tu reprends la manette. |
| **Auto-clic** | Clique sur une touche à intervalle régulier, tant que tu la maintiens ou en continu après un appui. |

Chaque action peut avoir un raccourci clavier global. Le bloc « Prêt à fonctionner ? » et le bouton « Vérifier que ça marche » contrôlent ce que les jeux reçoivent vraiment.

Attention : certains jeux en ligne interdisent ce genre d'automatisation. Il appartient à chacun de vérifier leurs règles.

### Application
- Interface en **français** et en **anglais**, thème **clair** ou **sombre** (ou celui de Windows).
- Fond de scène uni, image personnalisée ou fond d'écran du PC.
- Animation de lancement, fondus entre les écrans ; *Réglages → Réduire les animations* pour les couper.
- **Mises à jour automatiques** depuis GitHub (taille et empreinte SHA-256 vérifiées), installées d'un clic.
- Icône dans la zone de notification, lancement avec Windows.

## Roadmap

| Phase | Objectif | État |
|---|---|---|
| 1 | Lumière, profils, DualShock 4, DualSense et barre des tâches | Terminé |
| 2 | Remap des touches, zones mortes, calibration du drift et profils par jeu | Terminé |
| 3 | Actions automatiques : anti-inactivité et auto-clic | Terminé |
| 4 | Synchronisation musicale, Ambilight, mises à jour automatiques et anglais | Terminé |
| 5 | Xbox, 8BitDo, Switch Pro et nouvelle interface | Terminé |
| 6 | Vérification au premier lancement, installateur, dessins officiels Xbox / Switch, animation de lancement | Terminé |

## Compiler le projet

Il faut :

- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org)
- [Inno Setup 6.7+](https://jrsoftware.org/isinfo.php) pour l'installateur (facultatif : `winget install JRSoftware.InnoSetup`)

Depuis le dossier du projet :

```powershell
.\build.ps1
```

| Fichier produit | Contenu |
|---|---|
| `dist\Driftless.exe` | L'application autonome (un seul fichier) |
| `dist\Driftless-Setup-x.y.z.exe` | L'installateur, si Inno Setup est présent (`-NoSetup` pour s'en passer) |

Autres commandes utiles :

```powershell
.\build.ps1 -Run                          # lance la version de développement
.\dist\Driftless.exe --selftest rapport.txt   # vérifie la manette virtuelle sans interface
.\dist\Driftless.exe --quit               # ferme proprement l'instance ouverte (utilisé par l'installateur)
```

Pour travailler uniquement sur l'interface depuis un navigateur : `cd ui`, `npm run watch`, puis servir `src/Driftless/wwwroot`.
Un faux cœur remplace alors l'application ; quelques paramètres d'adresse permettent de voir chaque écran :
`?pad=dualsense|ds4|xbox|xbox360|switchpro|8bitdo`, `?tab=keys`, `?theme=light`, `?lang=en`, `?setup=missing`, `?press=cross,l2`.

Les erreurs éventuelles sont écrites dans `%APPDATA%\Driftless\driftless.log`, les réglages dans `%APPDATA%\Driftless\settings.json`.

## Publier une nouvelle version

1. Changer `<Version>` dans `src/Driftless/Driftless.csproj` (ex. `0.5.0`).
2. Lancer `.\build.ps1`.
3. Créer une release GitHub avec le tag `v0.5.0` et y joindre :
   - `dist\Driftless-Setup-0.5.0.exe` pour les nouvelles installations ;
   - `dist\Driftless.exe` pour la mise à jour automatique (le nom doit rester `Driftless.exe`).

Les versions installées la proposent dans les 6 heures (ou tout de suite avec *Rechercher maintenant*).
Pour tester sans GitHub, la variable d'environnement `DRIFTLESS_UPDATE_FEED` peut pointer vers un autre fichier JSON au même format.

L'installateur n'est pas signé : Windows affiche « Éditeur inconnu » tant qu'aucun certificat de signature de code n'est utilisé.

## Traduction

Le français est la langue source. Les textes de l'interface sont traduits dans `ui/src/i18n-en.js`
(texte français → texte anglais) ; ceux du cœur C# s'écrivent directement dans les deux langues avec `Lang.T("…", "…")`.

## Organisation du projet

```text
src/Driftless/
    Core/               Manettes (HID, XInput), remap, éclairage, son, écran, vérification du PC, mises à jour, réglages
    TrayApp.cs          Icône de notification et application en arrière-plan
    MainForm.cs         Fenêtre principale et communication avec l'interface

ui/
    public/             Page, styles et dessins SVG des manettes
    src/                Interface (manette à l'écran, remap, actions, écran de vérification, traductions)

installer/              Script Inno Setup et images de l'assistant d'installation
tools/make_icon.py      Génération de l'icône de l'application
```

L'application utilise **.NET 8, WinForms et WebView2** pour la partie Windows, avec une interface HTML intégrée.

## Développé avec

Driftless a été conçu et développé avec l'aide de moi même et mes deux assistants IA : **Claude, avec le modèle Opus 5.5** (Anthropic), et **ChatGPT, avec le modèle GPT 6 Astra** (OpenAI).

## Crédits

- [Gamepad Asset Pack](https://github.com/AL2009man/Gamepad-Asset-Pack) par AL2009man (MIT) : dessins DualShock 4, DualSense, Xbox Series, Xbox 360 et Switch Pro.
- [Lucide](https://lucide.dev) pour les icônes (ISC).
- [HidSharp](https://www.zer7.com/software/hidsharp) pour la communication avec les périphériques HID (Apache 2.0).
- [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) pour la manette virtuelle (MIT), [ViGEmBus](https://github.com/nefarius/ViGEmBus) et [HidHide](https://github.com/nefarius/HidHide) par Nefarius.
- [NAudio](https://github.com/naudio/NAudio) pour la capture du son (MIT).
- [Inno Setup](https://jrsoftware.org/isinfo.php) pour l'installateur.

Les licences sont conservées dans le projet.

L'ancienne interface 3D est conservée dans `archive/3d/`, avec ses propres crédits dans le README correspondant.
