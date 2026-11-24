#Requires -Version 5.1
<#
.SYNOPSIS
    Beendet die laufende App, baut neu und startet sie wieder.
.DESCRIPTION
    Loest das Dateisperren-Problem beim Build: solange die App laeuft, sperrt sie
    VSCodeWorkspaceSwitcher.Core.dll und der Kopierschritt des Builds scheitert.
.PARAMETER Configuration
    Build-Konfiguration (Debug/Release). Standard: Debug.
.PARAMETER NoBuild
    Nur Prozess beenden und neu starten, ohne Build.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'

# Pfade relativ zum Script-Ordner (_Admin) ableiten, damit das Script ortsunabhaengig laeuft.
$repoRoot   = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot 'src\VSCodeWorkspaceSwitcher.App\VSCodeWorkspaceSwitcher.App.csproj'
$exePath    = Join-Path $repoRoot "src\VSCodeWorkspaceSwitcher.App\bin\$Configuration\net8.0-windows\VSCodeWorkspaceSwitcher.exe"
$processName = 'VSCodeWorkspaceSwitcher'

# 1) Laufende Instanz(en) beenden und auf echtes Prozess-Ende warten (gibt die DLL-Sperre frei).
$running = Get-Process -Name $processName -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Beende laufende Instanz ($($running.Count)) ..." -ForegroundColor Yellow
    $running | Stop-Process -Force
    $running | ForEach-Object { $_.WaitForExit(5000) | Out-Null }
}
else {
    Write-Host 'Keine laufende Instanz gefunden.' -ForegroundColor DarkGray
}

# 2) Neu bauen (ausser -NoBuild).
if (-not $NoBuild) {
    Write-Host "Baue ($Configuration) ..." -ForegroundColor Cyan
    dotnet build $appProject -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Build fehlgeschlagen (Exit $LASTEXITCODE)."
        exit $LASTEXITCODE
    }
}

# 3) Starten.
if (-not (Test-Path $exePath)) {
    Write-Error "Exe nicht gefunden: $exePath"
    exit 1
}
Write-Host 'Starte App ...' -ForegroundColor Green
Start-Process -FilePath $exePath
