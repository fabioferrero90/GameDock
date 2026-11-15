# Per lo sviluppo: compila la release, la installa in silenzio sul PC (aggiornando quella esistente)
# e avvia GameDock. Le impostazioni in Documenti\GameDock non vengono toccate.

$ErrorActionPreference = "Stop"

& (Join-Path $PSScriptRoot "build-release.ps1")

$setup = Get-ChildItem (Join-Path $PSScriptRoot "dist") -Filter "GameDock-Setup-*.exe" | Select-Object -First 1
$process = Start-Process $setup.FullName -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER" -PassThru -Wait
if ($process.ExitCode -ne 0) { throw "Installazione fallita (codice $($process.ExitCode))" }

$exe = Join-Path $env:LOCALAPPDATA "Programs\GameDock\GameDock.exe"
Start-Process $exe
Write-Host "GameDock installato in $(Split-Path $exe) e avviato."
