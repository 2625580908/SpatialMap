"""Check domestic APK identity, Spatial export, credentials and preserved builds."""
import hashlib
import json
import pathlib
import struct
import subprocess
import zipfile
import argparse

root = pathlib.Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--logs-dir", type=pathlib.Path, default=root / "Logs")
parser.add_argument("--scratch-root", type=pathlib.Path, default=root / "Temp/GeoSandboxDomesticBuild")
args = parser.parse_args()
logs = args.logs_dir.resolve()
logs.mkdir(parents=True, exist_ok=True)
apk = root / "Builds/GeoSandbox-PICO-Spatial-Domestic.apk"
preserved = {
    "GeoSandbox-PICO-Spatial.apk": "2411e6e6b04d6452419785b287bc22d53d1e3bd2045b30397b10c421959286c5",
    "GeoSandbox-PICO-Spatial-Offline.apk": "44ea5fef7d313ac7202623c2bb924b6cd08ec436b4f882c4ccfae67c381e09a4",
}
for name, digest in preserved.items():
    assert hashlib.sha256((root / "Builds" / name).read_bytes()).hexdigest() == digest, name + " changed"
sdk = pathlib.Path("C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK")
aapt = sdk / "build-tools/36.0.0/aapt.exe"
badging = subprocess.run([str(aapt), "dump", "badging", str(apk)], capture_output=True, text=True, check=True).stdout
manifest = subprocess.run([str(aapt), "dump", "xmltree", str(apk), "AndroidManifest.xml"],
                          capture_output=True, text=True, check=True).stdout
(logs / "GeoSandbox-domestic-apk-badging.txt").write_text(badging, encoding="utf-8")
(logs / "GeoSandbox-domestic-apk-manifest.txt").write_text(manifest, encoding="utf-8")
assert "name='com.picoxr.geosandbox.domestic'" in badging
assert "SpatialAdapterPlayerActivity" in badging
assert "pico.spatial.stage.id" in manifest and "pico.spatial.stage.style" in manifest
assert "android.permission.INTERNET" in badging
generated_root = args.scratch_root.resolve() / "Library/Bee/Android/Prj"
if generated_root.exists():
    generated = list(generated_root.rglob("AndroidManifest.xml"))
    source_manifests = "\n".join(path.read_text(encoding="utf-8") for path in generated)
    assert "SpatialAdapterPlayerActivity" in source_manifests
    assert "pico.spatial.stage.id" in source_manifests and "pico.spatial.stage.style" in source_manifests
    (logs / "GeoSandbox-domestic-generated-manifest-check.txt").write_text(
        "PASS: generated Android manifests include SpatialAdapter activity and Stage metadata.\n",
        encoding="utf-8")
config = json.loads((root / "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json").read_text(encoding="utf-8-sig"))
secret = (config.get("cesiumIonToken") or "").encode()
with zipfile.ZipFile(apk) as package:
    names = package.namelist()
    scene = "assets/SpatialAdapterExport/Assets/Scenes/GeoSandboxDomestic.unity.glb"
    assert scene in names
    assert not any(name.endswith(("GeoSandbox.unity.glb", "GeoSandboxOffline.unity.glb")) for name in names)
    data = package.read(scene)
    length = struct.unpack_from("<I", data, 12)[0]
    document = json.loads(data[20:20 + length])
    nodes = [node.get("name", "") for node in document.get("nodes", [])]
    assert not any(name.startswith("Example Building") for name in nodes)
    labels = sum(name.startswith("Spatial Raster Text") for name in nodes)
    assert labels >= 17
    seed = package.read("assets/SpatialAdapterExport/Assets/GeoSandbox/Resources/GeoSandboxSpatialPiece.prefab.glb")
    seed_length = struct.unpack_from("<I", seed, 12)[0]
    seed_document = json.loads(seed[20:20 + seed_length])
    surfaces = seed_document.get("materials", [])
    assert surfaces and all(material.get("doubleSided") is True for material in surfaces)
    assert all(material.get("alphaMode", "OPAQUE") == "OPAQUE" for material in surfaces)
    for name in names:
        if name.startswith("assets/"):
            content = package.read(name)
            assert not secret or secret not in content, "Credential found in " + name
            assert not ("resources.assets" in name and b"GeoSandboxPicoConfig" in content)
    assert any(name.startswith("lib/arm64-v8a/") for name in names)
report = (
    "PASS: domestic online package, INTERNET permission, SpatialAdapter activity, Stage metadata, ARM64.\n"
    f"PASS: domestic exported scene, {labels} raster labels, no fictitious offline buildings.\n"
    "PASS: native map material is double-sided and opaque.\n"
    "PASS: original credentials absent; both prior APK SHA256 values unchanged.\n"
    f"APK bytes: {apk.stat().st_size}\nSHA256: {hashlib.sha256(apk.read_bytes()).hexdigest()}\n"
)
(logs / "GeoSandbox-domestic-apk-check.txt").write_text(report, encoding="utf-8")
print(report)
