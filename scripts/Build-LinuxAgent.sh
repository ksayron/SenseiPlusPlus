#!/usr/bin/env bash
# Build on an x86-64 Linux development machine. Transfer only the tarball.
set -euo pipefail
umask 077
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
[[ $(uname -sm) == "Linux x86_64" ]] || { echo 'Expected Linux x86_64.' >&2; exit 1; }
out="$PWD/.local/agent-ui"
mkdir -p "$out"
stage=$(mktemp -d "$out/build.XXXXXXXX")
trap 'rm -rf -- "$stage"' EXIT
npm --prefix agent-client ci --ignore-scripts --no-audit
npm --prefix agent-client run build
(
  cd agent-spp
  dotnet restore src/Sensei.LocalAgent.Cli --locked-mode --disable-parallel
  dotnet publish src/Sensei.LocalAgent.Cli -c Release --no-restore --no-self-contained \
    -p:UseAppHost=false -p:DebugType=None -m:1 -o "$stage/linux-x64"
)
test -s "$stage/linux-x64/agent-ui/index.html"
install -m 700 scripts/sensei-agent "$stage/linux-x64/sensei-agent"
install -m 600 agent-spp/Linux.md "$stage/linux-x64/README.md"
install -m 700 scripts/Test-LinuxAgent.sh "$stage/linux-x64/test.sh"
tar -czf "$stage/sensei-agent-linux-x64.tar.gz" -C "$stage" linux-x64
mv "$stage/sensei-agent-linux-x64.tar.gz" "$out/"
echo "Created $out/sensei-agent-linux-x64.tar.gz"
