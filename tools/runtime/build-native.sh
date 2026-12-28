#!/bin/bash
# Stage the generated C# inputs and runtime files for one native release.
# The caller supplies a fresh scratch root and either a Linux bundle or the
# Contents directory of a macOS app. Keep Cargo output out of the bundle.
set -euo pipefail
cd "$(dirname "$0")/../.."
runtime_root=${1:?Expected a scratch directory}
bundle=${2:?Expected the bundle directory}
rid=${3:?Expected the native runtime identifier}
if [[ "$runtime_root" != /* || "$runtime_root" == */ ]]; then
    echo 'Expected an absolute runtime root without a trailing slash.' >&2
    exit 2
fi
case "$rid" in
    linux-x64)   target=x86_64-unknown-linux-gnu ;;
    linux-arm64) target=aarch64-unknown-linux-gnu ;;
    osx-x64)     target=x86_64-apple-darwin ;;
    osx-arm64)   target=aarch64-apple-darwin ;;
    *) echo "Unsupported runtime: $rid" >&2; exit 2 ;;
esac
case "$rid" in
    osx-*)
        export MACOSX_DEPLOYMENT_TARGET=14.0
        suffix=dylib
        bin="$bundle/MacOS"
        res="$bundle/Resources"
        notices="$res/Notices"
        ;;
    linux-*)
        suffix=so
        bin="$bundle"
        res="$bundle"
        notices="$bundle/licenses"
        ;;
esac

python3 tools/media/pack.py --out "$runtime_root" --index "$runtime_root/obj/MediaIndex.g.cs"
python3 tools/runtime/base.py --out "$runtime_root"
mkdir -p "$bin" "$notices" "$res/Content"
cp -R "$runtime_root/Content/." "$res/Content/"
cp tools/runtime/licenses/Rust-THIRD-PARTY.txt "$notices/"
# The checked-in Cargo notices also describe a Windows standard library.
# Include the library report from the toolchain that builds these binaries.
docs="$(rustc --print sysroot)/share/doc/rust"
if [[ -f "$docs/COPYRIGHT-library.html" && -d "$docs/licenses" ]]; then
    mkdir -p "$notices/Rust-std"
    cp "$docs/COPYRIGHT-library.html" "$notices/Rust-std/"
    cp -R "$docs/licenses" "$notices/Rust-std/"
    rustc --version > "$notices/Rust-std/version.txt"
else
    echo "Rust library notices unavailable under $docs" >&2
fi

rust="$runtime_root/obj/rust"
for crate in packs raster; do
    cargo build --locked --release --manifest-path "runtime/$crate/Cargo.toml" \
        --target "$target" --target-dir "$rust"
    lib="libpaw_$crate.$suffix"
    install -m 755 "$rust/$target/release/$lib" "$bin/$lib"
    if [[ "$suffix" == dylib ]]; then
        # Replace Cargo's build path before the app signs every dylib.
        xcrun install_name_tool -id "@rpath/$lib" "$bin/$lib"
    fi
done
