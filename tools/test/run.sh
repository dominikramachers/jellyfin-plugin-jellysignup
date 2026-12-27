#!/usr/bin/env bash
# Baut das Plugin, startet ein Wegwerf-Jellyfin samt Seerr und Testpostfach und spielt den ganzen Ablauf durch.
# Braucht: docker, dotnet 10, node 22, unzip. Belegt die Ports 8096, 5055, 1025, 8025 und 9999.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
cd "$ROOT"
OUT="$ROOT/testresults"
rm -rf "$OUT"; mkdir -p "$OUT"
WORK=$(mktemp -d)
chmod 755 "$WORK"
echo "# Testlauf" > "$OUT/report.md"

cleanup() {
  code=$?
  for c in jsu-jellyfin jsu-seerr; do
    docker logs "$c" > "$OUT/$c.full.log" 2>&1 || true
    grep -iE 'jellysignup|\[ERR\]|\[FTL\]|error' "$OUT/$c.full.log" | tail -n 150 > "$OUT/$c.log" || true
    rm -f "$OUT/$c.full.log"
  done
  docker rm -f jsu-jellyfin jsu-seerr jsu-mail >/dev/null 2>&1 || true
  echo "" >> "$OUT/report.md"
  echo "Exit-Code: $code" >> "$OUT/report.md"
}
trap cleanup EXIT

echo "== Plugin bauen"
dotnet publish Jellyfin.Plugin.JellySignup/Jellyfin.Plugin.JellySignup.csproj -c Release -o "$WORK/publish" > "$OUT/build.log" 2>&1 \
  || { grep -E 'error' "$OUT/build.log" | head -20 >> "$OUT/report.md"; exit 1; }

plugins="$WORK/config/plugins"
mkdir -p "$plugins/JellySignup_0.0.0.0" "$WORK/cache" "$WORK/seerr"
for dll in Jellyfin.Plugin.JellySignup MailKit MimeKit BouncyCastle.Cryptography System.Security.Cryptography.Pkcs; do
  [ -f "$WORK/publish/$dll.dll" ] && cp "$WORK/publish/$dll.dll" "$plugins/JellySignup_0.0.0.0/"
done
chmod 777 "$WORK/seerr"

echo "== Fremde Plugins holen"
node tools/test/fetch-plugins.mjs "$plugins" | tee -a "$OUT/report.md"

echo "== Container starten"
TAG=12
for t in 12.4 12; do
  if docker pull -q "jellyfin/jellyfin:$t" >/dev/null 2>&1; then TAG=$t; break; fi
done
echo "Jellyfin-Image: $TAG" >> "$OUT/report.md"
docker run -d --name jsu-mail --network host axllent/mailpit >/dev/null
docker run -d --name jsu-jellyfin --network host -v "$WORK/config:/config" -v "$WORK/cache:/cache" "jellyfin/jellyfin:$TAG" >/dev/null
docker run -d --name jsu-seerr --network host -e TZ=Europe/Berlin -v "$WORK/seerr:/app/config" ghcr.io/seerr-team/seerr:latest >/dev/null

echo "== Ablauf prüfen"
cd tools/test
npm install --no-audit --no-fund --silent
npx playwright install --with-deps chromium > "$OUT/playwright.log" 2>&1
status=0
OUT="$OUT" node e2e.mjs || status=$?
OUT="$OUT" node extra.mjs || status=$?
OUT="$OUT" node header.mjs || status=$?
exit $status
