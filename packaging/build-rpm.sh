#!/usr/bin/env bash
# Builds the Fedora package from the working tree into artifacts/ or the given
# folder. Needs rpm-build and the BuildRequires in packaging/ananke-linux.spec.
# Installs nothing and downloads nothing.
set -euo pipefail
tree=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)
out=${1:-$tree/artifacts}
mkdir -p "$out"; out=$(cd -- "$out" && pwd -P)
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
python3 "$tree/tools/package_source.py" "$work"
rpmbuild -bb --define "_topdir $work/rpm" --define "_sourcedir $work" \
    --define "_rpmdir $work/out" "$tree/packaging/ananke-linux.spec"
find "$work/out" -name 'ananke-linux-[0-9]*.rpm' -exec cp -- {} "$out/" \;
printf 'Package in %s\n' "$out"
