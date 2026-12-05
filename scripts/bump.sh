#!/usr/bin/env bash
#
# Hebt die SemVer-Version an, committet die Änderung und setzt einen Tag.
#
# Liest <Version> aus der App-.csproj (einzige Quelle der Wahrheit), erhöht den
# gewählten Teil, schreibt sie zurück – ebenso meta.appVersion der Sprachkataloge –,
# committet nur diese Dateien und setzt den Tag vX.Y.Z. Der Push bleibt bewusst manuell.
#
# Verhaltensgleich zu scripts/bump.ps1 (Windows-Pendant).
#
# Usage:
#   ./scripts/bump.sh [patch|minor|major]   # Standard: patch

set -euo pipefail

part="${1:-patch}"
case "$part" in
    patch|minor|major) ;;
    *)
        echo "Ungueltiger Teil: '$part'. Erlaubt: patch, minor, major." >&2
        exit 1
        ;;
esac

# Pfad zur Projektdatei relativ zum Skript-Ordner – unabhängig vom Arbeitsverzeichnis.
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(dirname "$script_dir")"
csproj="$repo_root/src/VSCodeWorkspaceSwitcher.App/VSCodeWorkspaceSwitcher.App.csproj"

if [[ ! -f "$csproj" ]]; then
    echo "Projektdatei nicht gefunden: $csproj" >&2
    exit 1
fi

# Sprachkataloge tragen die App-Version in meta.appVersion; alle eingebauten (Glob, damit neue Sprachen
# automatisch mitkommen) plus das Beispiel in docs/.
shopt -s nullglob
catalogs=("$repo_root"/src/VSCodeWorkspaceSwitcher.App/Resources/Lang/*.json "$repo_root/docs/example-lang.json")
shopt -u nullglob
for catalog in "${catalogs[@]}"; do
    # Vorab prüfen, damit bei einem Fehler noch nichts verändert ist.
    if [[ ! -f "$catalog" ]] || ! grep -qE '"appVersion": *"[0-9]+\.[0-9]+\.[0-9]+"' "$catalog"; then
        echo "Kein \"appVersion\": \"X.Y.Z\"-Eintrag gefunden: $catalog" >&2
        exit 1
    fi
done

# Arbeitsbaum muss sauber sein, damit der Bump-Commit nur die Versionsänderung enthält.
if [[ -n "$(git -C "$repo_root" status --porcelain)" ]]; then
    echo "Arbeitsverzeichnis ist nicht sauber. Bitte zuerst committen oder stashen." >&2
    exit 1
fi

# Version aus dem <Version>X.Y.Z</Version>-Tag ziehen.
# grep extrahiert die reine Zahl; IFS-Split zerlegt sie in die drei Teile.
old="$(grep -oE '<Version>[0-9]+\.[0-9]+\.[0-9]+</Version>' "$csproj" \
    | head -n 1 \
    | grep -oE '[0-9]+\.[0-9]+\.[0-9]+')"
if [[ -z "$old" ]]; then
    echo "Kein <Version>X.Y.Z</Version>-Eintrag in der .csproj gefunden." >&2
    exit 1
fi

IFS='.' read -r major minor patch <<< "$old"

case "$part" in
    major) major=$((major + 1)); minor=0; patch=0 ;;
    minor) minor=$((minor + 1)); patch=0 ;;
    patch) patch=$((patch + 1)) ;;
esac

new="$major.$minor.$patch"
tag="v$new"

# Tag darf noch nicht existieren, sonst bricht der spätere Push ohnehin.
if [[ -n "$(git -C "$repo_root" tag --list "$tag")" ]]; then
    echo "Tag $tag existiert bereits." >&2
    exit 1
fi

# Nur den Versions-Tag ersetzen, Rest der Datei unberührt lassen.
# sed mit festem Muster – greift exakt den <Version>-Eintrag.
sed -i -E "s|<Version>[0-9]+\.[0-9]+\.[0-9]+</Version>|<Version>$new</Version>|" "$csproj"

# meta.appVersion der Sprachkataloge auf dieselbe Version ziehen.
for catalog in "${catalogs[@]}"; do
    sed -i -E "s|(\"appVersion\": *\")[0-9]+\.[0-9]+\.[0-9]+(\")|\1$new\2|" "$catalog"
done

# Gezielt nur .csproj und Kataloge committen (verhindert versehentliches Mitcommitten).
git -C "$repo_root" commit "$csproj" "${catalogs[@]}" -m "Bump Version $new"
git -C "$repo_root" tag "$tag"

echo ""
echo "Version $old -> $new, Tag $tag gesetzt."
echo "Push loest das Release aus:"
echo "  git push origin master $tag"
