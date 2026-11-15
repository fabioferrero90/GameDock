<p align="center">
  <img src="Assets/GameDock-256.png" width="128" alt="Icona di GameDock">
</p>

<h1 align="center">GameDock</h1>

<p align="center">
  Una dock in stile macOS per Windows, pensata per i giochi.<br>
  Trova da sola i giochi installati con Steam, Epic Games, GOG, Xbox, EA, Ubisoft, Battle.net, Rockstar, Amazon e Hydra e li avvia con un clic.
</p>

<p align="center">
  <a href="https://github.com/fabioferrero90/GameDock/releases/latest"><b>⬇ Scarica l'ultima versione</b></a>
  &nbsp;·&nbsp; Windows 10/11 (64 bit) &nbsp;·&nbsp; <a href="#english">English</a>
</p>

---

## Indice

- [Funzionalità](#funzionalità)
- [Installazione](#installazione)
- [Primo avvio](#primo-avvio)
- [Come si usa](#come-si-usa)
- [Ricerca dei giochi installati](#ricerca-dei-giochi-installati)
- [Icone](#icone)
- [Impostazioni](#impostazioni)
- [Dove vengono salvati i dati](#dove-vengono-salvati-i-dati)
- [Disinstallazione](#disinstallazione)
- [Domande frequenti](#domande-frequenti)
- [Compilare dal codice sorgente](#compilare-dal-codice-sorgente)
- [Struttura del progetto](#struttura-del-progetto)

## Funzionalità

- **Dock in stile macOS** con mensola traslucida, ingrandimento delle icone al passaggio del mouse, rimbalzo all'avvio e nome del gioco al passaggio.
- **Su qualsiasi lato dello schermo**: in basso, in alto, a sinistra o a destra. Si sposta trascinandola.
- **Trascina e rilascia**: giochi, programmi, collegamenti, cartelle, file e link dal browser, con la loro icona originale fino a 256 px.
- **Divisori** e **cartelle** per organizzare le icone: una cartella mostra le prime quattro icone e al clic si apre a riquadro.
- **Giochi aperti in evidenza**: un puntino sotto l'icona dei giochi in esecuzione; il clic riporta in primo piano la finestra invece di avviarlo di nuovo.
- **Tempo di gioco**: GameDock conta quanto giochi a ogni titolo e quando l'hai aperto l'ultima volta, e può ordinare la dock per ultima partita.
- **Avvisi dei negozi**: un pallino arancione segnala aggiornamenti in attesa o installazioni incomplete su Steam ed Epic.
- **Controller e tastiera**: View + Menu sul controller o **Ctrl+Alt+G** richiamano la dock; si sceglie con croce o frecce, si cerca scrivendo il nome.
- **Nascondi automaticamente**: la dock esce dallo schermo quando non serve e un indicatore sul bordo mostra dove richiamarla.
- **Si nasconde con le app a schermo intero** (giochi, video, browser in F11). Le finestre semplicemente ingrandite non la nascondono.
- **Ricerca dei giochi installati** su Steam, Epic Games, GOG, Xbox (Game Pass / Microsoft Store), EA app, Ubisoft Connect, Battle.net, Rockstar Games Launcher, Amazon Games e Hydra Launcher, con avvio tramite il launcher originale.
- **Icone di qualità da Steam**: le icone a bassa risoluzione vengono sostituite con l'icona ufficiale o la copertina del gioco.
- **Anteprima del gioco**: tieni il mouse su un gioco per un secondo e dal bordo dello schermo compare una schermata con immagine di sfondo, copertina, sviluppatore, anno, generi, punteggio Metacritic e descrizione. I dati vengono dal catalogo del negozio del gioco: Steam, Microsoft Store (giochi Xbox), Epic Games Store e, come ultima risorsa, Wikipedia.
- **Più monitor**: scegli su quale schermo mostrare la dock, oppure trascinala su un altro schermo.
- **Scorrimento**: se le icone non entrano nel bordo dello schermo, la dock le fa scorrere con la rotella del mouse.
- **Italiano e inglese**, selezionabili nella configurazione guidata e nel menu.
- **Rinomina** e **cambia icona** di ogni elemento; **colore e trasparenza** della dock personalizzabili.
- **Disinstallazione dalla dock** con lo strumento del negozio, il programma di disinstallazione o, se non c'è, spostando la cartella del gioco nel Cestino.
- **Aggiornamenti automatici** dell'app: controllo giornaliero, download verificato con SHA-256 e installazione con un clic.
- **Nuovi giochi aggiunti da soli** (opzionale): appena installi un gioco compare nella dock.
- **Configurazione guidata** al primo avvio e **avvio automatico** con Windows.
- Nessun account, nessuna telemetria. Usa internet solo per scaricare icone e informazioni sui giochi dai cataloghi pubblici dei negozi.

## Installazione

1. Scarica **`GameDock-Setup-x.y.z.exe`** dalla pagina delle [release](https://github.com/fabioferrero90/GameDock/releases/latest).
2. Avvialo e segui la procedura. Non servono permessi di amministratore: GameDock viene installato solo per il tuo utente in `%LocalAppData%\Programs\GameDock`.
3. Alla fine GameDock parte e apre la [configurazione guidata](#primo-avvio).

> **Windows SmartScreen** potrebbe mostrare l'avviso "Windows ha protetto il PC", perché l'installer non è firmato digitalmente. Clicca su **Ulteriori informazioni → Esegui comunque**. Se vuoi, puoi confrontare l'impronta del file con `SHA256SUMS.txt` allegato alla release.

**Versione portatile:** in alternativa scarica `GameDock-x.y.z-portable.zip`, estrai `GameDock.exe` dove preferisci e avvialo. Non richiede installazione.

L'eseguibile include già il runtime .NET, quindi non serve installare altro.

## Primo avvio

Al primo avvio si apre una breve configurazione guidata:

| | |
|---|---|
| ![Benvenuto](docs/images/onboarding-welcome.png) | ![Posizione](docs/images/onboarding-position.png) |
| ![Comportamento](docs/images/onboarding-behaviour.png) | ![Suggerimenti](docs/images/onboarding-tips.png) |

1. **Posizione e dimensione** della dock.
2. **Giochi**: scansione dei giochi installati e scelta di quelli da aggiungere.
3. **Comportamento**: nascondi automaticamente, nascondi con app a schermo intero, ingrandimento, avvio con Windows.
4. **Suggerimenti** per iniziare.

Puoi saltarla in qualsiasi momento: verranno usate le impostazioni predefinite. Per rivederla: clic destro sulla dock → **Configurazione guidata…**

## Come si usa

| Azione | Come |
|---|---|
| Avviare un gioco o un programma | Clic sull'icona |
| Aggiungere un elemento | Trascinalo sulla dock (anche da Esplora file, menu Start o browser) |
| Riordinare | Trascina l'icona nella nuova posizione |
| Rimuovere | Trascina l'icona fuori dalla dock, oppure clic destro → **Rimuovi dalla Dock** |
| Disinstallare un gioco | Clic destro → **Disinstalla…**: Steam usa la sua disinstallazione, Epic e Xbox aprono la pagina del gioco, gli altri (GOG, Hydra, programmi) avviano il loro programma di disinstallazione e, se non ne hanno, la cartella del gioco va nel Cestino. Quando il gioco è stato rimosso l'icona sparisce da sola |
| Creare gruppi | Clic destro su un'icona → **Aggiungi divisore a sinistra/destra** (o sopra/sotto) |
| Creare una cartella | Clic destro su un'icona → **Sposta in cartella → Nuova cartella**; poi trascina altre icone sopra la cartella |
| Tornare a un gioco aperto | Clic sull'icona col puntino: torna alla sua finestra |
| Usare il controller | Xbox: **View + Menu** insieme, poi croce/levetta per scegliere, LB/RB per cambiare gruppo, A per aprire, B per uscire. PlayStation (DualSense, DualShock 4, USB o Bluetooth): **Create + Options**, L1/R1, ✕ per aprire, ○ per uscire |
| Cercare con la tastiera | **Ctrl+Alt+G**, poi scrivi il nome; frecce o Tab per muoverti, Invio per aprire, Esc per uscire |
| Cambiare aspetto | Clic destro → **Aspetto**: colore della dock, trasparenza, colore di puntini e indicatore |
| Rinominare | Clic destro → **Rinomina…** (campo vuoto = nome originale) |
| Cambiare icona | Clic destro → **Icona** |
| Vedere copertina e informazioni | Tieni il mouse fermo su un gioco per un secondo |
| Scorrere le icone (se sono tante) | Rotella del mouse sulla dock; trascinando un elemento, vicino alle estremità scorre da sola |
| Spostare la dock su un altro lato | Trascina lo sfondo della dock verso il lato desiderato, oppure clic destro → **Posizione sullo schermo** |
| Richiamare la dock nascosta | Porta il mouse sul bordo dello schermo, vicino all'indicatore luminoso |
| Avviare come amministratore | Clic destro → **Esegui come amministratore** (per eseguibili e collegamenti) |
| Aprire la cartella | Clic destro → **Mostra in Esplora file** |

Dal menu del clic destro puoi anche cambiare **dimensione delle icone** (piccole, medie, grandi, molto grandi) e uscire da GameDock.

## Ricerca dei giochi installati

Clic destro sulla dock → **Cerca giochi installati…**

| Negozio | Dove legge i giochi | Come li avvia |
|---|---|---|
| **Steam** | `steamapps\appmanifest_*.acf` di tutte le librerie | `steam://rungameid/<id>` |
| **Epic Games** | Manifest del launcher in `ProgramData\Epic` | URI del launcher Epic |
| **GOG** | Registro di Windows (`GOG.com\Games`) | Eseguibile del gioco (senza DRM) |
| **Xbox / Game Pass** | Cartelle `XboxGames` indicate da `.GamingRoot` e `MicrosoftGame.config` | `shell:AppsFolder\<app>` |
| **Hydra Launcher** | Libreria di Hydra (database LevelDB, letto in sola lettura) | `hydralauncher://run?...` |

- I giochi già presenti nella dock vengono riconosciuti, anche se li avevi aggiunti trascinando l'eseguibile o un collegamento.
- Un gioco presente sia in Hydra sia in Steam/Xbox compare una volta sola, sotto il negozio originale.
- Componenti che non sono giochi (Proton, Steamworks Redistributables, DSX, Wallpaper Engine…) vengono esclusi.
- Opzione **Separa i negozi con divisori** per raggruppare automaticamente i giochi.

Avviandoli tramite il loro launcher, ore di gioco, obiettivi, salvataggi nel cloud e aggiornamenti continuano a funzionare.

## Icone

GameDock usa l'icona originale di ogni file, fino a 256 px. Quando un gioco ha solo un'icona piccola, può prenderne una migliore da Steam:

- **Automaticamente** quando aggiungi giochi dalla ricerca (e già nella finestra di ricerca).
- Con clic destro sulla dock → **Migliora icone a bassa risoluzione**, su tutti gli elementi.
- Per un singolo elemento con clic destro → **Icona**:
  - **Icona ufficiale da Steam**
  - **Copertina da Steam** (ritagliata a quadrato)
  - **Scegli immagine…** (PNG, JPG, ICO o un eseguibile)
  - **Ripristina icona originale**

Il gioco viene trovato su Steam tramite il comando di avvio, i collegamenti di Hydra o una ricerca per nome (solo corrispondenze quasi esatte). Le immagini scaricate restano in `Documenti\GameDock\Icons` e funzionano anche offline.

## Impostazioni

Tutte dal clic destro sulla dock:

| Impostazione | Predefinita | Descrizione |
|---|---|---|
| Posizione sullo schermo | In basso | Lato su cui si trova la dock |
| Schermo | Principale | Monitor su cui si trova la dock (solo con più monitor) |
| Lingua / Language | Lingua di Windows | Italiano o inglese |
| Anteprima del gioco al passaggio | Attiva | Copertina e informazioni dopo un secondo sul gioco |
| Aggiungi automaticamente i nuovi giochi | Disattivo | Controlla ogni 30 minuti se hai installato nuovi giochi e li aggiunge |
| Controlla aggiornamenti automaticamente | Attivo | Cerca una nuova versione di GameDock una volta al giorno |
| Dimensione icone | Medie | 40, 52, 64 o 80 px |
| Ingrandimento al passaggio | Attivo | Le icone sotto il mouse si ingrandiscono |
| Nascondi automaticamente | Attivo | La dock esce dallo schermo quando non la usi |
| Nascondi con app a schermo intero | Attivo | Sparisce durante giochi e video a schermo intero |
| Avvia con Windows | Attivo | Parte all'accesso a Windows |

## Aggiornamenti

GameDock controlla una volta al giorno le [release su GitHub](https://github.com/fabioferrero90/GameDock/releases). Se c'è una nuova versione mostra le novità e propone:

- **Aggiorna ora**: scarica l'installer, verifica che l'impronta SHA-256 corrisponda a quella pubblicata in `SHA256SUMS.txt`, lo installa in silenzio e riapre la dock. Le impostazioni restano invariate.
- **Più tardi** oppure **Salta questa versione**.

Puoi controllare a mano con clic destro → **Cerca aggiornamenti…** o disattivare il controllo automatico. Con la versione portatile si apre invece la pagina di download.

## Nuovi giochi aggiunti da soli

Con l'opzione **Aggiungi automaticamente i nuovi giochi** (menu o configurazione guidata), GameDock controlla ogni 30 minuti i giochi installati e aggiunge in fondo alla dock quelli nuovi. All'attivazione, i giochi già installati ma non presenti nella dock vengono considerati `già visti`: entrano solo quelli installati da quel momento. Un gioco che rimuovi dalla dock non viene più riaggiunto.

## Dove vengono salvati i dati

| Percorso | Contenuto |
|---|---|
| `%LocalAppData%\Programs\GameDock` | Programma |
| `Documenti\GameDock\config.json` | Elementi della dock e impostazioni (con copia di riserva `config.json.bak`) |
| `Documenti\GameDock\Icons` | Icone e copertine scaricate da Steam |
| `Documenti\GameDock\Cache` | Dati e immagini delle anteprime dei giochi (aggiornati ogni 14 giorni) |
| `Documenti\GameDock\Links` | Collegamenti `.url` creati trascinando link dal browser |
| `Documenti\GameDock\gamedock.log` | Registro di avvii, chiusure ed errori |

Le impostazioni vengono salvate in modo atomico a ogni modifica, quindi una chiusura improvvisa non le rovina. Restano in Documenti anche dopo un aggiornamento.

## Disinstallazione

**Impostazioni di Windows → App → App installate → GameDock → Disinstalla.**

Il disinstallatore chiude GameDock, rimuove l'avvio automatico e chiede se vuoi eliminare anche le impostazioni in `Documenti\GameDock`.

## Domande frequenti

**La dock non si vede.**
Probabilmente è nascosta: porta il mouse sul bordo dello schermo, vicino all'indicatore. Se c'è un'app a schermo intero in primo piano resta nascosta finché non passi a un'altra finestra. Se non è proprio in esecuzione, avviala dal menu Start. Il motivo di eventuali chiusure è annotato in `Documenti\GameDock\gamedock.log`.

**Un gioco non viene trovato dalla ricerca.**
Per Steam ed Epic il gioco deve risultare completamente installato nel launcher. Per Hydra deve avere un eseguibile impostato nella sua libreria. In ogni caso puoi sempre trascinare l'eseguibile o un collegamento sulla dock.

**L'icona di un gioco è sgranata.**
Clic destro sul gioco → **Icona → Icona ufficiale da Steam** oppure **Copertina da Steam**.

**La dock copre la barra delle applicazioni?**
No: si posiziona all'interno dell'area di lavoro dello schermo principale, sopra la barra delle applicazioni.

**Funziona con più monitor?**
Sì: clic destro → **Schermo** per scegliere il monitor, oppure trascina la dock sull'altro schermo. Si nasconde solo per le app a schermo intero sul suo monitor; se il monitor viene scollegato torna sullo schermo principale.

## Compilare dal codice sorgente

Requisiti: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) e, per l'installer, [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`).

```powershell
# Compilare ed eseguire
dotnet build -c Release
.\bin\Release\net8.0-windows\GameDock.exe

# Creare la release in .\dist (installer, zip portatile, SHA256SUMS.txt)
.\build-release.ps1

# Compilare la release e installarla/aggiornarla su questo PC
.\install.ps1

# Rigenerare l'icona in .\Assets
dotnet run --project tools\IconGen -- Assets
```

### Pubblicare una nuova versione

1. Aggiorna `<Version>` in `GameDock.csproj` e le note in `RELEASE_NOTES.md`.
2. Crea e invia il tag con la stessa versione:

   ```powershell
   git tag v1.3.0
   git push origin v1.3.0
   ```

GitHub Actions (`.github/workflows/release.yml`) compila installer, zip portatile e `SHA256SUMS.txt` e pubblica la release. Le installazioni esistenti la trovano col controllo degli aggiornamenti.

Per firmare l'installer servono un certificato di firma del codice e due segreti del repository: `SIGNING_CERT` (file .pfx in base64) e `SIGNING_PASSWORD`. Se ci sono, la release viene firmata da sola; altrimenti esce senza firma.

## Struttura del progetto

| File | Ruolo |
|---|---|
| `MainWindow.xaml(.cs)` | La dock: layout, ingrandimento, nascondi automatico, trascinamento, menu |
| `OnboardingWindow.cs` | Configurazione guidata del primo avvio |
| `GamePreviewWindow.cs`, `GameInfo.cs` | Anteprima del gioco e dati da Steam, Microsoft Store, Epic Games Store e Wikipedia |
| `Monitors.cs` | Elenco e scelta dei monitor |
| `Updater.cs`, `UpdateDialog.cs` | Controllo, download verificato e installazione degli aggiornamenti |
| `UiKit.cs`, `Shared.cs` | Componenti grafici condivisi, client HTTP, lettura dei collegamenti |
| `Loc.cs` | Lingua dell'interfaccia (italiano/inglese) |
| `GameScanner.cs`, `GameScanDialog.cs` | Ricerca dei giochi per negozio e relativa finestra |
| `GameLocator.cs`, `RunningGames.cs` | Cosa c'è dietro un'icona (negozio, eseguibile, cartella), giochi in esecuzione e avvisi dei negozi |
| `Gamepad.cs` | Lettura del controller (XInput) |
| `FolderStackWindow.cs` | Riquadro con il contenuto di una cartella |
| `GameUninstaller.cs` | Disinstallazione dei giochi per negozio o tramite il programma registrato in Windows |
| `LevelDbReader.cs` | Lettore LevelDB in sola lettura (libreria di Hydra) |
| `OnlineIcons.cs`, `ExeIcons.cs`, `IconHelper.cs` | Estrazione delle icone, controllo della risoluzione, icone da Steam |
| `Config.cs` | Modello dati, salvataggio, migrazione, avvio automatico |
| `RenameDialog.cs`, `PoofEffect.cs`, `LinkShortcuts.cs` | Rinomina, animazione di rimozione, link dal browser |
| `installer\GameDock.iss` | Script dell'installer (Inno Setup) |
| `tools\IconGen` | Generatore dell'icona dell'app |

## Licenza

GameDock è distribuito con licenza [MIT](LICENSE). Steam, Epic Games, GOG, Xbox, EA, Ubisoft, Battle.net, Rockstar Games, Amazon Games e Hydra sono marchi dei rispettivi proprietari; GameDock non è affiliato a nessuno di loro.

---

<a id="english"></a>

## English

**GameDock** is a macOS-style dock for Windows 10/11, built for games.

- Place it on any screen edge, with magnification, bounce on launch and name labels.
- Drag and drop games, apps, folders, files and browser links, with their original icons. Add dividers to group them.
- Auto-hide with an edge indicator. Hides automatically while a fullscreen app is in front.
- **Installed game scan** for Steam, Epic Games, GOG, Xbox (Game Pass), EA app, Ubisoft Connect, Battle.net, Rockstar, Amazon Games and Hydra Launcher. Games are launched through their own launcher.
- High-resolution icons from Steam (official icon or cover art) for games with low-res icons.
- **Game preview**: hold the mouse over a game for a second to see a panel rising from the screen edge with artwork, cover, developer, year, genres, Metacritic score and description (from Steam, the Microsoft Store, the Epic Games Store or Wikipedia).
- Multi-monitor support, mouse-wheel scrolling when the dock is longer than the screen.
- **Automatic app updates** (verified with SHA-256) and optional **auto-add of newly installed games**.
- First-run setup wizard, start with Windows, no account, no telemetry.

**Install:** download `GameDock-Setup-x.y.z.exe` from the [latest release](https://github.com/fabioferrero90/GameDock/releases/latest). It installs per user and doesn't need admin rights. If SmartScreen warns about an unsigned app, choose *More info → Run anyway*. A portable `.zip` is also available.

The interface is available in **English and Italian** (choose it in the setup wizard or from the dock menu → Lingua / Language). Released under the [MIT License](LICENSE).
