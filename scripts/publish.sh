#!/usr/bin/env bash
# Builds the portable Sloperator on Linux: no installer, nothing written outside its own folder.
#
# Default: one trimmed, compressed publish/Sloperator with its native libraries embedded.
# --folder: the classic self-contained folder in publish/Sloperator-linux-x64, handy for debugging.
# --runtime RID: publish for another Linux runtime (default: linux-x64).
# --cli: publish/sloperator-cli instead, the console runner (one task per run, for scripts and AI agents),
#        made the same way; put next to Sloperator, it uses the app's SloperatorData.
set -euo pipefail

runtime="linux-x64"
folder=false
cli=false

usage() {
    cat <<'EOF'
Usage: bash scripts/publish.sh [--runtime RID] [--folder] [--cli]

  -r, --runtime RID  Linux runtime to publish for (default: linux-x64)
  -f, --folder       Make a self-contained folder instead of one executable
  -c, --cli          Publish sloperator-cli, the console runner, instead of the app
  -h, --help         Show this help
EOF
}

while (($#)); do
    case "$1" in
        -r|--runtime)
            if (($# < 2)); then
                echo "$1 needs a runtime identifier." >&2
                exit 2
            fi
            runtime=$2
            shift 2
            ;;
        --runtime=*)
            runtime=${1#*=}
            shift
            ;;
        -f|--folder)
            folder=true
            shift
            ;;
        -c|--cli)
            cli=true
            shift
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            echo "Unknown option: $1" >&2
            usage >&2
            exit 2
            ;;
    esac
done

if [[ -z "$runtime" ]]; then
    echo "The runtime identifier can't be empty." >&2
    exit 2
fi

# The project selects the Linux backend and LINUX constant from the build host, not the target RID.
if [[ $(uname -s) != "Linux" ]]; then
    echo "publish.sh must run on Linux: the app selects its Linux backend at build time." >&2
    exit 1
fi

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project="$root/src/Sloperator.App/Sloperator.App.csproj"
name="Sloperator"
if $cli; then
    project="$root/src/Sloperator.Cli/Sloperator.Cli.csproj"
    name="sloperator-cli"
fi
publish_root="$root/publish"

# The portable SDK in .dev/dotnet when none is installed.
if ! command -v dotnet >/dev/null 2>&1 && [[ -x "$root/.dev/dotnet/dotnet" ]]; then
    export DOTNET_ROOT="$root/.dev/dotnet"
    export PATH="$DOTNET_ROOT:$PATH"
fi
if ! command -v dotnet >/dev/null 2>&1; then
    echo "The .NET 10 SDK is required (dotnet wasn't found)." >&2
    exit 1
fi

publish() {
    local out=$1
    shift
    dotnet publish "$project" -c Release -r "$runtime" --self-contained \
        -p:DebugType=none -o "$out" "$@"
}

if $folder; then
    out="$publish_root/$name-$runtime"
    publish "$out"
    mkdir -p "$out/SloperatorData"
    echo "Portable folder ready: $out"
    exit 0
fi

# Trimming needs code that works without reflection: JSON goes through source-generated contexts
# (SettingsJson, ChatJson); the build lists anything that doesn't as IL2026 warnings.
single_file=(
    -p:PublishSingleFile=true
    -p:IncludeNativeLibrariesForSelfExtract=false
    -p:PublishTrimmed=true
    -p:TrimMode=full
    -p:EnableCompressionInSingleFile=true
)

# 1) Publish once to collect the native libraries left beside the executable. Keep this pass
#    untrimmed and uncompressed, and put its deps.json in staging so the trimmed pass can't reuse it.
stage=$(mktemp -d "${TMPDIR:-/tmp}/sloperator-publish-XXXXXXXX")
trap 'rm -rf "$stage"' EXIT
first="$stage/first"
publish "$first" \
    -p:PublishSingleFile=true \
    -p:IncludeNativeLibrariesForSelfExtract=false \
    "-p:PublishDepsFilePath=$stage/first.deps.json"
payload_dir="$stage/payload"
mkdir -p "$payload_dir"
find "$first" -maxdepth 1 -type f \( -name '*.dll' -o -name '*.so' -o -name '*.dylib' \) \
    -exec cp -t "$payload_dir" -- {} +
packed="$stage/runtime.br"
dotnet run "$root/scripts/pack-runtime.cs" -- "$payload_dir" "$packed"

# 2) Publish again with that payload embedded, and keep only the executable.
second="$stage/second"
publish "$second" "${single_file[@]}" "-p:RuntimePayload=$packed"
mkdir -p "$publish_root"
exe="$publish_root/$name"
cp "$second/$name" "$exe"
chmod +x "$exe"
size=$(stat -c %s "$exe")
printf 'Single-file build ready: %s (%d MB)\n' "$exe" "$(((size + 524288) / 1048576))"
