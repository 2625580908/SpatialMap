"""Download a real domestic tile through the headset's own Wi-Fi connection."""
import pathlib
import struct
import subprocess
import urllib.parse
from importlib.util import module_from_spec, spec_from_file_location

root = pathlib.Path(__file__).resolve().parents[1]
spec = spec_from_file_location("domestic_probe", root / "Tools/Probe-GeoSandboxDomestic.py")
probe = module_from_spec(spec)
spec.loader.exec_module(probe)
document = probe.fetch(probe.URL)
tile = urllib.parse.urljoin(probe.URL, next(probe.content_urls(document["root"])))
for _ in range(8):
    assert urllib.parse.urlparse(tile).hostname == "data.mars3d.cn"
    if not urllib.parse.urlparse(tile).path.endswith(".json"):
        break
    nested = probe.fetch(tile)
    tile = urllib.parse.urljoin(tile, next(probe.content_urls(nested["root"])))
adb = "C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
serial = "PB311XKGL4300135G"
log = root / "Logs/GeoSandbox-domestic-device-tile-network.txt"
local = root / "Logs/GeoSandbox-domestic-device-tile.b3dm"
with log.open("w", encoding="utf-8") as stream:
    subprocess.run([adb, "-s", serial, "shell", "curl", "-A", "Mozilla/5.0", "-L", "--fail",
                    "--max-time", "120", "--retry", "2", "-o", "/sdcard/GeoSandbox-domestic-test-tile.b3dm", tile],
                   stdout=stream, stderr=stream, check=True)
    subprocess.run([adb, "-s", serial, "pull", "/sdcard/GeoSandbox-domestic-test-tile.b3dm", str(local)],
                   stdout=stream, stderr=stream, check=True)
data = local.read_bytes()
assert data[:4] in (b"b3dm", b"glTF", b"i3dm", b"pnts")
offset = data.find(b"glTF")
assert offset >= 0 and struct.unpack_from("<I", data, offset + 4)[0] == 2
report = f"PASS: headset Wi-Fi HTTPS downloaded real domestic tile; magic={data[:4].decode()}; bytes={len(data)}.\n"
(root / "Logs/GeoSandbox-domestic-device-network-check.txt").write_text(report, encoding="utf-8")
print(report)
