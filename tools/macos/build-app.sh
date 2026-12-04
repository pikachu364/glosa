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
# macOS intentionally uses .NET 10 only. This avoids shipping and selecting the
# .NET 11 runtime on this platform while Windows and Linux retain dual-runtime support.
dotnet publish "$project" -f net10.0 -c Release -r "$rid" -p:Version="$version" -o "$work/publish/runtime/net10"

rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$app/Contents/Resources/GlosaRuntime"
# Keep the complete self-contained launcher and its runtime payload together. Put the
# managed assemblies in Resources rather than Frameworks: Apple's code-signing verifier
# treats files in Frameworks as nested code, but .NET PE assemblies are not Mach-O code.
# The .NET host resolves runtimeconfig, hostfxr and hostpolicy relative to the apphost.
cp -R "$work/publish/." "$app/Contents/Resources/GlosaRuntime/"
# LaunchServices starts this thin wrapper; exec transfers the process to the real
# self-contained .NET apphost, with its runtime payload colocated under Resources.
cat > "$app/Contents/MacOS/glosa" <<'EOF'
#!/bin/sh
here=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
exec "$here/../Resources/GlosaRuntime/glosa" "$@"
EOF
chmod 755 "$app/Contents/MacOS/glosa"
# Apple's bundle versions are numbers and dots only, so a prerelease (1.2.0-beta.1) goes in
# as the release it leads to.
bundle_version=${version%%-*}
sed "s/@VERSION@/$bundle_version/g" "$here/Info.plist" > "$app/Contents/Info.plist"
cp "$here/glosa.icns" "$app/Contents/Resources/"

# Sign every embedded Mach-O binary in the nested runtime directory. Managed files
# stay beside the launcher apphost, while native code is individually signed before
# the outer app-bundle signature seals the complete bundle.
find "$app/Contents/Resources/GlosaRuntime" -type f -exec sh -c '
    for binary do
        if file -b "$binary" | grep -q "Mach-O"; then
            codesign --force --sign - "$binary"
            codesign --verify --strict "$binary"
        fi
    done
' sh {} +

# Seal the outer app bundle only after its embedded native code has been signed.
codesign --force --sign - "$app"
codesign --verify --strict "$app"
echo "$app ($rid, version $version)"
