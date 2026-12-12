#!/usr/bin/env bash
# Offline: isolated HOME, synthetic Git repository, no credentials or provider.
set -euo pipefail
umask 077
app=$(realpath "${1:-.local/agent-ui/linux-x64}")
[[ $(uname -sm) == 'Linux x86_64' && $EUID != 0 && -f "$app/sensei-agent.dll" ]]
tmp=$(mktemp -d "$HOME/.sensei-smoke.XXXXXXXX")
export HOME="$tmp" DOTNET_CLI_HOME="$tmp"
unset XDG_CONFIG_HOME XDG_DATA_HOME
cleanup() {
  if [[ -n ${pid:-} ]]; then kill "$pid" 2>/dev/null || :; wait "$pid" || :; fi
  rm -rf -- "$tmp"
}
trap cleanup EXIT
run() { bash "$app/sensei-agent" "$@"; }
deny() {
  local code=$1
  shift
  if run "$@" >"$tmp/err" 2>&1; then echo "Unexpected success ($code)" >&2; exit 1; fi
  grep -qx "$code" "$tmp/err" || { echo "Expected $code" >&2; exit 1; }
}
git init -q "$tmp/repo"
deny linux_storage_not_initialized auth status
deny state_directory_inside_repository linux-init --state-dir "$tmp/repo/state"
run linux-init
deny linux_storage_already_exists linux-init
key="$HOME/.config/sensei-agent/storage.key"
state="$HOME/.local/share/sensei-agent"
[[ $(stat -c %a "$key") == 600 && $(stat -c %a "$state") == 700 ]]
run auth logout >/dev/null
run auth status | grep -q '"signedIn": false'
record="$state/connection.protected"
! grep -a -q '"connection"' "$record"
cp "$record" "$tmp/original"
run auth logout >/dev/null
if cmp -s "$record" "$tmp/original"; then exit 1; fi
printf x >> "$record"
deny state_unreadable auth status
cp "$tmp/original" "$record"
chmod 0644 "$key"
deny linux_storage_file_unsafe auth status
chmod 0600 "$key"
mv "$key" "$tmp/original-key"
deny linux_storage_not_initialized auth status
ln -s "$tmp/original-key" "$key"
deny linux_storage_file_unsafe auth status
unlink "$key"
head -c 32 /dev/urandom > "$key"
deny linux_storage_unreadable auth status
mv -f "$tmp/original-key" "$key"
chmod 0755 "$state"
deny linux_storage_directory_unsafe auth status
chmod 0700 "$state"
echo 'PASS encrypted state, restart, nonce, wrong and missing key, permissions, symlink and tamper checks'
bash "$app/sensei-agent" ui --repository "$tmp/repo" --no-browser >"$tmp/start" 2>&1 &
pid=$!
for ((i=0; i<150; i++)); do
  grep -q '#launch=' "$tmp/start" && break
  kill -0 "$pid"
  sleep .1
done
url=$(sed -n 's/^Sensei++ local agent: //p' "$tmp/start")
[[ $url =~ ^http://127\.0\.0\.1:[0-9]+$ ]]
code=$(sed -n 's/.*#launch=//p' "$tmp/start")
[[ -n $code ]]
curl -fsS "$url/" -o "$tmp/index"
asset=$(sed -n 's/.*src="\(\/assets\/[^"]*\.js\)".*/\1/p' "$tmp/index" | head -1)
[[ -n $asset ]]
curl -fsS "$url$asset" -o "$tmp/js"
[[ $(curl -sS -o /dev/null -w '%{http_code}' "$url/api/v1/session") == 401 ]]
bootstrap() {
  printf '{"code":"%s"}' "$code" | curl -sS -H "Origin: $url" -H 'Content-Type: application/json' --data-binary @- "$url/api/v1/bootstrap" "$@"
}
bootstrap -f -o "$tmp/result"
session=$(sed -n 's/.*"token":"\([^"]*\)".*/\1/p' "$tmp/result")
[[ -n $session && $(bootstrap -o /dev/null -w '%{http_code}') == 401 ]]
printf 'X-Sensei-Session: %s\n' "$session" | curl -fsS -H @- "$url/api/v1/session" -o "$tmp/session"
grep -Fq "$tmp/repo" "$tmp/session"
echo 'PASS Linux runtime, loopback, bundled browser assets, single-use bootstrap and repository-scoped session'
