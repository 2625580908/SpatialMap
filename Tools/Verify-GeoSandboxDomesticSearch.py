"""Verify domestic APK manifests, native scene, packaged config, font and optional device startup."""
import argparse
import hashlib
import json
import pathlib
import re
import struct
import subprocess
import zipfile
import UnityPy

root = pathlib.Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--logs-dir", type=pathlib.Path, required=True)
parser.add_argument("--scratch-root", type=pathlib.Path, required=True)
parser.add_argument("--device")
parser.add_argument("--national", action="store_true")
args = parser.parse_args()
prefix_name = "GeoSandbox-national-search" if args.national else "GeoSandbox-domestic-search"
scene_name = "GeoSandboxNationalSearch" if args.national else "GeoSandboxDomesticSearch"
package_id = "com.picoxr.geosandbox.national.search" if args.national else "com.picoxr.geosandbox.domestic.search"
logs = args.logs_dir
logs.mkdir(parents=True, exist_ok=True)
apk = root / ("Builds/GeoSandbox-PICO-Spatial-National-Search.apk" if args.national else
              "Builds/GeoSandbox-PICO-Spatial-Domestic-Search.apk")
preserved = {
    "GeoSandbox-PICO-Spatial.apk": "2411e6e6b04d6452419785b287bc22d53d1e3bd2045b30397b10c421959286c5",
    "GeoSandbox-PICO-Spatial-Offline.apk": "44ea5fef7d313ac7202623c2bb924b6cd08ec436b4f882c4ccfae67c381e09a4",
    "GeoSandbox-PICO-Spatial-Domestic.apk": "86d86f581d399f715a827262e84c97c2341e2444afad0821dd338c0fe62a4f1b",
    "GeoSandbox-PICO-Spatial-Search.apk": "23c2bba049a82a3402d50bcc506877cfa99d18b9bd86481cf1a78eed2931d166",
}
if args.national:
    preserved["GeoSandbox-PICO-Spatial-Domestic-Search.apk"] = "52222c757ab30fc4edc0272f3c0c552d0d46e133ed3a6be10900f981dd339b14"
for name, digest in preserved.items():
    assert hashlib.sha256((root / "Builds" / name).read_bytes()).hexdigest() == digest, name + " changed"
sdk = pathlib.Path("C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK")
aapt = sdk / "build-tools/36.0.0/aapt.exe"
badging = subprocess.run([str(aapt), "dump", "badging", str(apk)], capture_output=True, text=True, check=True).stdout
manifest = subprocess.run([str(aapt), "dump", "xmltree", str(apk), "AndroidManifest.xml"],
                          capture_output=True, text=True, check=True).stdout
(logs / (prefix_name + "-apk-manifest.txt")).write_text(manifest, encoding="utf-8")
(logs / (prefix_name + "-apk-badging.txt")).write_text(badging, encoding="utf-8")
assert "name='" + package_id + "'" in badging
assert "SpatialAdapterPlayerActivity" in badging
assert "android.permission.INTERNET" in badging
assert "pico.spatial.stage.id" in manifest and "pico.spatial.stage.style" in manifest
generated = list((args.scratch_root / "Library/Bee/Android/Prj").rglob("AndroidManifest.xml"))
assert generated
generated_text = "\n".join(p.read_text(encoding="utf-8") for p in generated)
assert all(s in generated_text for s in ("SpatialAdapterPlayerActivity", "pico.spatial.stage.id", "pico.spatial.stage.style"))
source_config = json.loads((root / "Assets/GeoSandbox/Resources/GeoSandboxDomesticConfig.json").read_text(encoding="utf-8-sig"))
old_config = json.loads((root / "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json").read_text(encoding="utf-8-sig"))
secret = (old_config.get("cesiumIonToken") or "").encode()
font_source = (root / "Assets/Tripo/Resources/TripoSpatialFont.ttf").read_bytes()
packaged_config = None
font_verified = False

