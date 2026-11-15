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

Compress-Archive -Path (Join-Path $publish "GameDock.exe") -DestinationPath (Join-Path $dist "GameDock-$version-portable.zip")

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 non trovato: installalo con 'winget install JRSoftware.InnoSetup'" }

& $iscc "/DAppVersion=$version" /Q (Join-Path $root "installer\GameDock.iss")
if ($LASTEXITCODE -ne 0) { throw "Creazione dell'installer fallita" }

Get-ChildItem $dist -File | ForEach-Object {
    $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "{0}  {1}" -f $hash, $_.Name
} | Set-Content (Join-Path $dist "SHA256SUMS.txt")

Write-Host "`nFile pronti in $dist" -ForegroundColor Green
Get-ChildItem $dist -File | Format-Table Name, @{ n = "MB"; e = { "{0:N1}" -f ($_.Length / 1MB) } } -AutoSize
