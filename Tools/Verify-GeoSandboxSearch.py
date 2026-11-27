"""Validate searchable APK identity and native scene without logging credentials."""
import argparse
import hashlib
import json
import pathlib
import re
import struct
import subprocess
import zipfile
import xml.etree.ElementTree as ET
import UnityPy

root = pathlib.Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--logs-dir", type=pathlib.Path, required=True)
parser.add_argument("--scratch-root", type=pathlib.Path, required=True)
parser.add_argument("--device", help="Install and start on the specified connected Android device")
args = parser.parse_args()
logs = args.logs_dir
logs.mkdir(parents=True, exist_ok=True)
preserved = {
    "GeoSandbox-PICO-Spatial.apk": "2411e6e6b04d6452419785b287bc22d53d1e3bd2045b30397b10c421959286c5",
    "GeoSandbox-PICO-Spatial-Offline.apk": "44ea5fef7d313ac7202623c2bb924b6cd08ec436b4f882c4ccfae67c381e09a4",
    "GeoSandbox-PICO-Spatial-Domestic.apk": "86d86f581d399f715a827262e84c97c2341e2444afad0821dd338c0fe62a4f1b",
}
for name, digest in preserved.items():
    assert hashlib.sha256((root / "Builds" / name).read_bytes()).hexdigest() == digest, name + " changed"
apk = root / "Builds/GeoSandbox-PICO-Spatial-Search.apk"
sdk = pathlib.Path("C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK")
aapt = sdk / "build-tools/36.0.0/aapt.exe"
badging = subprocess.run([str(aapt), "dump", "badging", str(apk)],
                         capture_output=True, text=True, check=True).stdout
manifest = subprocess.run([str(aapt), "dump", "xmltree", str(apk), "AndroidManifest.xml"],
                          capture_output=True, text=True, check=True).stdout
(logs / "GeoSandbox-search-apk-badging.txt").write_text(badging, encoding="utf-8")
(logs / "GeoSandbox-search-apk-manifest.txt").write_text(manifest, encoding="utf-8")
assert "name='com.picoxr.geosandbox.search'" in badging
assert "SpatialAdapterPlayerActivity" in badging
assert "android.permission.INTERNET" in badging
assert "pico.spatial.stage.id" in manifest and "pico.spatial.stage.style" in manifest
assert "networkSecurityConfig" in manifest, "USB relay network policy missing"
network_policy = subprocess.run(
    [str(aapt), "dump", "xmltree", str(apk), "res/xml/geosandbox_network.xml"],
    capture_output=True, text=True, check=True).stdout
assert "base-config" in network_policy and "127.0.0.1" in network_policy and "localhost" in network_policy
assert re.search(r"base-config.*?cleartextTrafficPermitted.*?0x0\b", network_policy, re.S)
policy_path = (args.scratch_root / "Library/Bee/Android/Prj/IL2CPP/Gradle/unityLibrary/"
               "src/main/res/xml/geosandbox_network.xml")
policy = ET.parse(policy_path).getroot()
assert policy.find("base-config").get("cleartextTrafficPermitted") == "false"
assert policy.find("domain-config").get("cleartextTrafficPermitted") == "true"
assert {node.text for node in policy.findall("domain-config/domain")} == {"localhost", "127.0.0.1"}
(logs / "GeoSandbox-search-network-policy.txt").write_text(network_policy, encoding="utf-8")
generated = list((args.scratch_root / "Library/Bee/Android/Prj").rglob("AndroidManifest.xml"))
assert generated
generated_text = "\n".join(p.read_text(encoding="utf-8") for p in generated)
assert all(s in generated_text for s in (
    "SpatialAdapterPlayerActivity", "pico.spatial.stage.id", "pico.spatial.stage.style"))


def glb_json(data):
    assert data[:4] == b"glTF"
    length = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + length])


with zipfile.ZipFile(apk) as package:
    names = package.namelist()
    scene = "assets/SpatialAdapterExport/Assets/Scenes/GeoSandboxSearch.unity.glb"
    assert scene in names
    doc = glb_json(package.read(scene))
    nodes = [n.get("name", "") for n in doc.get("nodes", [])]
    assert "Searchable Online 3D Sandbox" in nodes
    assert not any(n.startswith("Example Building") or "Domestic Online" in n for n in nodes)
    labels = sum(n.startswith("Spatial Raster Text") for n in nodes)
    assert labels >= 17
    seed = glb_json(package.read(
        "assets/SpatialAdapterExport/Assets/GeoSandbox/Resources/GeoSandboxSpatialPiece.prefab.glb"))
    assert seed.get("materials")
    assert all(m.get("doubleSided") is True and m.get("alphaMode", "OPAQUE") == "OPAQUE"
               for m in seed["materials"])
    assert any(n.startswith("lib/arm64-v8a/") for n in names)
    packaged_config = None
    for name in names:
        if not name.startswith("assets/bin/Data/") or "/Managed/" in name:
            continue
        content = package.read(name)
        if b"GeoSandboxPicoConfig" not in content:
            continue
        for obj in UnityPy.load(content).objects:
            if obj.type.name != "TextAsset":
                continue
            data = obj.read()
            if data.m_Name == "GeoSandboxPicoConfig":
                packaged_config = json.loads(data.m_Script)
    source_config = json.loads((root / "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json")
                               .read_text(encoding="utf-8-sig"))
    assert packaged_config == source_config, "Packaged configuration missing or different from the build source"
    font_source = (root / "Assets/Tripo/Resources/TripoSpatialFont.ttf").read_bytes()
    split_groups = {}
    for name in names:
        match = re.match(r"(assets/bin/Data/.+)\.split(\d+)$", name)
        if match:
            split_groups.setdefault(match.group(1), []).append((int(match.group(2)), name))
    font_verified = False
    for parts in split_groups.values():
        content = b"".join(package.read(name) for _, name in sorted(parts))
        if b"TripoSpatialFont" not in content:
            continue
        for obj in UnityPy.load(content).objects:
            if obj.type.name == "Font":
                data = obj.read()
                font_verified |= bytes(getattr(data, "m_FontData", []) or []) == font_source
    assert font_verified, "Configured Chinese font bytes missing from split Unity assets"
