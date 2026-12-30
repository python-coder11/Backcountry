#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p Builds
/usr/bin/clang -arch arm64 -O3 -fobjc-arc -mmacosx-version-min=12.0 \
    -framework AVFoundation -framework Foundation -framework CoreMedia -framework CoreVideo \
    Tools/SkiMovie.m -o Builds/SkiMovie
if [[ ${1:-} == bundle ]]; then
    app=Builds/Backcountry.app
    mkdir -p "$app/Contents/Helpers"
    cp Builds/SkiMovie "$app/Contents/Helpers/"
    codesign --force --sign - "$app/Contents/Helpers/SkiMovie"
    xattr -dr com.apple.FinderInfo "$app"
    codesign --force --sign - "$app"
fi
