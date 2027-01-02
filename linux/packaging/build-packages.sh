#!/usr/bin/env bash
# Build .deb and .rpm packages for the WinScrub Linux CLI.
set -euo pipefail

usage() {
  cat <<'EOF'
Usage: build-packages.sh --rid <linux-x64|linux-arm64> --version <version> \
                         --binary <path-to-winscrub> --out-dir <directory>

Builds:
  winscrub_<version>_<amd64|arm64>.deb (+ .sha256)
  winscrub-<version>-1.<x86_64|aarch64>.rpm (+ .sha256)

Requirements: dpkg-deb, rpmbuild and rpm (for metadata validation).
EOF
}

rid=""
version=""
binary=""
out_dir=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --rid)
      rid="${2:-}"
      shift 2
      ;;
    --version)
      version="${2:-}"
      shift 2
      ;;
    --binary)
      binary="${2:-}"
      shift 2
      ;;
    --out-dir)
      out_dir="${2:-}"
      shift 2
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "Unknown argument: $1" >&2
      usage >&2
      exit 2
      ;;
  esac
done

if [[ -z "$rid" || -z "$version" || -z "$binary" || -z "$out_dir" ]]; then
  usage >&2
  exit 2
fi

case "$rid" in
  linux-x64)
    deb_arch="amd64"
    rpm_arch="x86_64"
    ;;
  linux-arm64)
    deb_arch="arm64"
    rpm_arch="aarch64"
    ;;
  *)
    echo "Unsupported --rid '$rid' (expected linux-x64 or linux-arm64)" >&2
    exit 2
    ;;
esac

if [[ ! "$version" =~ ^[0-9]+(\.[0-9]+)*([+~][0-9A-Za-z]+)*$ ]]; then
  echo "Invalid package version '$version' (expected a numeric version such as 0.1.3)" >&2
  exit 2
fi

if [[ ! -f "$binary" ]]; then
  echo "Binary not found: $binary" >&2
  exit 1
fi

for tool in dpkg-deb rpmbuild rpm; do
  if ! command -v "$tool" >/dev/null 2>&1; then
    echo "Required tool not found: $tool" >&2
    exit 1
  fi
done

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
linux_dir="$(cd "$script_dir/.." && pwd)"
# rpmbuild runs its %install script from a temporary build directory, so every
# path embedded in the spec must be absolute.
binary="$(cd "$(dirname "$binary")" && pwd)/$(basename "$binary")"
mkdir -p "$out_dir"
out_dir="$(cd "$out_dir" && pwd)"
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT

# ---------------------------------------------------------------------------
# Debian package
# ---------------------------------------------------------------------------
deb_root="$stage/deb/winscrub"
install -D -m 0755 "$binary" "$deb_root/usr/bin/winscrub"
install -D -m 0644 "$linux_dir/README.md" "$deb_root/usr/share/doc/winscrub/README.md"
install -D -m 0644 "$linux_dir/CHANGELOG.md" "$deb_root/usr/share/doc/winscrub/CHANGELOG.md"
install -D -m 0644 "$linux_dir/LICENSE" "$deb_root/usr/share/doc/winscrub/copyright"
mkdir -p "$deb_root/DEBIAN"
installed_size="$(du -sk "$deb_root/usr" | awk '{print $1}')"

cat > "$deb_root/DEBIAN/control" <<EOF
Package: winscrub
Version: $version
Architecture: $deb_arch
Maintainer: OscarHRT <oscarhrt@users.noreply.github.com>
Installed-Size: $installed_size
Depends: libc6 (>= 2.34), libgcc-s1, libstdc++6, zlib1g, libssl3 | libssl3t64
Section: utils
Priority: optional
Homepage: https://github.com/oscarhrt/WinScrub
Description: disk cleanup utility for Linux
 WinScrub scans selected drives and cleanup categories, shows reclaimable
 space and risk levels, and removes only the items you choose.
 .
 This package provides the winscrub command-line interface.
EOF

deb_name="winscrub_${version}_${deb_arch}.deb"
dpkg-deb --root-owner-group --build "$deb_root" "$out_dir/$deb_name"
dpkg-deb --info "$out_dir/$deb_name" >/dev/null

# ---------------------------------------------------------------------------
# RPM package
# ---------------------------------------------------------------------------
rpm_top="$stage/rpm"
mkdir -p "$rpm_top"/{BUILD,RPMS,SOURCES,SPECS,SRPMS}
spec="$rpm_top/SPECS/winscrub.spec"
changelog_date="$(LC_ALL=C date -u '+%a %b %d %Y')"

cat > "$spec" <<EOF
%global debug_package %{nil}
%global __os_install_post %{nil}

Name: winscrub
Version: $version
Release: 1
Summary: Disk cleanup utility for Linux
License: MIT
URL: https://github.com/oscarhrt/WinScrub
BuildArch: $rpm_arch
AutoReqProv: no
Requires: glibc >= 2.34
Requires: libstdc++
Requires: zlib
Requires: openssl-libs

%description
WinScrub scans selected drives and cleanup categories, shows reclaimable
space and risk levels, and removes only the items you choose.

%prep

%build

%install
install -D -m 0755 "%{_winscrub_binary}" "%{buildroot}/usr/bin/winscrub"
install -D -m 0644 "%{_winscrub_linux_dir}/README.md" "%{buildroot}/usr/share/doc/winscrub/README.md"
install -D -m 0644 "%{_winscrub_linux_dir}/CHANGELOG.md" "%{buildroot}/usr/share/doc/winscrub/CHANGELOG.md"
install -D -m 0644 "%{_winscrub_linux_dir}/LICENSE" "%{buildroot}/usr/share/doc/winscrub/LICENSE"

%files
/usr/bin/winscrub
/usr/share/doc/winscrub/README.md
/usr/share/doc/winscrub/CHANGELOG.md
/usr/share/doc/winscrub/LICENSE

%changelog
* $changelog_date OscarHRT <oscarhrt@users.noreply.github.com> - $version-1
- Release $version
EOF

rpmbuild --quiet -bb \
  --define "_topdir $rpm_top" \
  --define "_winscrub_binary $binary" \
  --define "_winscrub_linux_dir $linux_dir" \
  "$spec"

rpm_name="winscrub-${version}-1.${rpm_arch}.rpm"
built_rpm="$rpm_top/RPMS/${rpm_arch}/${rpm_name}"
if [[ ! -f "$built_rpm" ]]; then
  echo "rpmbuild did not produce $built_rpm" >&2
  exit 1
fi
cp "$built_rpm" "$out_dir/$rpm_name"
rpm -qip "$out_dir/$rpm_name" >/dev/null

# ---------------------------------------------------------------------------
# Per-package checksums
# ---------------------------------------------------------------------------
(
  cd "$out_dir"
  sha256sum "$deb_name" > "$deb_name.sha256"
  sha256sum "$rpm_name" > "$rpm_name.sha256"
  echo "Built packages:"
  echo "  $deb_name"
  echo "  $rpm_name"
)
