#!/usr/bin/env bash
# Builds the Ubuntu package from the working tree into artifacts/.
# Needs dpkg-dev and the Build-Depends in packaging/debian/control:
#   sudo apt install build-essential debhelper cmake ninja-build qt6-base-dev \
#     qt6-declarative-dev dbus-daemon polkitd python3 systemd
# Installs nothing and downloads nothing.
set -euo pipefail
tree=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)
out=${1:-$tree/artifacts}
mkdir -p "$out"; out=$(cd -- "$out" && pwd -P)
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
mkdir "$work/ananke"
# dpkg-buildpackage wants debian/ at the top, so it works on a copy.
for item in CMakeLists.txt README.md CREDITS.md NOTICE.md LICENSE include src qml packaging tests docs scripts; do
    cp -a "$tree/$item" "$work/ananke/"
done
cp -a "$tree/packaging/debian" "$work/ananke/debian"
cd "$work/ananke"
dpkg-buildpackage -b -us -uc
cp -- "$work"/ananke-linux_*.deb "$out/"
printf 'Package in %s\n' "$out"
