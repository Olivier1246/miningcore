#!/usr/bin/env bash

set -euo pipefail

repository_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
work_dir=$(mktemp -d)

cleanup() {
  rm -rf -- "$work_dir"
}
trap cleanup EXIT

mkdir -p "$work_dir/bin"

cat > "$work_dir/bin/sudo" <<'SH'
#!/usr/bin/env sh
set -eu

printf 'sudo %s\n' "$*" >> "$MININGCORE_HELPER_TEST_TRACE"
counter_file="$MININGCORE_HELPER_TEST_STATE/sudo"
counter=0
resolved_command=

if [ -f "$counter_file" ]; then
  counter=$(cat "$counter_file")
fi

counter=$((counter + 1))
printf '%s\n' "$counter" > "$counter_file"

if [ "${MININGCORE_HELPER_FAIL_TOOL:-}" = sudo ] &&
    [ "${MININGCORE_HELPER_FAIL_CALL:-0}" -eq "$counter" ]; then
  exit 42
fi

resolved_command=$(command -v "$1" 2>/dev/null || true)

case "$resolved_command" in
  "$MININGCORE_HELPER_TEST_BIN"/*) ;;
  *)
    printf 'unstubbed-privileged %s\n' "$1" >> "$MININGCORE_HELPER_TEST_TRACE"
    echo "Un-stubbed privileged command in helper test: $1" >&2
    exit 90
    ;;
esac

"$@"
SH

cat > "$work_dir/bin/wget" <<'SH'
#!/usr/bin/env sh
set -eu

printf 'wget %s\n' "$*" >> "$MININGCORE_HELPER_TEST_TRACE"
counter_file="$MININGCORE_HELPER_TEST_STATE/wget"
counter=0

if [ -f "$counter_file" ]; then
  counter=$(cat "$counter_file")
fi

counter=$((counter + 1))
printf '%s\n' "$counter" > "$counter_file"

if [ "${MININGCORE_HELPER_FAIL_TOOL:-}" = wget ] &&
    [ "${MININGCORE_HELPER_FAIL_CALL:-0}" -eq "$counter" ]; then
  exit 42
fi

output=

while [ "$#" -gt 0 ]; do
  if [ "$1" = -O ]; then
    output=$2
    shift 2
  else
    shift
  fi
done

test -n "$output"
: > "$output"
SH

cat > "$work_dir/bin/rm" <<'SH'
#!/usr/bin/env sh
set -eu

printf 'rm %s\n' "$*" >> "$MININGCORE_HELPER_TEST_TRACE"
counter_file="$MININGCORE_HELPER_TEST_STATE/rm"
counter=0

if [ -f "$counter_file" ]; then
  counter=$(cat "$counter_file")
fi

counter=$((counter + 1))
printf '%s\n' "$counter" > "$counter_file"

if [ "${MININGCORE_HELPER_FAIL_TOOL:-}" = rm ] &&
    [ "${MININGCORE_HELPER_FAIL_CALL:-0}" -eq "$counter" ]; then
  exit 42
fi

exec /bin/rm "$@"
SH

for tool in apt-get add-apt-repository dpkg; do
  cat > "$work_dir/bin/$tool" <<'SH'
#!/usr/bin/env sh
set -eu

printf '%s %s\n' "${0##*/}" "$*" >> "$MININGCORE_HELPER_TEST_TRACE"
SH
done

cat > "$work_dir/bin/git" <<'SH'
#!/usr/bin/env sh
set -eu

printf 'git %s\n' "$*" >> "$MININGCORE_HELPER_TEST_TRACE"
exit 1
SH

cat > "$work_dir/bin/dotnet" <<'SH'
#!/usr/bin/env sh
set -eu

printf 'dotnet %s\n' "$*" >> "$MININGCORE_HELPER_TEST_TRACE"

