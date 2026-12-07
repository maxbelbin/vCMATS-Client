#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
version=${1:-}
output_dir=${2:-"$repo_root/out/installer"}
dotnet_cmd=${DOTNET_CMD:-dotnet}
makensis_cmd=${MAKENSIS_CMD:-makensis}

if [[ ! "$version" =~ ^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$ ]]; then
    printf 'Usage: %s <major.minor.patch> [output-directory]\n' "$0" >&2
    exit 2
fi
IFS=. read -r major minor patch <<< "$version"
if (( major > 65535 || minor > 65535 || patch > 65535 )); then
    printf 'Windows version components must be at most 65535.\n' >&2
    exit 2
fi

for required in "$dotnet_cmd" "$makensis_cmd" zip sha256sum; do
    if ! command -v "$required" >/dev/null; then
        printf 'Required command is unavailable: %s\n' "$required" >&2
        exit 1
    fi
done

mkdir -p -- "$output_dir"
output_dir=$(cd -- "$output_dir" && pwd)
work_dir=$(mktemp -d)
trap 'rm -rf -- "$work_dir"' EXIT
payload_dir="$work_dir/payload"

cd -- "$repo_root"
publish_options=(
    --configuration Release
    --runtime win-x64
    --self-contained true
    --artifacts-path "$work_dir/artifacts"
    -maxcpucount:1
    -p:UseSharedCompilation=false
    "-p:Version=$version"
)

"$dotnet_cmd" publish src/vCMATS.Launcher/vCMATS.Launcher.csproj "${publish_options[@]}" --output "$payload_dir"
"$dotnet_cmd" publish src/vCMATS.Client/vCMATS.Client.csproj "${publish_options[@]}" --output "$payload_dir/Client"
printf '%s\n' "$version" > "$payload_dir/Client/version.txt"
test -s "$payload_dir/vCMATS.Launcher.exe"
test -s "$payload_dir/Client/vCMATS.exe"

(
    cd -- "$payload_dir/Client"
    zip -q -r "$work_dir/vCMATS-win-x64.zip" .
)

"$makensis_cmd" -WX "-DVERSION=$version" "-DPAYLOAD_DIR=$payload_dir" \
    "-DOUT_FILE=$work_dir/vCMATS-Setup-win-x64.exe" tools/installer/windows-x64.nsi

(
    cd -- "$work_dir"
    sha256sum vCMATS-win-x64.zip > vCMATS-win-x64.zip.sha256
)
mv -- "$work_dir/vCMATS-Setup-win-x64.exe" "$work_dir/vCMATS-win-x64.zip" \
    "$work_dir/vCMATS-win-x64.zip.sha256" "$output_dir/"
printf 'Windows setup and release assets built in %s\n' "$output_dir"
