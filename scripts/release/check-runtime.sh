#!/bin/sh
# Run from a staged release using the same dotnet executable as the service.
set -eu
if [ "$#" -ne 2 ]; then
    echo "Usage: $0 <staged-release-directory> <absolute-path-to-service-dotnet>" >&2
    exit 64
fi
case "$2" in
    /*) ;;
    *) echo "The service dotnet path must be absolute" >&2; exit 64 ;;
esac
app=$(CDPATH='' cd -- "$1" && pwd)
read -r version mode < "$app/scripts/release/pkcs-binding.txt"
exec "$2" exec --depsfile "$app/Miningcore.deps.json" \
    --runtimeconfig "$app/Miningcore.runtimeconfig.json" \
    "$app/Miningcore.ManagedDependencySmoke.dll" "$version" "$mode"