case "${1:-}" in
  --version)
    if [ -n "${MININGCORE_HELPER_EXPECT_ROOT:-}" ]; then
      test "$PWD" = "$MININGCORE_HELPER_EXPECT_ROOT"
    fi
    if [ -n "${MININGCORE_HELPER_RESOLVER_STATUS:-}" ]; then
      echo 'A compatible .NET SDK was not found.' >&2
      exit "$MININGCORE_HELPER_RESOLVER_STATUS"
    fi
    printf '%s\n' "${MININGCORE_HELPER_SDK_VERSION:-10.0.405}"
    ;;
  --list-runtimes)
    printf 'Microsoft.NETCore.App %s [/usr/lib/dotnet/shared/Microsoft.NETCore.App]\n' "${MININGCORE_HELPER_CORE_VERSION:-10.0.16}"
    printf 'Microsoft.AspNetCore.App %s [/usr/lib/dotnet/shared/Microsoft.AspNetCore.App]\n' "${MININGCORE_HELPER_ASPNET_VERSION:-10.0.16}"
    ;;
  --list-sdks)
    printf '%s [/usr/lib/dotnet/sdk]\n' "${MININGCORE_HELPER_SDK_VERSION:-10.0.405}"
    if [ -n "${MININGCORE_HELPER_EXTRA_SDK:-}" ]; then
      printf '%s [/usr/lib/dotnet/sdk]\n' "$MININGCORE_HELPER_EXTRA_SDK"
    fi
    ;;
  msbuild)
    test "$*" = 'msbuild src/Miningcore/Miningcore.csproj -nologo -verbosity:quiet -target:RequireServicedNuGetSdk'
    if [ -n "${MININGCORE_HELPER_MSBUILD_ERROR:-}" ]; then
      echo "Directory.Build.targets: error $MININGCORE_HELPER_MSBUILD_ERROR: fixture" >&2
      exit 1
    fi
    ;;
  --info)
    printf '.NET SDK %s (Ubuntu fixture)\n' "${MININGCORE_HELPER_SDK_VERSION:-10.0.405}"
    ;;
  publish)
    if [ "${LC_ALL:-}" != C ] || [ "${DOTNET_CLI_UI_LANGUAGE:-}" != en ]; then
      echo 'dotnet publish was not forced to stable English diagnostics' >&2
      exit 91
    fi

    if [ "${MININGCORE_HELPER_FAIL_PUBLISH:-}" = 1 ]; then
      echo 'injected dotnet publish failure' >&2
      exit 42
    fi

    build_log=
    explicit_terminal_logger=false

    for argument in "$@"; do
      case "$argument" in
        --tl|--tl:*|--terminalLogger|--terminalLogger:*)
          explicit_terminal_logger=true
          ;;
        -flp:LogFile=*)
          build_log=${argument#-flp:LogFile=}
          build_log=${build_log%%;*}
          ;;
      esac
    done

    if [ "$explicit_terminal_logger" = true ] || [ -z "$build_log" ]; then
      echo 'dotnet publish did not receive the automatic terminal/private-log contract' >&2
      exit 92
    fi

    if [ "${MININGCORE_HELPER_EXPECT_TERMINAL_LOGGER_OFF:-}" = 1 ] &&
        [ "${MSBUILDTERMINALLOGGER:-}" != off ]; then
      echo 'dotnet publish did not preserve the terminal-logger opt-out' >&2
      exit 93
    fi

    if [ "${MININGCORE_HELPER_SKIP_BUILD_LOG:-}" != 1 ]; then
      printf '%s\n' \
        'cc -g -Wall -c -fPIC fixture.c -o fixture.o' > "$build_log"

      if [ "${MININGCORE_HELPER_EMIT_WARNING:-}" = 1 ]; then
        echo 'fixture.c:1:1: warning: injected compiler warning' >> "$build_log"
      fi
    fi

    echo 'Direct dotnet fixture output'
    ;;
  *)
    exit 1
    ;;
esac
SH

cat > "$work_dir/bin/readlink" <<'SH'
#!/usr/bin/env sh
set -eu

