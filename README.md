# Driftless

Une app Windows simple et belle pour les manettes **DualShock 4** et **DualSense** :
couleur de la lightbar, effets, profils, et bientÃ´t remap des touches, zones mortes anti-drift et scripts Lua.

> Projet indÃ©pendant, non affiliÃ© Ã  Sony Interactive Entertainment.
> Â« PlayStation Â», Â« DualShock Â» et Â« DualSense Â» sont des marques de Sony.

## FonctionnalitÃ©s (phase 1)

- DualShock 4 et DualSense, en USB et en Bluetooth, plusieurs manettes Ã  la fois
- Couleur libre, 8 effets : fixe, respiration, arc-en-ciel, battement, batterie, flamme, gyrophare, dÃ©gradÃ©
- Profils nommÃ©s, et un profil diffÃ©rent par manette si tu veux
- LED joueur de la DualSense
- Alerte batterie faible (la lightbar clignote en rouge)
- Vue de face faÃ§on Â« input overlay Â» : touches qui s'allument, repÃ¨re des sticks, jauges L2/R2, pavÃ© tactile
- IcÃ´ne prÃ¨s de l'horloge : l'app continue en arriÃ¨re-plan, changement de profil en un clic droit
- Lancement avec Windows (optionnel)

## Feuille de route

| Phase | Contenu | Ã‰tat |
|---|---|---|
| 1 | LumiÃ¨re, profils, DS4 + DualSense, barre des tÃ¢ches | âœ… |
| 2 | Remap des touches, zones mortes et calibration du drift, profil par jeu (manette virtuelle via ViGEmBus + HidHide) | Ã  venir |
| 3 | Scripts Lua (bac Ã  sable, sans accÃ¨s aux fichiers ni au systÃ¨me) | Ã  venir |
| 4 | Synchro musique, mode ambilight, raccourcis globaux, mises Ã  jour auto, anglais | Ã  venir |

## Construire

PrÃ©requis : [.NET 8 SDK](https://dotnet.microsoft.com/download), [Node.js](https://nodejs.org) et le runtime WebView2 (dÃ©jÃ  prÃ©sent sur Windows 11).

```powershell
.\build.ps1          # crÃ©e dist\Driftless.exe (un seul fichier autonome)
.\build.ps1 -Run     # lance la version de dÃ©veloppement
```

Pour travailler l'interface seule dans un navigateur (avec un faux cÅ“ur) : `cd ui; npm run watch`, puis servir `src/Driftless/wwwroot`.

## Structure

```
src/Driftless/        app Windows (.NET 8, WinForms + WebView2)
  Core/               manettes (HID), Ã©clairage, rÃ©glages, dÃ©marrage auto
  TrayApp.cs          icÃ´ne de la barre des tÃ¢ches, cycle de vie
  MainForm.cs         fenÃªtre + pont avec l'interface
ui/                   interface HTML + visuels SVG des manettes (compilÃ©e dans src/Driftless/wwwroot)
tools/make_icon.py    gÃ©nÃ¨re l'icÃ´ne
```

Les rÃ©glages sont dans `%APPDATA%\Driftless\settings.json`.

## Scripts et responsabilitÃ©

Les scripts Lua (phase 3) sont Ã©crits et partagÃ©s par les utilisateurs. Certains jeux en ligne interdisent
les macros ou repÃ¨rent les manettes virtuelles : chacun reste responsable de ce qu'il utilise.

## CrÃ©dits

- Visuels 2D des manettes : [Gamepad Asset Pack](https://github.com/AL2009man/Gamepad-Asset-Pack) par AL2009man,
  licence MIT (texte complet dans `ui/public/pads/LICENSE-Gamepad-Asset-Pack.txt`)
- IcÃ´nes [Lucide](https://lucide.dev) (ISC)
- [HidSharp](https://www.zer7.com/software/hidsharp) (Apache 2.0)
- L'ancienne vue 3D est gardÃ©e dans `archive/3d/` (crÃ©dits des modÃ¨les dans son README)

