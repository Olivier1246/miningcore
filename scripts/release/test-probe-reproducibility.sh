#!/usr/bin/env bash
# Verify the archived probe against two clean builds at distinct checkout paths.
set -euo pipefail
repo=$(git rev-parse --show-toplevel)
application=$(realpath "$1")
work=$(mktemp -d)
cleanup() {
    for path in "$work/first" "$work/second"; do
        if [[ -f "$path/.git" ]]; then git -C "$repo" worktree remove --force "$path"; fi
    done
    rm -rf -- "$work"
}
trap cleanup EXIT
for name in first second; do
    git -C "$repo" worktree add --quiet --detach "$work/$name" HEAD
    (cd "$work/$name" && python3 scripts/release/run-managed-dependency-smoke.py "$application" --prepare "$work/$name-output")
done
assembly=Miningcore.ManagedDependencySmoke.dll
(cd "$work/first-output" && sha256sum "$assembly") > "$work/expected.sha256"
(cd "$work/second-output" && sha256sum --check "$work/expected.sha256")
(cd "$application" && sha256sum --check "$work/expected.sha256")
cat "$work/expected.sha256"