test "${1:-}" = -f
test -n "${2:-}"
printf '%s\n' "${MININGCORE_HELPER_PRIVATE_HOST:-/usr/lib/dotnet/dotnet}"
SH

cat > "$work_dir/bin/dpkg-query" <<'SH'
#!/usr/bin/env sh
set -eu

case "$*" in
  '-S /usr/lib/dotnet/dotnet')
    printf '%s\n' 'dotnet-host-10.0: /usr/lib/dotnet/dotnet'
    ;;
  '-S '*)
    exit "${MININGCORE_HELPER_PACKAGE_STATUS:-1}"
    ;;
  *'${Status}'*'dotnet-sdk-10.0')
    printf '%s\n' 'install ok installed'
    ;;
  *'${Maintainer}'*)
    printf '%s\n' 'Ubuntu Developers <ubuntu-devel-discuss@lists.ubuntu.com>'
    ;;
  *)
    echo "Unexpected dpkg-query fixture call: $*" >&2
    exit 1
    ;;
esac
SH

chmod +x "$work_dir/bin/"*

# Exercise the actual preflight with isolated host inventories, including the
# deliberate private-SDK selection used while Canonical servicing packages lag.
check_sdk() {
  local expected=$1
  shift
  local status=0
  env PATH="$work_dir/bin:$PATH" MININGCORE_HELPER_TEST_TRACE="$work_dir/sdk-trace" \
    "$@" bash "$repository_root/scripts/release/verify-ubuntu-dotnet-sdk.sh" \
    > "$work_dir/sdk-output" 2>&1 || status=$?
  if [[ "$status" -ne "$expected" ]]; then
    cat "$work_dir/sdk-output" >&2
    echo "SDK preflight returned $status; expected $expected" >&2
    exit 1
  fi
}

check_sdk 0
(cd "$work_dir" && check_sdk 0 MININGCORE_HELPER_EXPECT_ROOT="$repository_root" MININGCORE_HELPER_SDK_VERSION=10.0.116)
check_sdk 78 MININGCORE_HELPER_SDK_VERSION=10.0.115 MININGCORE_HELPER_RESOLVER_STATUS=155
grep -Fq 'Wait for serviced Canonical packages' "$work_dir/sdk-output"
check_sdk 78 MININGCORE_HELPER_EXTRA_SDK=10.0.116 MININGCORE_HELPER_SDK_VERSION=10.0.303 MININGCORE_HELPER_MSBUILD_ERROR=MCSDK001
grep -Fq 'Wait for serviced Canonical packages' "$work_dir/sdk-output"
check_sdk 1 MININGCORE_HELPER_RESOLVER_STATUS=42
check_sdk 1 MININGCORE_HELPER_MSBUILD_ERROR=MSB1009
check_sdk 0 MININGCORE_HELPER_CORE_VERSION=10.0.17 MININGCORE_HELPER_ASPNET_VERSION=10.0.17
for setting in MININGCORE_HELPER_CORE_VERSION MININGCORE_HELPER_ASPNET_VERSION; do
  for version in 10.0.15 9.0.99 11.0.0 10.0.16-preview.1; do
    check_sdk 78 "$setting=$version"
    grep -Fq 'Wait for serviced Canonical packages' "$work_dir/sdk-output"
  done
done
check_sdk 1 MININGCORE_HELPER_PRIVATE_HOST="$work_dir/bin/dotnet"
check_sdk 1 MININGCORE_PRIVATE_DOTNET_ROOT=/usr/lib/dotnet
check_sdk 0 MININGCORE_HELPER_PRIVATE_HOST="$work_dir/bin/dotnet" \
  MININGCORE_PRIVATE_DOTNET_ROOT="$work_dir/bin"
check_sdk 78 MININGCORE_HELPER_PRIVATE_HOST="$work_dir/bin/dotnet" \
  MININGCORE_PRIVATE_DOTNET_ROOT="$work_dir/bin" MININGCORE_HELPER_ASPNET_VERSION=10.0.15