with zipfile.ZipFile(apk) as package:
    names = package.namelist()
    scene = "assets/SpatialAdapterExport/Assets/Scenes/" + scene_name + ".unity.glb"
    data = package.read(scene)
    length = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + length])
    nodes = [n.get("name", "") for n in doc.get("nodes", [])]
    assert ("National Geovis 3D Sandbox" if args.national else "Domestic Address 3D Sandbox") in nodes
    assert not any("Google Maps Attribution" in n or n.startswith("Example Building") for n in nodes)
    labels = sum(n.startswith("Spatial Raster Text") for n in nodes)
    assert labels >= 17
    seed = package.read("assets/SpatialAdapterExport/Assets/GeoSandbox/Resources/GeoSandboxSpatialPiece.prefab.glb")
    seed_length = struct.unpack_from("<I", seed, 12)[0]
    surfaces = json.loads(seed[20:20 + seed_length]).get("materials", [])
    assert surfaces and all(m.get("doubleSided") is True and m.get("alphaMode", "OPAQUE") == "OPAQUE" for m in surfaces)
    assert any(n.startswith("lib/arm64-v8a/") for n in names)
    groups = {}
    for name in names:
        if not name.startswith("assets/"):
            continue
        content = package.read(name)
        assert not secret or secret not in content, "Original credential leaked"
        if name.startswith("assets/bin/Data/") and "/Managed/" not in name:
            split = re.match(r"(.+)\.split(\d+)$", name)
            base, index = (split.group(1), int(split.group(2))) if split else (name, 0)
            groups.setdefault(base, []).append((index, content))
    for parts in groups.values():
        content = b"".join(c for _, c in sorted(parts))
        if b"GeoSandboxDomesticConfig" not in content and b"TripoSpatialFont" not in content and b"GeoSandboxPicoConfig" not in content:
            continue
        for obj in UnityPy.load(content).objects:
            if obj.type.name == "TextAsset":
                asset = obj.read()
                assert asset.m_Name != "GeoSandboxPicoConfig", "Original config packaged"
                if asset.m_Name == "GeoSandboxDomesticConfig":
                    packaged_config = json.loads(asset.m_Script)
            elif obj.type.name == "Font":
                font_verified |= bytes(getattr(obj.read(), "m_FontData", []) or []) == font_source
    assert packaged_config == source_config
    if args.national:
        assert packaged_config["schemaVersion"] == 2 and "regions" not in packaged_config
        assert "tiles.geovisearth.com" in packaged_config["tilesetUrl"]
    assert font_verified, "Chinese font not packaged"
report = (
    "PASS: domestic search identity, ARM64, SpatialAdapter Activity and Stage metadata in generated and packaged manifests.\n"
    f"PASS: native domestic scene, {labels} raster labels, opaque double-sided map material, Chinese font bytes, domestic config packaged; original credentials excluded.\n"
    f"PASS: {len(preserved)} previous APK hashes unchanged.\n"
    f"APK bytes={apk.stat().st_size}\nSHA256={hashlib.sha256(apk.read_bytes()).hexdigest()}\n"
)
(logs / (prefix_name + "-apk-check.txt")).write_text(report, encoding="utf-8")
print(report)

if args.device:
    adb = sdk / "platform-tools/adb.exe"
    prefix = [str(adb), "-s", args.device]
    install = subprocess.run(prefix + ["install", "-r", str(apk)], capture_output=True, text=True)
    (logs / (prefix_name + "-install.txt")).write_text(install.stdout + install.stderr, encoding="utf-8")
    assert install.returncode == 0 and "Success" in install.stdout
    activity = re.search(r"launchable-activity: name='([^']+)'", badging).group(1)
    for app in ("com.picoxr.geosandbox.search", "com.picoxr.geosandbox.domestic.search", package_id):
        subprocess.run(prefix + ["shell", "am", "force-stop", app], capture_output=True, check=True)
    launch = subprocess.run(prefix + ["shell", "am", "start", "-W", "-n", package_id + "/" + activity],
                            capture_output=True, text=True, check=True)
    (logs / (prefix_name + "-launch.txt")).write_text(launch.stdout + launch.stderr, encoding="utf-8")
    assert "Error:" not in launch.stdout + launch.stderr
    pid = subprocess.run(prefix + ["shell", "pidof", package_id], capture_output=True, text=True, check=True).stdout.strip()
    assert pid
    stream = subprocess.Popen(prefix + ["logcat", "--pid=" + pid, "-v", "threadtime", "Unity:I", "AndroidRuntime:E", "libc:F", "*:S"],
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    try:
        live, error = stream.communicate(timeout=50)
    except subprocess.TimeoutExpired:
        stream.kill()
        live, error = stream.communicate()
    raw = subprocess.run(prefix + ["logcat", "-d", "--pid=" + pid, "-v", "threadtime"],
                         capture_output=True, text=True, check=True).stdout + live + error
    (logs / (prefix_name + "-device-raw.log")).write_text(raw, encoding="utf-8")
    safe = re.sub(r"https?://\S+", "[URL REDACTED]", raw)
    safe = re.sub(r"\beyJ[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+){1,2}\b", "[TOKEN REDACTED]", safe)
    safe = re.sub(r"(?i)((?:access_?token|token|geovisToken|cesiumIonToken|api_?key|tk)\s*[=:]\s*)\S+", r"\1[REDACTED]", safe)
    (logs / (prefix_name + "-device.log")).write_text(safe, encoding="utf-8")
    fatal = any(s in safe for s in ("FATAL EXCEPTION", "Fatal signal", "SIGSEGV"))
    synced = len(re.findall(r"\[GeoSandboxSpatialTiles\] mesh=Synced", safe))
    textures = len(re.findall(r"\[GeoSandboxSpatialTiles\] upload=Success", safe))
    pid_after = subprocess.run(prefix + ["shell", "pidof", package_id], capture_output=True, text=True, check=True).stdout.strip()
    device_report = f"Installed, launched; pid={pid}; retainedPid={pid_after}; fatal={fatal}; nativeMeshSyncRecords={synced}; nativeTextureUploadRecords={textures}.\n"
    (logs / (prefix_name + "-device-check.txt")).write_text(device_report, encoding="utf-8")
    print(device_report)
    assert not fatal and pid_after, "Device process failed"
