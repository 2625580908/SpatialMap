"""Verify the delivered offline APK without printing credentials."""
import hashlib
import json
import pathlib
import subprocess
import struct
import zipfile

root = pathlib.Path(__file__).resolve().parents[1]
offline = root / "Builds/GeoSandbox-PICO-Spatial-Offline.apk"
online = root / "Builds/GeoSandbox-PICO-Spatial.apk"
sdk = pathlib.Path("C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK")
aapt = sdk / "build-tools/36.0.0/aapt.exe"
expected_online = "2411e6e6b04d6452419785b287bc22d53d1e3bd2045b30397b10c421959286c5"
assert hashlib.sha256(online.read_bytes()).hexdigest() == expected_online, "Online APK changed"
badging = subprocess.run([str(aapt), "dump", "badging", str(offline)],
                         capture_output=True, text=True, check=True).stdout
manifest = subprocess.run([str(aapt), "dump", "xmltree", str(offline), "AndroidManifest.xml"],
                          capture_output=True, text=True, check=True).stdout
(root / "Logs/GeoSandbox-offline-apk-badging.txt").write_text(badging, encoding="utf-8")
(root / "Logs/GeoSandbox-offline-apk-manifest.txt").write_text(manifest, encoding="utf-8")
assert "name='com.picoxr.geosandbox.offline'" in badging
assert "SpatialAdapterPlayerActivity" in badging
assert "pico.spatial.stage.id" in manifest and "pico.spatial.stage.style" in manifest
assert "pico.spatial.windowcontainer.size" not in manifest
config = json.loads((root / "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json").read_text(encoding="utf-8-sig"))
credential = (config.get("cesiumIonToken") or "").encode()
with zipfile.ZipFile(offline) as package:
    names = package.namelist()
    glbs = [name for name in names if name.lower().endswith(".glb")]
    assert glbs, "No exported Spatial GLB"
    scene_path = "assets/SpatialAdapterExport/Assets/Scenes/GeoSandboxOffline.unity.glb"
    assert scene_path in names, "Offline Spatial scene is absent"
    assert "assets/SpatialAdapterExport/Assets/Scenes/GeoSandbox.unity.glb" not in names, "Online exported scene entered offline APK"
    scene_bytes = package.read(scene_path)
    json_size = struct.unpack_from("<I", scene_bytes, 12)[0]
    scene_doc = json.loads(scene_bytes[20:20 + json_size])
    node_names = [node.get("name", "") for node in scene_doc.get("nodes", [])]
    buildings = sum(name.startswith("Example Building ") for name in node_names)
    raster_labels = sum(name.startswith("Spatial Raster Text") for name in node_names)
    assert buildings == 16, "Offline example buildings are absent"
    assert raster_labels >= 17, "Offline raster text glyph quads are absent"
    found_config = False
    for name in names:
        if name.startswith("assets/"):
            data = package.read(name)
            assert not credential or credential not in data, f"Online credential entered offline asset: {name}"
            if b"GeoSandboxPicoConfig" in data and "resources.assets" in name:
                found_config = True
    assert not found_config, "Online config entered Resources"
    assert any(name.startswith("lib/arm64-v8a/") for name in names)
result = (
    "PASS: independent offline package; SpatialAdapterPlayerActivity; Stage metadata; ARM64.\n"
    "PASS: exported Spatial GLB exists; online credential/config absent from offline assets.\n"
    f"PASS: offline scene contains {buildings} example buildings and {raster_labels} raster text quads.\n"
    "PASS: online APK SHA256 unchanged.\n"
    "Headset installation and offline startup results: see GeoSandbox-offline-device-check.txt.\n"
    f"Offline APK bytes: {offline.stat().st_size}\n"
    f"Offline APK SHA256: {hashlib.sha256(offline.read_bytes()).hexdigest()}\n"
    f"Exported GLB files: {glbs}\n"
)
(root / "Logs/GeoSandbox-offline-apk-check.txt").write_text(result, encoding="utf-8")
print(result)
