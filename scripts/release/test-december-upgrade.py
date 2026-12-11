#!/usr/bin/env python3
"""Verify solution SDK selection and the previous Linux service host against a publish."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SOLUTION = ROOT / "src/Miningcore.sln"


def invoke(host, *args, status=0):
    env = dict(os.environ, DOTNET_ROOT=str(host.parent), DOTNET_ROOT_X64=str(host.parent),
               DOTNET_CLI_UI_LANGUAGE="en", LC_ALL="C", DOTNET_NOLOGO="1",
               PATH=str(host.parent) + os.pathsep + os.environ["PATH"])
    for key in ("DOTNET_HOST_PATH", "DOTNET_ROLL_FORWARD", "MSBuildSDKsPath"):
        env.pop(key, None)
    result = subprocess.run([host, *args], cwd=ROOT, env=env, stdout=subprocess.PIPE,
                            stderr=subprocess.STDOUT, text=True, timeout=120)
    if result.returncode != status:
        raise AssertionError(f"{host} {args} exited {result.returncode}, expected {status}:\n{result.stdout}")
    return result.stdout.strip()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("publish", type=Path)
    parser.add_argument("previous_sdk_root", type=Path)
    args = parser.parse_args()
    dotnet = shutil.which("dotnet")
    if not dotnet:
        parser.error("The serviced dotnet SDK must be available on PATH")
    current = Path(dotnet).resolve()
    previous = args.previous_sdk_root.resolve() / "dotnet"
    if invoke(previous, "--version") != "10.0.404":
        raise AssertionError("Expected the isolated pre-December SDK 10.0.404")

    with tempfile.TemporaryDirectory() as directory:
        graph = Path(directory) / "restore.json"
        target = ["msbuild", SOLUTION, "-nologo", "-target:GenerateRestoreGraphFile",
                  f"-property:RestoreGraphOutputPath={graph}"]
        rejected = invoke(previous, *target, status=1)
        if "error MCSDK001:" not in rejected or "Selected .NET SDK 10.0.404" not in rejected or graph.exists():
            raise AssertionError(f"Expected solution restore to be refused by the SDK guard:\n{rejected}")
        invoke(current, *target)
        projects = {Path(p) for p in json.loads(graph.read_text())["projects"]}
        listed = {SOLUTION.parent / line.replace("\\", "/") for line in invoke(current, "sln", SOLUTION, "list").splitlines()
                  if line.endswith(".csproj")}
        if not projects or projects != listed:
            raise AssertionError(f"Restore graph {projects} does not cover solution projects {listed}")
        for project in projects:
            imported = invoke(current, "msbuild", project, "-getProperty:DirectoryBuildTargetsPath")
            if Path(imported).resolve() != ROOT / "Directory.Build.targets":
                raise AssertionError(f"{project} imports {imported} instead of the repository guard")

        # Use the shipped runtimeconfig and the same command as the recovery runbook.
        # A missing configuration is intentional: hostfxr must refuse before Main.
        inventory = invoke(previous, "--list-runtimes").splitlines()
        for framework in ("Microsoft.NETCore.App", "Microsoft.AspNetCore.App"):
            versions = {line.split()[1] for line in inventory
                        if line.startswith(framework + " ")}
            if versions != {"10.0.15"}:
                raise AssertionError(f"Unexpected {framework} fixture inventory: {versions}")
        output = invoke(previous, args.publish.resolve() / "Miningcore.dll", "-c",
                        Path(directory) / "missing.json", "--recover-payout-ownership", status=150)
        config = json.loads((args.publish / "Miningcore.runtimeconfig.json").read_text())
        required = config["runtimeOptions"]["frameworks"]
        if ("You must install or update .NET" not in output or
                not any(f"'{fw['name']}', version '{fw['version']}'" in output for fw in required)):
            raise AssertionError(f"Missing host framework-floor diagnostic:\n{output}")
    print("Verified solution restore policy, project imports and Linux pre-upgrade host exit 150")


if __name__ == "__main__":
    main()
