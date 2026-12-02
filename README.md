# Driftless

Driftless est une application Windows que j'ai développée pour personnaliser et gérer ses manettes directement depuis son PC.

L'idée est simple : pouvoir configurer sa manette comme on le souhaite, sans devoir passer par plusieurs logiciels différents.

Couleur de la lumière, remapping des touches, réglage des sticks, profils par jeu, automatisations… tout est regroupé dans une seule application.

**Manettes prises en charge :** PlayStation, Xbox, Nintendo Switch Pro et 8BitDo, en USB et Bluetooth selon le modèle.

> Projet indépendant, non affilié à Sony, Microsoft, Nintendo ou 8BitDo. Les marques citées restent la propriété de leurs détenteurs respectifs.

---

## Aperçu

\<<img width="1919" height="1027" alt="image" src="https://github.com/user-attachments/assets/676c3837-a874-4cbd-9292-f791489a72eb" />
>



## Fonctionnalités

### Personnalisation de la lumière

- Couleur de la lightbar et 10 effets différents.
- Effets respiration, arc-en-ciel, battement, batterie, flamme, gyrophare et dégradé.
- Mode musique : la lumière réagit au son du PC.
- Mode Ambilight : la lumière reprend les couleurs dominantes de l'écran.
- Gestion de la LED joueur sur DualSense.
- Alerte de batterie faible.

### Touches et sticks

- Remapping des touches vers une autre touche de manette, le clavier ou la souris.
- Possibilité de désactiver certaines touches.
- Gestion des palettes L4 / R4 sur les manettes compatibles.
- Manette virtuelle Xbox 360 ou DualShock 4 pour les jeux.
- Réglage des zones mortes des sticks et des gâchettes.
- Courbes de réponse personnalisables.
- Calibration automatique du drift.
- Retour des vibrations des jeux vers la manette physique.

\<!-- SCREENSHOT 4 : Capture des réglages des sticks et zones mortes -->



### Profils

- Plusieurs profils personnalisables.
- Un profil différent pour chaque manette.
- Association de profils à des jeux.
- Activation automatique du profil lorsque le jeu est au premier plan.

### Actions automatiques

- **Anti-AFK :** simule un mouvement de stick lorsque la manette reste inactive.
- **Auto-clic :** répète une action à intervalle régulier.
- Raccourcis clavier globaux pour contrôler les actions.

Attention : certaines automatisations peuvent être interdites par les règles de certains jeux en ligne. Pense à vérifier les conditions d'utilisation des jeux concernés.

### L'application

- Interface disponible en français et en anglais.
- Thème clair, sombre ou synchronisé avec Windows.
- Arrière-plan personnalisable.
- Animations et transitions.
- Mises à jour automatiques depuis GitHub.
- Icône dans la zone de notification.
- Lancement automatique avec Windows.
- Discord Rich Presence pour afficher le jeu, la manette et le profil utilisés.

## Manettes compatibles

| Manette                                                       | Connexion                       | Fonctionnalités supplémentaires                         |
| ------------------------------------------------------------- | ------------------------------- | ------------------------------------------------------- |
| DualSense / DualSense Edge                                    | USB, Bluetooth                  | Lumière, LED joueur, vibrations, batterie, pavé tactile |
| DualShock 4                                                   | USB, Bluetooth, adaptateur Sony | Lumière, vibrations, batterie, pavé tactile             |
| Xbox Series / One / Elite / 360                               | USB, Bluetooth, sans fil        | Vibrations, batterie                                    |
| 8BitDo en mode X, PowerA, Logitech et autres compatibles Xbox | USB, sans fil                   | Vibrations                                              |
| 8BitDo Ultimate 2C filaire (mode D-input B)                   | USB                             | Palettes L4 / R4                                        |
| Nintendo Switch Pro et 8BitDo en mode Switch                  | USB, Bluetooth                  | Batterie (expérimental)                                 |

Les fonctionnalités disponibles dépendent du modèle et du mode de connexion.

Driftless utilise les vrais dessins et les noms de touches de chaque famille de manettes.

\<!-- SCREENSHOT 5 : Montrer plusieurs manettes reconnues dans Driftless -->



## Installation

1. Télécharger la dernière version depuis [GitHub Releases](https://github.com/xawl667/Driftless/releases).
2. Lancer `Driftless-Setup-0.4.0.exe`.
3. Suivre les étapes de l'installation.

L'installation se fait pour l'utilisateur courant, sans demander de droits administrateur.

Au premier lancement, Driftless vérifie les composants nécessaires :

| Composant            | Utilité                                                        |
| -------------------- | -------------------------------------------------------------- |
| ViGEmBus             | Nécessaire pour créer une manette virtuelle                    |
| HidHide              | Recommandé pour éviter que les jeux détectent deux manettes    |
| WebView2             | Affichage de l'interface                                       |
| Logiciels en conflit | Détection de DS4Windows, DSX et reWASD lorsqu'ils sont ouverts |

L'application propose d'installer les composants manquants. Les pilotes sont récupérés depuis leurs sources officielles et leur signature Windows est vérifiée.

## La suite

Driftless est encore en développement. Plusieurs idées sont prévues pour la suite :

- Overlay pour les streamers.
- Gestion des gâchettes adaptatives de la DualSense.
- Visée au gyroscope.
- Outils de test et d'analyse de l'usure des sticks.

Tu peux retrouver les évolutions prévues dans la [roadmap](ROADMAP.md).

Un bug, une suggestion ou une idée ? Tu peux ouvrir une [issue](https://github.com/xawl667/Driftless/issues).

## Développement

Driftless utilise principalement :

- C# / .NET 8 pour le cœur de l'application.
- WinForms et WebView2 pour la partie Windows.
- HTML, CSS et JavaScript pour l'interface.
- Node.js pour le développement de l'interface.
- Inno Setup pour l'installateur.

### Compiler le projet

Prérequis :

- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org)
- [Inno Setup 6.7+](https://jrsoftware.org/isinfo.php) (facultatif).

Depuis le dossier du projet :

```powershell
.\build.ps1
```

Pour lancer la version de développement :

```powershell
.\build.ps1 -Run
```

Le résultat est disponible dans le dossier `dist/`.

### Organisation

```text
src/Driftless/     Cœur de l'application Windows
ui/                Interface utilisateur
installer/         Scripts de l'installateur
tools/             Outils de génération
docs/              Documentation et captures
```

Les réglages et les journaux sont enregistrés localement dans `%APPDATA%\Driftless\`.

## Crédits

Driftless utilise plusieurs projets et ressources open source :

- [Gamepad Asset Pack](https://github.com/AL2009man/Gamepad-Asset-Pack) — dessins des manettes (MIT).
- [Lucide](https://lucide.dev) — icônes (ISC).
- [HidSharp](https://www.zer7.com/software/hidsharp) — communication HID (Apache 2.0).
- [Nefarius.ViGEm.Client](https://github.com/nefarius/ViGEm.NET) — manette virtuelle (MIT).
- [ViGEmBus](https://github.com/nefarius/ViGEmBus) et [HidHide](https://github.com/nefarius/HidHide) — composants Nefarius.
- [NAudio](https://github.com/naudio/NAudio) — capture audio (MIT).
- [Inno Setup](https://jrsoftware.org/isinfo.php) — création de l'installateur.

Les licences des dépendances sont conservées dans le projet.

---

Projet indépendant développé par moi, avec l'aide d'outils d'IA sur certaines parties.
