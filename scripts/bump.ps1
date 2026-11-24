#requires -Version 7.0
<#
.SYNOPSIS
    Hebt die SemVer-Version an, committet die Änderung und setzt einen Tag.

.DESCRIPTION
    Liest <Version> aus der App-.csproj (einzige Quelle der Wahrheit), erhöht den
    gewählten Teil, schreibt sie zurück, committet nur diese Datei und setzt den
    Tag vX.Y.Z. Der Push bleibt bewusst manuell.

.PARAMETER Part
    Welcher Versionsteil erhöht wird: patch (Standard), minor oder major.

.EXAMPLE
    ./scripts/bump.ps1 patch
    ./scripts/bump.ps1 minor
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('patch', 'minor', 'major')]
    [string]$Part = 'patch'
)

$ErrorActionPreference = 'Stop'

# Pfad zur Projektdatei relativ zum Skript-Ordner – unabhängig vom Arbeitsverzeichnis.
$repoRoot = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $repoRoot 'src/VSCodeWorkspaceSwitcher.App/VSCodeWorkspaceSwitcher.App.csproj'

if (-not (Test-Path $csproj)) {
    throw "Projektdatei nicht gefunden: $csproj"
}

# Arbeitsbaum muss sauber sein, damit der Bump-Commit nur die Versionsänderung enthält.
$dirty = git status --porcelain
if ($dirty) {
    throw "Arbeitsverzeichnis ist nicht sauber. Bitte zuerst committen oder stashen."
}

$content = Get-Content $csproj -Raw
$match = [regex]::Match($content, '<Version>(\d+)\.(\d+)\.(\d+)</Version>')
if (-not $match.Success) {
    throw 'Kein <Version>X.Y.Z</Version>-Eintrag in der .csproj gefunden.'
}

$major = [int]$match.Groups[1].Value
$minor = [int]$match.Groups[2].Value
$patch = [int]$match.Groups[3].Value
$old = "$major.$minor.$patch"

switch ($Part) {
    'major' { $major++; $minor = 0; $patch = 0 }
    'minor' { $minor++; $patch = 0 }
    'patch' { $patch++ }
}

$new = "$major.$minor.$patch"
$tag = "v$new"

# Tag darf noch nicht existieren, sonst bricht der spätere Push ohnehin.
$existing = git tag --list $tag
if ($existing) {
    throw "Tag $tag existiert bereits."
}

# Nur den Versions-Tag ersetzen, Rest der Datei unberührt lassen.
$updated = $content -replace '<Version>\d+\.\d+\.\d+</Version>', "<Version>$new</Version>"
Set-Content -Path $csproj -Value $updated -NoNewline -Encoding utf8

# Gezielt nur die .csproj committen (verhindert versehentliches Mitcommitten).
git commit $csproj -m "Bump Version $new"
git tag $tag

Write-Host ""
Write-Host "Version $old -> $new, Tag $tag gesetzt." -ForegroundColor Green
Write-Host "Push loest das Release aus:" -ForegroundColor Yellow
Write-Host "  git push origin master $tag"
