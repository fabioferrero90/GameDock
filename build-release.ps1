# Crea i file di una release di GameDock in .\dist:
#   - GameDock-Setup-<versione>.exe   installer (Inno Setup)
#   - GameDock-<versione>-portable.zip  eseguibile singolo, senza installazione
# L'eseguibile è autonomo (include il runtime .NET): non serve installare nulla sul PC di destinazione.

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$dist = Join-Path $root "dist"
$publish = Join-Path $dist "publish"

[xml]$project = Get-Content (Join-Path $root "GameDock.csproj")
$version = ($project.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
Write-Host "GameDock $version" -ForegroundColor Cyan

Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $dist | Out-Null

dotnet publish (Join-Path $root "GameDock.csproj") -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $publish
if ($LASTEXITCODE -ne 0) { throw "Compilazione fallita" }

# Firma digitale (facoltativa): con un certificato di firma del codice Windows non mostra più l'avviso
# "app non riconosciuta". Variabili: SIGNING_CERT_PATH (file .pfx) e SIGNING_PASSWORD.
$signtool = $null
if ($env:SIGNING_CERT_PATH -and (Test-Path $env:SIGNING_CERT_PATH)) {
    $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $signtool) { throw "signtool.exe non trovato (Windows SDK)" }
}
function Sign($file) {
    if (-not $signtool) { return }
    & $signtool sign /f $env:SIGNING_CERT_PATH /p $env:SIGNING_PASSWORD /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /d "GameDock" $file
    if ($LASTEXITCODE -ne 0) { throw "Firma di $file fallita" }
    Write-Host "Firmato: $(Split-Path $file -Leaf)" -ForegroundColor Green
}
Sign (Join-Path $publish "GameDock.exe")

Compress-Archive -Path (Join-Path $publish "GameDock.exe") -DestinationPath (Join-Path $dist "GameDock-$version-portable.zip")

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 non trovato: installalo con 'winget install JRSoftware.InnoSetup'" }

& $iscc "/DAppVersion=$version" /Q (Join-Path $root "installer\GameDock.iss")
if ($LASTEXITCODE -ne 0) { throw "Creazione dell'installer fallita" }
Sign (Join-Path $dist "GameDock-Setup-$version.exe")

Get-ChildItem $dist -File | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "{0}  {1}" -f $hash, $_.Name
} | Set-Content (Join-Path $dist "SHA256SUMS.txt")

Write-Host "`nFile pronti in $dist" -ForegroundColor Green
Get-ChildItem $dist -File | Format-Table Name, @{ n = "MB"; e = { "{0:N1}" -f ($_.Length / 1MB) } } -AutoSize