check_sdk 1 MININGCORE_HELPER_PRIVATE_HOST="$work_dir/bin/dotnet" \
  MININGCORE_PRIVATE_DOTNET_ROOT="$work_dir/bin" MININGCORE_HELPER_SDK_VERSION=11.0.100

for version in 10.0.115 10.0.404 10.0.9 10.0.406-preview.1; do
  check_sdk 1 MININGCORE_HELPER_PRIVATE_HOST="$work_dir/bin/dotnet" \
    MININGCORE_PRIVATE_DOTNET_ROOT="$work_dir/bin" MININGCORE_HELPER_SDK_VERSION="$version"
done
check_sdk 0 MININGCORE_HELPER_PRIVATE_HOST="$work_dir/bin/dotnet" \
  MININGCORE_PRIVATE_DOTNET_ROOT="$work_dir/bin" MININGCORE_HELPER_SDK_VERSION=10.0.406
for package_status in 0 2; do
  check_sdk 1 MININGCORE_HELPER_PRIVATE_HOST="$work_dir/bin/dotnet" \
    MININGCORE_PRIVATE_DOTNET_ROOT="$work_dir/bin" MININGCORE_HELPER_PACKAGE_STATUS="$package_status"
done

# Run the real sentinel with a disposable verifier, never the machine's packages.
# Inherited private selection must be removed before checking the default route.
sentinel_dir="$work_dir/sentinel"
mkdir -p "$sentinel_dir"
cp "$repository_root/scripts/release/check-canonical-servicing.sh" "$sentinel_dir/"
cat > "$sentinel_dir/verify-ubuntu-dotnet-sdk.sh" <<'SH'
#!/bin/bash
set -eu
test -z "${MININGCORE_PRIVATE_DOTNET_ROOT:-}${DOTNET_ROOT:-}${DOTNET_ROOT_X64:-}${DOTNET_HOST_PATH:-}${DOTNET_ROLL_FORWARD:-}"
test "$PATH" = /usr/bin:/bin
echo "${MININGCORE_SENTINEL_TEST_MESSAGE:-}"
exit "$MININGCORE_SENTINEL_TEST_STATUS"
SH
for status in 0 1 78; do
  result=0
  MININGCORE_PRIVATE_DOTNET_ROOT=ignored DOTNET_ROOT=ignored DOTNET_ROOT_X64=ignored \
    DOTNET_HOST_PATH=ignored DOTNET_ROLL_FORWARD=ignored \
    MININGCORE_SENTINEL_TEST_STATUS="$status" \
    MININGCORE_SENTINEL_TEST_MESSAGE='Wait for serviced Canonical packages' \
    bash "$sentinel_dir/check-canonical-servicing.sh" > "$work_dir/sentinel-output" 2>&1 || result=$?
  if [[ "$status" -eq 78 ]]; then
    test "$result" -eq 0
  else
    test "$result" -ne 0
  fi
  if [[ "$status" -eq 0 ]]; then
    grep -Fq 'Canonical caught up' "$work_dir/sentinel-output"
  fi
done
if MININGCORE_SENTINEL_TEST_STATUS=78 MININGCORE_SENTINEL_TEST_MESSAGE=unexpected \
    bash "$sentinel_dir/check-canonical-servicing.sh" > "$work_dir/sentinel-output" 2>&1; then
  echo 'Sentinel accepted an unclassified configuration failure' >&2
  exit 1
fi

unstubbed_trace="$work_dir/unstubbed-trace"
unstubbed_state="$work_dir/unstubbed-state"
mkdir -p "$unstubbed_state"

set +e
PATH="$work_dir/bin:$PATH" \
  MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
  MININGCORE_HELPER_TEST_STATE="$unstubbed_state" \
  MININGCORE_HELPER_TEST_TRACE="$unstubbed_trace" \
  sudo miningcore-unexpected-privileged-command > /dev/null 2>&1
