#!/bin/sh
# Build the engine and its clients together without changing the stable package pins.
set -eu
cd "$(dirname "$0")/../.."
engine=${SHARPCELL_SOURCE:-../SharpCell}
feed="$PWD/artifacts/studio-preview"
version="0.14.0-preview.$(date -u +%Y%m%d%H%M%S).$$"
if [ ! -f "$engine/src/SharpCell.Testing/SharpCell.Testing.csproj" ]; then
    echo "Set SHARPCELL_SOURCE to a SharpCell checkout containing SharpCell.Testing." >&2
    exit 2
fi
for package in SharpCell SharpCell.Xlsx SharpCell.Testing; do
    dotnet pack "$engine/src/$package" -c Release -m:1 -o "$feed" \
        -p:MinVerSkip=true -p:PackageVersion="$version" -p:Version="$version" -p:IsPackable=true
done
echo "SharpCell preview $version"
dotnet build samples/SharpCell.Studio -c Release -f net10.0 -m:1 \
    -p:UsedAvaloniaProducts= -p:SharpCellPreviewVersion="$version" -p:RestoreAdditionalProjectSources="$feed"
if [ "${1:-}" = "--build-only" ]; then exit 0; fi
exec dotnet samples/SharpCell.Studio/bin/Release/net10.0/SharpCell.Studio.dll "$@"
