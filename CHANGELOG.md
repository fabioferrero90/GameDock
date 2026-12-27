# Changelog

## 1.4.0

### Add games to Steam
- Right-click the dock and choose **Add games to Steam…**. Pick a profile by nickname and account ID, then select the games you want. GameDock skips recognized Steam games and duplicate shortcuts.
- New shortcuts include available icons, covers and banners. GameDock backs up the existing shortcuts file and restarts Steam automatically. Finish games and cloud sync before importing.

### Choose artwork for a game
- Right-click a game and choose **Improve game…**. Search by title or Steam AppID, pick the right edition and preview the images. Apply the cover, the icon or both without changing how the game launches.
- GameDock now finds localized covers and icons at Steam’s newer image addresses.

### Hydra Neo
- GameDock scans the Hydra Neo library and reuses icons from classic Hydra when needed. Classic Hydra remains supported.

## 1.3.0

### New
- **Uninstall games from the dock**: right-click → *Uninstall…*. Steam uses its own uninstaller, Epic and Xbox open the game's page, other games run the uninstaller registered in Windows. Games without an uninstaller can have their folder moved to the Recycle Bin. The icon disappears by itself once the game is gone.
- **Running games**: a dot under the icon shows which games are open, and clicking the icon brings the game's window back instead of starting it again.
- **Playtime**: GameDock tracks how long you play each game and when you last played it. Both show in the game preview, and *Sort by last played* reorders the dock.
- **Controller support**: press View + Menu on an Xbox controller, or Create + Options on a PlayStation controller (DualSense, DualShock 4, USB or Bluetooth), to bring up the dock. Pick a game with the D-pad, switch groups with the bumpers, open it with A / ✕.
- **Keyboard search**: press **Ctrl+Alt+G**, type part of a game's name, and press Enter.
- **Folders**: group icons into a folder that opens as a stack. Drag icons onto a folder to add them.
- **More stores**: the installed game scan now also finds games from the EA app, Ubisoft Connect, Battle.net, Rockstar Games Launcher and Amazon Games.
- **Store alerts**: an orange badge shows games with a pending update or an unfinished install on Steam or Epic.
- **Appearance**: choose the dock color (including a light theme), its transparency and the color of the indicator and running dots.
- **What's new**: this window, shown once after each update.

### Fixes
- Executables of Steam and Epic games that were added by hand now start through their store, so games that require their launcher (such as GTA V) start correctly.
- Game previews use the store the game was installed from, and Steam lookups no longer pick a different edition of the game (for example *Grand Theft Auto V Enhanced*).
- Shortcuts created by Hydra are linked to the real game, never to the Hydra launcher.

## 1.2.0

### New
- **Automatic app updates**: daily check, one-click download with SHA-256 verification, silent install and restart.
- **Auto-add new games** (optional): newly installed games appear in the dock by themselves; games you removed are never re-added.
- **Game preview**: hold the mouse over a game for a second to see artwork and details from Steam, the Microsoft Store, the Epic Games Store or Wikipedia.
- **English interface**, selectable in the setup wizard and from the menu.
- **Multiple monitors**: choose which screen shows the dock.
- **Scrolling**: when the icons don't fit the screen edge, scroll them with the mouse wheel.

### Improvements
- Lighter on resources: adaptive refresh rate, no per-frame shadow rendering, cached preview images.

## 1.0.0

- First release: macOS-style dock on any screen edge, drag and drop with original icons, dividers, auto-hide with edge indicator, hides with fullscreen apps.
- Installed game scan for Steam, Epic Games, GOG, Xbox and Hydra Launcher, high-resolution icons from Steam.
- Setup wizard, start with Windows, installer and portable version.
