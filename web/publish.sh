#!/usr/bin/env bash
set -euo pipefail
# Only static, tested build output goes to the private Vercel Git project.
# This key cannot write the source repository or access the Vercel account.
test -n "${PAIN_TAXI_WEB_KEY:-}" || { echo 'Missing web deployment key'; exit 1; }
test -s web/dist/index.html && test -s web/dist/game/map.glb || exit 1
target="preview-${GITHUB_REF_NAME//\//-}"
if [[ "$GITHUB_REF" == refs/heads/master ]]; then target=main; fi
git check-ref-format --branch "$target"
head=$(git ls-remote origin "$GITHUB_REF" | cut -f1 | head -1)
if [[ "$head" != "$GITHUB_SHA" ]]; then echo "Superseded by $head"; exit 0; fi
tmp=$(mktemp -d)
trap 'rm -f "$tmp/key" "$tmp/known_hosts"' EXIT
umask 077
printf '%s\n' "$PAIN_TAXI_WEB_KEY" > "$tmp/key"
unset PAIN_TAXI_WEB_KEY
curl -fsSL --retry 3 https://api.github.com/meta | jq -r '.ssh_keys[] | "github.com "+.' > "$tmp/known_hosts"
export GIT_SSH_COMMAND="ssh -i $tmp/key -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -o UserKnownHostsFile=$tmp/known_hosts"
cd web/dist
git init -q -b "$target"
git remote add publish git@github.com:H-H-E/pain-taxi-web-builds.git
if git ls-remote --exit-code publish "refs/heads/$target" >/dev/null; then
  git fetch -q --depth=1 publish "refs/heads/$target"
  git reset --mixed FETCH_HEAD
fi
git add -f --all .
git -c user.name=H-H-E -c user.email=59151492+H-H-E@users.noreply.github.com commit -qm "PAIN TAXI $GITHUB_SHA"
git push publish "HEAD:refs/heads/$target"

if [[ "$target" == main ]]; then
  for retry in {1..48}; do
    if curl -fsSL "https://pain-taxi.vercel.app/release.json?build=$GITHUB_SHA" | jq -e --arg sha "$GITHUB_SHA" '.commit==$sha' >/dev/null; then
      echo "Verified https://pain-taxi.vercel.app at $GITHUB_SHA"
      exit 0
    fi
    sleep 5
  done
  echo "::error::Vercel did not serve the expected revision"
  exit 1
fi