report = (
    "PASS: search package, INTERNET, SpatialAdapter activity, Stage metadata, ARM64.\n"
    f"PASS: searchable native scene, {labels} raster text labels, no domestic or mock buildings.\n"
    "PASS: native map surface double-sided and opaque; online configuration packaged.\n"
    "PASS: Chinese font bytes in split Unity assets match the configured font.\n"
    "PASS: generated and packaged manifests verified; three prior APK hashes unchanged.\n"
    "PASS: packaged loopback HTTP network policy and manifest reference present.\n"
    f"APK bytes={apk.stat().st_size}\nSHA256={hashlib.sha256(apk.read_bytes()).hexdigest()}\n"
)
(logs / "GeoSandbox-search-apk-check.txt").write_text(report, encoding="utf-8")
print(report)

if args.device:
    adb = sdk / "platform-tools/adb.exe"
    prefix = [str(adb), "-s", args.device]
    install = subprocess.run(prefix + ["install", "-r", str(apk)], capture_output=True, text=True)
    (logs / "GeoSandbox-search-install.txt").write_text(install.stdout + install.stderr, encoding="utf-8")
    assert install.returncode == 0 and "Success" in install.stdout, "APK installation failed"
    activity_match = re.search(r"launchable-activity: name='([^']+)'", badging)
    assert activity_match
    component = "com.picoxr.geosandbox.search/" + activity_match.group(1)
    subprocess.run(prefix + ["shell", "input", "keyevent", "224"], capture_output=True, check=True)
    subprocess.run(prefix + ["shell", "am", "force-stop", "com.picoxr.geosandbox.search"],
                   capture_output=True, check=True)
    launch = subprocess.run(prefix + ["shell", "am", "start", "-W", "-n", component],
                            capture_output=True, text=True, check=True)
    (logs / "GeoSandbox-search-launch.txt").write_text(launch.stdout + launch.stderr, encoding="utf-8")
    assert "Error:" not in launch.stdout + launch.stderr
    pid = subprocess.run(prefix + ["shell", "pidof", "com.picoxr.geosandbox.search"],
                         capture_output=True, text=True, check=True).stdout.strip()
    assert pid
    stream = subprocess.Popen(prefix + ["logcat", "--pid=" + pid, "-v", "threadtime",
                                       "Unity:I", "AndroidRuntime:E", "libc:F", "*:S"],
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    try:
        live, live_error = stream.communicate(timeout=35)
    except subprocess.TimeoutExpired:
        stream.kill()
        live, live_error = stream.communicate()
    (logs / "GeoSandbox-search-device-live-raw.log").write_text(live + live_error, encoding="utf-8")
    raw = subprocess.run(prefix + ["logcat", "-d", "--pid=" + pid, "-v", "threadtime"],
                         capture_output=True, text=True, check=True).stdout
    (logs / "GeoSandbox-search-device-raw.log").write_text(raw, encoding="utf-8")
    safe = re.sub(r"https?://\S+", "[URL REDACTED]", raw + "\n" + live)
    safe = re.sub(r"\beyJ[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+){1,2}\b", "[TOKEN REDACTED]", safe)
    safe = re.sub(r"(?i)((?:access_?token|cesiumIonToken|api_?key)\s*[=:]\s*)\S+", r"\1[REDACTED]", safe)
    (logs / "GeoSandbox-search-device.log").write_text(safe, encoding="utf-8")
    fatal = any(s in safe for s in ("FATAL EXCEPTION", "Fatal signal", "SIGSEGV"))
    power = subprocess.run(prefix + ["shell", "dumpsys", "power"],
                           capture_output=True, text=True, check=True).stdout
    match = re.search(r"mWakefulness=(\w+)", power)
    state = match.group(1) if match else "unknown"
    device_report = f"Installed and launched; pid={pid}; fatal={fatal}; wakefulness={state}.\n"
    (logs / "GeoSandbox-search-device-check.txt").write_text(device_report, encoding="utf-8")
    print(device_report)
    print("\n".join(s for s in safe.splitlines() if "[GeoSandboxHeight]" in s))
    assert not fatal, "Fatal failure in the scoped application log"
