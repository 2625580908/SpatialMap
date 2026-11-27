"""Refresh the two patched source files in an isolated resolved local package."""
import argparse
import pathlib
import tarfile

parser = argparse.ArgumentParser()
parser.add_argument("--scratch-root", type=pathlib.Path, required=True)
args = parser.parse_args()
root = pathlib.Path(__file__).resolve().parents[1]
targets = list((args.scratch_root / "Library/PackageCache").glob("com.cesium.unity@*"))
assert len(targets) == 1, "Expected one resolved Cesium package in the isolated project"
with tarfile.open(root / "Packages/com.cesium.unity-domestic-1.26.1.tgz") as package:
    for relative in (
        "Source/generated/Reinterop.RoslynSourceGenerator/ReinteropInitializer.cs",
        "Source/Runtime/CesiumHttpRequestHook.cs",
        "Source/Runtime/CesiumHttpRequestHook.cs.meta",
    ):
        content = package.extractfile("package/" + relative).read()
        (targets[0] / relative).write_bytes(content)
print("Synchronized isolated Cesium HTTP callbacks and hook")