unstubbed_status=$?
set -e

if [[ "$unstubbed_status" -ne 90 ]]; then
  echo "Un-stubbed privileged command did not fail with the fixture boundary status" >&2
  exit 1
fi

if ! grep -Fxq 'unstubbed-privileged miningcore-unexpected-privileged-command' \
    "$unstubbed_trace"; then
  echo "Un-stubbed privileged command did not emit the expected boundary trace" >&2
  cat "$unstubbed_trace" >&2
  exit 1
fi

helpers=(
  build-debian-12.sh
  build-ubuntu-22.04.sh
  build-ubuntu-24.04.sh
  build-ubuntu-26.04.sh
)

assert_fail_closed() {
  local helper=$1
  local sandbox=$2
  local publish_dir=$3
  local trace=$4
  local state=$5
  local output=$6
  local fail_tool=$7
  local fail_call=$8
  local status

  : > "$trace"
  [[ -d "$state" ]] || {
    echo "Source-helper fixture state directory is missing" >&2
    exit 1
  }
  /bin/rm -f -- "$state"/*

  set +e
  (
    cd "$sandbox"
    PATH="$work_dir/bin:$PATH" \
      MININGCORE_HELPER_FAIL_TOOL="$fail_tool" \
      MININGCORE_HELPER_FAIL_CALL="$fail_call" \
      MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
      MININGCORE_HELPER_TEST_STATE="$state" \
      MININGCORE_HELPER_TEST_TRACE="$trace" \
      bash "$helper" "$publish_dir"
  ) > "$output" 2>&1
  status=$?
  set -e

  if [[ "$status" -eq 0 ]]; then
    echo "$helper reported success after $fail_tool call $fail_call failed" >&2
    cat "$output" >&2
    exit 1
  fi

  if grep -Fq 'unstubbed-privileged ' "$trace"; then
    echo "$helper reached an un-stubbed privileged command" >&2
    cat "$trace" >&2
    exit 1
  fi

  if grep -Fq 'dotnet publish ' "$trace"; then
    echo "$helper attempted to publish after $fail_tool call $fail_call failed" >&2
    cat "$trace" >&2
    exit 1
  fi
}

for helper in "${helpers[@]}"; do
  sandbox="$work_dir/${helper%.sh}"
  trace="$sandbox/trace"
  output="$sandbox/output"
  publish_dir="$sandbox/published"
  state="$sandbox/state"

  mkdir -p "$sandbox/src/Miningcore" "$sandbox/scripts/release" "$state"
  cp "$repository_root/scripts/release/"{release-version.ere,read-release-version-pattern.sh} "$sandbox/scripts/release/"
  cp "$repository_root/$helper" "$sandbox/$helper"
  cp "$repository_root/scripts/release/source-build-identity.sh" \
    "$sandbox/scripts/release/source-build-identity.sh"
  cp "$repository_root/scripts/release/assert-warning-free-build.sh" \
    "$sandbox/scripts/release/assert-warning-free-build.sh"
  cp "$repository_root/scripts/release/audit-source-build-warnings.sh" \
    "$sandbox/scripts/release/audit-source-build-warnings.sh"
  cp "$repository_root/scripts/release/run-warning-audited-dotnet.sh" \
    "$sandbox/scripts/release/run-warning-audited-dotnet.sh"
  cp "$repository_root/scripts/release/verify-ubuntu-dotnet-sdk.sh" \
    "$sandbox/scripts/release/verify-ubuntu-dotnet-sdk.sh"
  cp "$repository_root/src/Miningcore/RuntimeDependencyPolicy.props" \
    "$sandbox/src/Miningcore/RuntimeDependencyPolicy.props"
  # This harness stubs publish. The source-build jobs execute the real installed probe.
  cat > "$sandbox/scripts/release/run-managed-dependency-smoke.py" <<'PY'
import os
import sys
from pathlib import Path

if len(sys.argv) != 3 or sys.argv[2] != "--install":
    sys.exit("Expected the operator preflight installation after publish")
with Path(os.environ["MININGCORE_HELPER_TEST_TRACE"]).open("a") as trace:
    print("install preflight", sys.argv[1], file=trace)
PY

  bash -n "$sandbox/$helper"

  set +e
  (
    cd "$sandbox"
    PATH="$work_dir/bin:$PATH" \
      MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
      MININGCORE_HELPER_TEST_STATE="$state" \
      MININGCORE_HELPER_TEST_TRACE="$trace" \
      bash "$helper" "$publish_dir"
  ) > "$output" 2>&1
  status=$?
  set -e

  if [[ "$status" -ne 0 ]]; then
    echo "$helper failed during its hermetic success run with status $status" >&2
    cat "$output" >&2
    exit 1
  fi

  if ! grep -Fq "dotnet publish -c Release --framework net10.0 -o $publish_dir" \
      "$trace"; then
    echo "$helper did not reach the expected dotnet publish boundary" >&2
    cat "$trace" >&2
    exit 1
  fi
  if [[ $helper == build-ubuntu-* ]]; then
    grep -Fxq "install preflight $publish_dir" "$trace"
  fi

  if grep -Eq -- '--(tl|terminalLogger)(:|[[:space:]]|$)' "$trace" ||
      ! grep -Eq -- '-flp:LogFile=[^;]+;Verbosity=normal;Encoding=UTF-8' "$trace"; then
    echo "$helper did not preserve automatic terminal selection with a separate warning log" >&2
    cat "$trace" >&2
    exit 1
  fi

  if ! grep -Fq 'Direct dotnet fixture output' "$output"; then
    echo "$helper did not preserve direct terminal output" >&2
    cat "$output" >&2
    exit 1
  fi

  if grep -Fq 'cc -g -Wall -c -fPIC fixture.c -o fixture.o' "$output"; then
    echo "$helper replayed private native compiler detail during a clean build" >&2
    cat "$output" >&2
    exit 1
  fi

  if grep -Eq '2>&1[[:space:]]*\|[[:space:]]*tee' "$sandbox/$helper"; then
    echo "$helper still redirects dotnet output through tee" >&2
    exit 1
  fi

  if grep -Fq 'unstubbed-privileged ' "$trace"; then
    echo "$helper reached an un-stubbed privileged command" >&2
    cat "$trace" >&2
    exit 1
  fi

  : > "$trace"
  /bin/rm -f -- "$state"/*
  set +e
  (
    cd "$sandbox"
    PATH="$work_dir/bin:$PATH" \
      MSBUILDTERMINALLOGGER=off \
      MININGCORE_HELPER_EXPECT_TERMINAL_LOGGER_OFF=1 \
      MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
      MININGCORE_HELPER_TEST_STATE="$state" \
      MININGCORE_HELPER_TEST_TRACE="$trace" \
      bash "$helper" "$publish_dir"
  ) > "$output" 2>&1
  opt_out_status=$?
  set -e

  if [[ "$opt_out_status" -ne 0 ]]; then
    echo "$helper did not respect MSBUILDTERMINALLOGGER=off" >&2
    cat "$output" >&2
    exit 1
  fi

  if grep -Eq -- '--(tl|terminalLogger)(:|[[:space:]]|$)' "$trace"; then
    echo "$helper overrode MSBUILDTERMINALLOGGER=off on the command line" >&2
    cat "$trace" >&2
    exit 1
  fi

  : > "$trace"
  [[ -d "$state" ]] || {
    echo "Source-helper fixture state directory is missing" >&2
    exit 1
  }
  /bin/rm -f -- "$state"/*
  set +e
  (
    cd "$sandbox"
    PATH="$work_dir/bin:$PATH" \
      MININGCORE_HELPER_EMIT_WARNING=1 \
      MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
      MININGCORE_HELPER_TEST_STATE="$state" \
      MININGCORE_HELPER_TEST_TRACE="$trace" \
      bash "$helper" "$publish_dir"
  ) > "$output" 2>&1
  status=$?
  set -e

  if [[ "$status" -eq 0 ]]; then
    echo "$helper accepted an injected compiler warning" >&2
    cat "$output" >&2
    exit 1
  fi

  if ! grep -Fq 'Build emitted compiler or build-system warnings:' "$output"; then
    echo "$helper did not report its warning-audit failure" >&2
    cat "$output" >&2
    exit 1
  fi

  : > "$trace"
  [[ -d "$state" ]] || {
    echo "Source-helper fixture state directory is missing" >&2
    exit 1
  }
  /bin/rm -f -- "$state"/*
  (
    cd "$sandbox"
    PATH="$work_dir/bin:$PATH" \
      MININGCORE_ALLOW_BUILD_WARNINGS=1 \
      MININGCORE_HELPER_EMIT_WARNING=1 \
      MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
      MININGCORE_HELPER_TEST_STATE="$state" \
      MININGCORE_HELPER_TEST_TRACE="$trace" \
      bash "$helper" "$publish_dir"
  ) > "$output" 2>&1

  if ! grep -Fq 'Do not use this artifact for a release' "$output"; then
    echo "$helper did not identify its warning override as unsuitable for release" >&2
    cat "$output" >&2
    exit 1
  fi

  : > "$trace"
  /bin/rm -f -- "$state"/*
  set +e
  (
    cd "$sandbox"
    PATH="$work_dir/bin:$PATH" \
      MININGCORE_HELPER_SKIP_BUILD_LOG=1 \
      MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
      MININGCORE_HELPER_TEST_STATE="$state" \
      MININGCORE_HELPER_TEST_TRACE="$trace" \
      bash "$helper" "$publish_dir"
  ) > "$output" 2>&1
  missing_log_status=$?
  set -e

  if [[ "$missing_log_status" -ne 70 ]] ||
      ! grep -Fq 'did not produce its private log' "$output"; then
    echo "$helper did not fail closed when MSBuild omitted its private log" >&2
    cat "$output" >&2
    exit 1
  fi

  if grep -Fq -- '-flp:LogFile=' "$output"; then
    echo "$helper exposed its private warning-log path" >&2
    cat "$output" >&2
    exit 1
  fi

  : > "$trace"
  /bin/rm -f -- "$state"/*
  set +e
  (
    cd "$sandbox"
    PATH="$work_dir/bin:$PATH" \
      MININGCORE_HELPER_FAIL_PUBLISH=1 \
      MININGCORE_HELPER_TEST_BIN="$work_dir/bin" \
      MININGCORE_HELPER_TEST_STATE="$state" \
      MININGCORE_HELPER_TEST_TRACE="$trace" \
      bash "$helper" "$publish_dir"
  ) > "$output" 2>&1
  publish_failure_status=$?
  set -e

  if [[ "$publish_failure_status" -ne 42 ]] ||
      ! grep -Fq 'injected dotnet publish failure' "$output"; then
    echo "$helper did not preserve a dotnet publish failure" >&2
    cat "$output" >&2
    exit 1
  fi

  sudo_count=$(grep -c '^sudo ' "$trace" || true)

  if ((sudo_count == 0)); then
    echo "$helper contains no privileged commands to failure-test"
  else
    for ((fail_call = 1; fail_call <= sudo_count; fail_call++)); do
      assert_fail_closed "$helper" "$sandbox" "$publish_dir" "$trace" "$state" \
        "$output" sudo "$fail_call"
    done
  fi

  if [[ "$helper" == build-debian-12.sh ]]; then
    assert_fail_closed "$helper" "$sandbox" "$publish_dir" "$trace" "$state" \
      "$output" wget 1
    assert_fail_closed "$helper" "$sandbox" "$publish_dir" "$trace" "$state" \
      "$output" rm 1
  fi
done

echo "Source-build helpers passed hermetic success and fail-closed checks"
