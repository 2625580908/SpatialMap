"""Inspect the actual tile downloaded over the headset's own network."""
import json
import pathlib
import struct
import urllib.parse

root = pathlib.Path(__file__).resolve().parents[1]
data = (root / "Logs/GeoSandbox-domestic-device-tile.b3dm").read_bytes()
assert data[:4] == b"b3dm"
assert struct.unpack_from("<I", data, 8)[0] == len(data)
offset = data.find(b"glTF")
assert offset >= 0 and struct.unpack_from("<I", data, offset + 4)[0] == 2
length = struct.unpack_from("<I", data, offset + 12)[0]
document = json.loads(data[offset + 20:offset + 20 + length])
assert document.get("meshes") and document.get("images"), "Real textured geometry required"
uris = [entry["uri"] for kind in ("buffers", "images")
        for entry in document.get(kind, []) if entry.get("uri")]
assert all(not urllib.parse.urlparse(uri).netloc or
           urllib.parse.urlparse(uri).hostname == "data.mars3d.cn" for uri in uris)
report = (
    "PASS: headset-downloaded b3dm length and embedded glTF 2.\n"
    f"Meshes={len(document['meshes'])}; images={len(document['images'])}; external URIs={len(uris)}.\n"
    "PASS: no overseas buffer or image hosts in the inspected tile.\n"
)
(root / "Logs/GeoSandbox-domestic-tile-check.txt").write_text(report, encoding="utf-8")
print(report)
