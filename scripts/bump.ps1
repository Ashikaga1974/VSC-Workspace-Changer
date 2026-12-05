#requires -Version 7.0
<#
.SYNOPSIS
    Hebt die SemVer-Version an, committet die Änderung und setzt einen Tag.

.DESCRIPTION
    Liest <Version> aus der App-.csproj (einzige Quelle der Wahrheit), erhöht den
    gewählten Teil, schreibt sie zurück – ebenso meta.appVersion der Sprachkataloge –,
    committet nur diese Dateien und setzt den Tag vX.Y.Z. Der Push bleibt bewusst manuell.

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

# Sprachkataloge tragen die App-Version in meta.appVersion; alle eingebauten (damit neue Sprachen
# automatisch mitkommen) plus das Beispiel in docs/.
$catalogPattern = '"appVersion":\s*"\d+\.\d+\.\d+"'
$catalogs = @(Get-ChildItem (Join-Path $repoRoot 'src/VSCodeWorkspaceSwitcher.App/Resources/Lang') -Filter '*.json' |
    Select-Object -ExpandProperty FullName) + (Join-Path $repoRoot 'docs/example-lang.json')
foreach ($catalog in $catalogs) {
    # Vorab prüfen, damit bei einem Fehler noch nichts verändert ist.
    if (-not (Test-Path $catalog) -or -not ((Get-Content $catalog -Raw) -match $catalogPattern)) {
        throw "Kein `"appVersion`": `"X.Y.Z`"-Eintrag gefunden: $catalog"
    }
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

# meta.appVersion der Sprachkataloge auf dieselbe Version ziehen.
foreach ($catalog in $catalogs) {
    $catalogContent = Get-Content $catalog -Raw
    $catalogUpdated = $catalogContent -replace '("appVersion":\s*")\d+\.\d+\.\d+(")', "`${1}$new`${2}"
    Set-Content -Path $catalog -Value $catalogUpdated -NoNewline -Encoding utf8
}

# Gezielt nur .csproj und Kataloge committen (verhindert versehentliches Mitcommitten).
git commit $csproj @catalogs -m "Bump Version $new"
git tag $tag

Write-Host ""
Write-Host "Version $old -> $new, Tag $tag gesetzt." -ForegroundColor Green
Write-Host "Push loest das Release aus:" -ForegroundColor Yellow
Write-Host "  git push origin master $tag"
