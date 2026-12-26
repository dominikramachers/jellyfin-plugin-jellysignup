#!/usr/bin/env bash
# Legt testresults/ als einzigen Commit im Zweig "testresults" ab.
set -euo pipefail
[ -d testresults ] || exit 0
work=$(mktemp -d)
cp -r testresults/. "$work"/
cd "$work"
git init -q -b testresults
git config user.name "github-actions[bot]"
git config user.email "41898282+github-actions[bot]@users.noreply.github.com"
git add -A
git commit -qm "Testergebnis ${GITHUB_SHA:-lokal}"
git push -qf "https://x-access-token:${GITHUB_TOKEN:-$(git -C "$GITHUB_WORKSPACE" config --get http.https://github.com/.extraheader | awk '{print $3}' | base64 -d | cut -d: -f2)}@github.com/${GITHUB_REPOSITORY}.git" testresults
