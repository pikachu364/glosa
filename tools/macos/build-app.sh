#!/bin/sh
# Builds Glosa.app, the macOS app, into publish/ (or the folder -o names).
#
#   tools/macos/build-app.sh [-r osx-arm64|osx-x64] [-o <folder>] [--version <version>]
#
# The runtime identifier defaults to this Mac's, and the version to the project's. The
# publish goes into Contents/MacOS as it is, libs/ and all, so define.yaml and docs/ sit
# beside the executable.
#
# As the app is not notarized, a downloaded copy is stopped by Gatekeeper the first time,
# until it is let through in System Settings, under Privacy & Security.
set -eu

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)

case $(uname -m) in
    arm64) rid=osx-arm64 ;;
    *) rid=osx-x64 ;;
esac
out=$root/publish
version=

while [ $# -gt 0 ]; do
    case $1 in
        -r) rid=$2; shift 2 ;;
        -o) out=$2; shift 2 ;;
        --version) version=$2; shift 2 ;;
        *) echo "usage: $0 [-r osx-arm64|osx-x64] [-o <folder>] [--version <version>]" >&2; exit 1 ;;
    esac
done

project=$root/src/Glosa.App/Glosa.App.csproj
launcher=$root/src/Glosa.Launcher/Glosa.Launcher.csproj
[ -n "$version" ] || version=$(dotnet msbuild "$project" -getProperty:Version)
app=$out/Glosa.app
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

dotnet publish "$launcher" -c Release -r "$rid" --self-contained true -p:Version="$version" -o "$work/publish"
for tfm in net10.0 net11.0; do
    # Apple code signing interprets dotted directory names under Contents/MacOS as bundles.
    # Keep the actual framework moniker for publishing, but use dotless physical folder names.
    runtime_folder=${tfm%.0}
    dotnet publish "$project" -f "$tfm" -c Release -r "$rid" -p:Version="$version" -o "$work/publish/runtime/$runtime_folder"
done

rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$work/publish/." "$app/Contents/MacOS/"
# Apple's bundle versions are numbers and dots only, so a prerelease (1.2.0-beta.1) goes in
# as the release it leads to.
bundle_version=${version%%-*}
sed "s/@VERSION@/$bundle_version/g" "$here/Info.plist" > "$app/Contents/Info.plist"
cp "$here/glosa.icns" "$app/Contents/Resources/"

# Contents/MacOS is a code location. Keep native Mach-O executables and libraries there,
# but move managed assemblies and all other non-Mach-O payload files (including .deps.json
# and .runtimeconfig.json) under Resources. Relative symlinks preserve the paths expected
# by the .NET host while preventing data files from being sealed as unsigned nested code.
find "$app/Contents/MacOS" -type f -print | while IFS= read -r payload; do
    if file -b "$payload" | grep -q "Mach-O"; then
        continue
    fi
    relative=${payload#"$app/Contents/MacOS/"}
    resource="$app/Contents/Resources/Managed/$relative"
    mkdir -p "$(dirname "$resource")"
    mv "$payload" "$resource"
    link=$(python3 -c 'import os,sys; print(os.path.relpath(sys.argv[1], os.path.dirname(sys.argv[2])))' "$resource" "$payload")
    ln -s "$link" "$payload"
done

# Sign embedded Mach-O libraries and runtime apphosts first. Leave the top-level
# glosa executable to the outer app-bundle signature below; signing it separately
# makes codesign treat its enclosing bundle's resources as part of the executable.
find "$app/Contents/MacOS" -type f -exec sh -c '
    main=$1
    shift
    for binary do
        [ "$binary" = "$main" ] && continue
        if file -b "$binary" | grep -q "Mach-O"; then
            codesign --force --sign - "$binary"
            codesign --verify --strict "$binary"
        fi
    done
' sh "$app/Contents/MacOS/glosa" {} +

# Seal the outer app bundle only after its embedded native code has been signed.
codesign --force --sign - "$app"
codesign --verify --strict "$app"
echo "$app ($rid, version $version)"
