<p align="center">
  <img src="Assets/GameDock-256.png" width="128" alt="GameDock icon">
</p>

<h1 align="center">GameDock</h1>

<p align="center">
  A macOS-style dock for Windows, built for games.<br>
  It finds the games you installed with Steam, Epic Games, GOG, Xbox, EA, Ubisoft, Battle.net, Rockstar, Amazon and Hydra, and launches them with one click.
</p>

<p align="center">
  <a href="https://github.com/fabioferrero90/GameDock/releases/latest"><b>⬇ Download the latest version</b></a>
  &nbsp;·&nbsp; Windows 10/11 (64-bit) &nbsp;·&nbsp; <a href="CHANGELOG.md">Changelog</a>
</p>

---

## Contents

- [Features](#features)
- [Installation](#installation)
- [First run](#first-run)
- [How to use it](#how-to-use-it)
- [Controller and keyboard](#controller-and-keyboard)
- [Installed game scan](#installed-game-scan)
- [Uninstalling games](#uninstalling-games)
- [Icons](#icons)
- [Settings](#settings)
- [Updates](#updates)
- [Where data is stored](#where-data-is-stored)
- [Uninstalling GameDock](#uninstalling-gamedock)
- [FAQ](#faq)
- [Building from source](#building-from-source)
- [Project structure](#project-structure)

## Features

- **macOS-style dock** with a translucent shelf, icon magnification on hover, a bounce on launch and name labels.
- **Any screen edge**: bottom, top, left or right. Move it by dragging.
- **Drag and drop** games, apps, shortcuts, folders, files and browser links. They keep their original icons, up to 256 px.
- **Dividers** and **folders** to organize icons. A folder shows its first four icons and opens as a stack when clicked.
- **Running games**: a dot under the icon marks games that are open. Clicking the icon brings the game's window back instead of starting it again.
- **Playtime**: GameDock tracks how long you play each game and when you last played it, and can sort the dock by last played.
- **Store alerts**: an orange badge marks pending updates or unfinished installs on Steam and Epic.
- **Controller and keyboard**: bring up the dock with an Xbox or PlayStation controller, or with **Ctrl+Alt+G**, and type to search.
- **Auto-hide**: the dock slides off screen when you don't need it, and an indicator on the edge shows where to call it back.
- **Hides with fullscreen apps** (games, videos, browsers in F11). Maximized windows don't hide it.
- **Installed game scan** for Steam, Epic Games, GOG, Xbox (Game Pass / Microsoft Store), EA app, Ubisoft Connect, Battle.net, Rockstar Games Launcher, Amazon Games and Hydra Launcher. Games launch through their own launcher.
- **High-quality icons from Steam**: low-resolution icons are replaced with the game's official icon or cover art.
- **Game preview**: hold the mouse over a game for a second and a panel rises from the screen edge with artwork, cover, developer, year, genres, Metacritic score, description and your playtime. Data comes from the game's store: Steam, the Microsoft Store (Xbox games), the Epic Games Store and, as a last resort, Wikipedia.
- **Uninstall from the dock** with the store's own tool, the game's uninstaller or, when there is none, by moving the game folder to the Recycle Bin.
- **Multiple monitors**: choose which screen shows the dock, or drag it to another screen.
- **Scrolling**: when the icons don't fit the screen edge, scroll them with the mouse wheel.
- **Appearance**: dock color (including a light theme), transparency and accent color.
- **English and Italian**, selectable in the setup wizard and from the menu.
- **Rename** any item and **change its icon**.
- **Automatic updates**: a daily check, a download verified with SHA-256, a one-click install, and a *What's new* window after each update.
- **Auto-add new games** (optional): a game appears in the dock as soon as you install it.
- **Setup wizard** on first run and **start with Windows**.
- No account, no telemetry. The internet is only used to download icons and game information from the stores' public catalogs and to check for updates.

## Installation

1. Download **`GameDock-Setup-x.y.z.exe`** from the [releases page](https://github.com/fabioferrero90/GameDock/releases/latest).
2. Run it and follow the steps. No administrator rights are needed: GameDock installs for your user only, in `%LocalAppData%\Programs\GameDock`.
3. At the end GameDock starts and opens the [setup wizard](#first-run).

> **Windows SmartScreen** may show "Windows protected your PC" because the installer isn't digitally signed. Click **More info → Run anyway**. You can check the file against `SHA256SUMS.txt`, which is attached to every release.

**Portable version:** download `GameDock-x.y.z-portable.zip`, extract `GameDock.exe` anywhere and run it. No installation required.

The executable includes the .NET runtime, so nothing else needs to be installed.

## First run

A short setup wizard opens the first time:

| | |
|---|---|
| ![Welcome](docs/images/onboarding-welcome.png) | ![Position](docs/images/onboarding-position.png) |
| ![Behavior](docs/images/onboarding-behaviour.png) | ![Tips](docs/images/onboarding-tips.png) |

1. **Language**, **position** and **size** of the dock, and the screen to show it on.
2. **Games**: scan installed games and choose which ones to add, and optionally add new games automatically.
3. **Behavior**: auto-hide, hide with fullscreen apps, magnification, game preview, start with Windows.
4. **Tips** to get started.

You can skip it at any time and the default settings are used. To see it again: right-click the dock → **Setup wizard…**

## How to use it

| Action | How |
|---|---|
| Launch a game or app | Click its icon |
| Switch back to a running game | Click the icon with the dot under it |
| Add an item | Drag it onto the dock (from File Explorer, the Start menu or a browser) |
| Reorder | Drag the icon to its new place |
| Remove | Drag the icon out of the dock, or right-click → **Remove from Dock** |
| Make groups | Right-click an icon → **Add divider on the left/right** (or above/below) |
| Create a folder | Right-click an icon → **Move to folder → New folder**, then drag other icons onto the folder |
| Uninstall a game | Right-click → **Uninstall…** (see [Uninstalling games](#uninstalling-games)) |
| Rename | Right-click → **Rename…** (leave it empty to restore the original name) |
| Change the icon | Right-click → **Icon** |
| See cover art and details | Hold the mouse still over a game for a second |
| Scroll the icons (when there are many) | Mouse wheel over the dock. While dragging an item, it scrolls by itself near the ends |
| Move the dock to another edge | Drag the dock background towards that edge, or right-click → **Screen position** |
| Bring back the hidden dock | Move the mouse to the screen edge, near the glowing indicator |
| Run as administrator | Right-click → **Run as administrator** (executables and shortcuts) |
| Open the item's folder | Right-click → **Show in File Explorer** |

The right-click menu also lets you change the **icon size**, the **appearance**, sort the dock by **last played** and quit GameDock.

## Controller and keyboard

| | Xbox controller | PlayStation controller | Keyboard |
|---|---|---|---|
| Bring up / close the dock | **View + Menu** together | **Create + Options** together | **Ctrl+Alt+G** / **Esc** |
| Pick a game | D-pad or left stick | D-pad or left stick | Arrow keys, or type part of its name |
| Previous / next group | LB / RB | L1 / R1 | Shift+Tab / Tab |
| Open | A | ✕ | Enter |
| Exit, close a folder | B | ○ | Esc |

PlayStation controllers (DualSense, DualSense Edge, DualShock 4) are read directly, over USB or Bluetooth, with no extra software. The controller doesn't open the dock while a fullscreen game is in front. Keyboard search also finds games inside folders. The shortcut can be turned off from the menu.

## Installed game scan

Right-click the dock → **Find installed games…**

| Store | Where games are read from | How they are launched |
|---|---|---|
| **Steam** | `steamapps\appmanifest_*.acf` in every library | `steam://rungameid/<id>` |
| **Epic Games** | Launcher manifests in `ProgramData\Epic` | Epic launcher URI |
| **GOG** | Windows registry (`GOG.com\Games`) | The game's executable (DRM-free) |
| **Xbox / Game Pass** | `XboxGames` folders listed in `.GamingRoot` and `MicrosoftGame.config` | `shell:AppsFolder\<app>` |
| **EA app** | Installed apps registered by the EA installer | The game's executable (through the EA app) |
| **Ubisoft Connect** | Registry (`Ubisoft\Launcher\Installs`) | `uplay://launch/<id>` |
| **Battle.net** | Installed apps registered by the Blizzard uninstaller | `battlenet://<code>` |
| **Rockstar Games Launcher** | Registry (`Rockstar Games`) | The game's executable (through the launcher) |
| **Amazon Games** | Installed apps registered by the Amazon Games uninstaller | `amazon-games://play/<id>` |
| **Hydra Launcher** | Hydra's library (LevelDB database, read-only) | `hydralauncher://run?...` |

- Games already in the dock are recognized, even if you added them by dragging the executable or a shortcut.
- A game found both in Hydra and in another store is listed once, under the original store.
- Components that aren't games (Proton, Steamworks Redistributables, DSX, Wallpaper Engine…) are left out.
- The **Separate stores with dividers** option groups the games automatically.
- If you dragged the executable of a Steam or Epic game onto the dock, GameDock still launches it through its store, as some games (such as GTA V) require.

Launching through the store keeps playtime, achievements, cloud saves and updates working.

## Uninstalling games

Right-click a game → **Uninstall…**. GameDock asks for confirmation and explains what will happen:

| Game | What happens |
|---|---|
| Steam | Steam's uninstall dialog opens |
| Epic Games | The Epic library opens: choose **⋯ → Uninstall** on the game |
| Xbox / Game Pass | The game's page in Windows Settings opens, with the Uninstall button |
| GOG, Hydra, EA, Ubisoft, other programs | The uninstaller registered in Windows (or the one in the game folder) starts |
| Games without an uninstaller | The game folder is moved to the Recycle Bin, and the confirmation shows the folder first. Generic folders (Program Files, Games, Documents…) are never offered |

GameDock never offers to uninstall a launcher (Steam, Epic, Hydra…) in place of a game. Once the game is gone, its icon disappears from the dock by itself. If you reinstall it later, auto-add can bring it back.

## Icons

GameDock uses each file's original icon, up to 256 px. When a game only has a small icon, it can get a better one from Steam:

- **Automatically** when you add games from the scan (already shown in the scan window).
- From right-click on the dock → **Improve low-resolution icons**, for every item.
- For a single item, from right-click → **Icon**:
  - **Official icon from Steam**
  - **Cover from Steam** (cropped to a square)
  - **Choose image…** (PNG, JPG, ICO or an executable)
  - **Restore original icon**

The game is matched on Steam through its launch command, its Steam library, Hydra's shortcuts or a name search (exact matches first). Downloaded images are kept in `Documents\GameDock\Icons` and work offline.

## Settings

All of them are in the dock's right-click menu:

| Setting | Default | Description |
|---|---|---|
| Screen position | Bottom | Edge the dock sits on |
| Display | Primary | Monitor that shows the dock (only with more than one monitor) |
| Icon size | Medium | 40, 52, 64 or 80 px |
| Appearance | Graphite, normal, white | Dock color, transparency, indicator and dot color |
| Magnify on hover | On | Icons under the mouse grow |
| Auto-hide | On | The dock slides off screen when you don't use it |
| Hide with fullscreen apps | On | Disappears during fullscreen games and videos |
| Start with Windows | On | Starts when you sign in to Windows |
| Ctrl+Alt+G shortcut | On | Brings up the dock with search |
| Game preview on hover | On | Cover art and details after a second over a game |
| Automatically add new games | Off | Checks every 30 minutes for newly installed games and adds them |
| Check for updates automatically | On | Looks for a new GameDock version once a day |
| Lingua / Language | Windows language | English or Italian |

## Updates

GameDock checks the [GitHub releases](https://github.com/fabioferrero90/GameDock/releases) once a day. When a new version is out, it shows what's new and offers:

- **Update now**: downloads the installer, checks that its SHA-256 matches the one published in `SHA256SUMS.txt`, installs it silently and reopens the dock. Your settings are kept.
- **Later**, or **Skip this version**.

After the update, a **What's new** window lists the changes. You can open it again from the menu → **What's new in this version…**. You can also check manually (right-click → **Check for updates…**) or turn the daily check off. The portable version opens the download page instead. All changes are listed in the [changelog](CHANGELOG.md).

## Where data is stored

| Path | Contents |
|---|---|
| `%LocalAppData%\Programs\GameDock` | The program |
| `Documents\GameDock\config.json` | Dock items, settings and playtime (with a `config.json.bak` backup) |
| `Documents\GameDock\Icons` | Icons and covers downloaded from Steam |
| `Documents\GameDock\Cache` | Game preview data and images (refreshed every 14 days) |
| `Documents\GameDock\Links` | `.url` shortcuts created by dragging browser links |
| `Documents\GameDock\gamedock.log` | Log of starts, closes, launched games and errors |

Settings are saved atomically on every change, so a sudden shutdown can't corrupt them. They stay in Documents across updates.

## Uninstalling GameDock

**Windows Settings → Apps → Installed apps → GameDock → Uninstall.**

The uninstaller closes GameDock, removes it from startup and asks whether to delete your settings in `Documents\GameDock` too.

## FAQ

**I can't see the dock.**
It's probably hidden: move the mouse to the screen edge, near the indicator. While a fullscreen app is in front it stays hidden until you switch to another window. If it isn't running at all, start it from the Start menu. The reason for any unexpected close is written to `Documents\GameDock\gamedock.log`.

**A game isn't found by the scan.**
Steam and Epic games must be fully installed in their launcher. Hydra games need an executable set in Hydra's library. You can always drag the executable or a shortcut onto the dock.

**A game's icon looks blurry.**
Right-click the game → **Icon → Official icon from Steam** or **Cover from Steam**.

**My PlayStation controller does nothing.**
Press **Create + Options** together while the desktop or a window (not a fullscreen game) is in front. The controller must be connected to Windows over USB or Bluetooth. Tools that hide the controller from other apps (such as HidHide, used by DS4Windows and DSX) can block GameDock; in that case enable their Xbox emulation, which GameDock also supports.

**A game starts in the wrong language from the dock.**
If GameDock was started by a packaged app (for example from a terminal inside another Store app), Windows may give it a private copy of `%AppData%`, and so the games it launches too. Quit GameDock and start it again from the Start menu.

**Does the dock cover the taskbar?**
No. It sits inside the screen's work area, above the taskbar.

**Does it work with more than one monitor?**
Yes. Right-click → **Display** to choose the monitor, or drag the dock to the other screen. It only hides for fullscreen apps on its own monitor. If the monitor is disconnected, the dock moves back to the primary screen.

## Building from source

Requirements: the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and, for the installer, [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

```powershell
# Build and run
dotnet build -c Release
.\bin\Release\net8.0-windows\GameDock.exe

# Create the release in .\dist (installer, portable zip, SHA256SUMS.txt)
.\build-release.ps1

# Build the release and install/update it on this PC (-NoStart: don't start it afterwards)
.\install.ps1

# Regenerate the app icon in .\Assets
dotnet run --project tools\IconGen -- Assets
```

### Publishing a new version

1. Update `<Version>` in `GameDock.csproj`, add the version to `CHANGELOG.md` (English) and `Assets\Changelog.it.md` (Italian, shown in the app), and write `RELEASE_NOTES.md`.
2. Create and push a tag with the same version:

   ```powershell
   git tag v1.3.0
   git push origin v1.3.0
   ```

GitHub Actions (`.github/workflows/release.yml`) builds the installer, the portable zip and `SHA256SUMS.txt` and publishes the release with `RELEASE_NOTES.md` as its description. Existing installations find it through the update check.

**Code signing (optional):** add two repository secrets, `SIGNING_CERT` (the code signing certificate as a base64-encoded .pfx) and `SIGNING_PASSWORD`. When they are present, the executable and the installer are signed automatically; otherwise the release is unsigned. Locally, set `SIGNING_CERT_PATH` and `SIGNING_PASSWORD` before running `build-release.ps1`.

## Project structure

| File | Role |
|---|---|
| `MainWindow.xaml(.cs)` | The dock: layout, magnification, auto-hide, drag and drop, folders, controller and keyboard, menus |
| `OnboardingWindow.cs` | First-run setup wizard |
| `GamePreviewWindow.cs`, `GameInfo.cs` | Game preview and data from Steam, the Microsoft Store, the Epic Games Store and Wikipedia |
| `GameScanner.cs`, `GameScanDialog.cs` | Game scan for each store and its window |
| `GameLocator.cs` | What's behind an icon: store, executable, install folder, store alerts |
| `RunningGames.cs` | Running games and switching to their windows |
| `GameUninstaller.cs` | Uninstalling games through their store, their uninstaller or the Recycle Bin |
| `Gamepad.cs`, `DualSense.cs` | Xbox (XInput) and PlayStation (HID) controllers |
| `FolderStackWindow.cs` | The stack that opens from a folder |
| `Updater.cs`, `UpdateDialog.cs`, `WhatsNewDialog.cs` | Update check, verified download and install, What's new window |
| `Monitors.cs` | Monitor list and selection |
| `LevelDbReader.cs` | Read-only LevelDB reader (Hydra's library) |
| `OnlineIcons.cs`, `ExeIcons.cs`, `IconHelper.cs` | Icon extraction, resolution check, icons from Steam |
| `Config.cs` | Data model, saving, migration, start with Windows |
| `UiKit.cs`, `Shared.cs`, `Loc.cs` | Shared UI parts, HTTP client, shortcut reading, interface language |
| `RenameDialog.cs`, `PoofEffect.cs`, `LinkShortcuts.cs` | Rename, removal animation, browser links |
| `installer\GameDock.iss` | Installer script (Inno Setup) |
| `tools\IconGen` | App icon generator |

## License

GameDock is released under the [MIT License](LICENSE). Steam, Epic Games, GOG, Xbox, EA, Ubisoft, Battle.net, Rockstar Games, Amazon Games, Hydra and PlayStation are trademarks of their respective owners. GameDock isn't affiliated with any of them.
