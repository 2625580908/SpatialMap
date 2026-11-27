"""Inspect package growth and ensure downloaded Cesium tiles were not exported."""
import json
import pathlib
import struct
import zipfile

root = pathlib.Path(__file__).resolve().parents[1] / "Builds"
with zipfile.ZipFile(root / "GeoSandbox-PICO-Spatial-Search-before-network-fix.apk") as old, \
        zipfile.ZipFile(root / "GeoSandbox-PICO-Spatial-Search.apk") as new:
    previous = {item.filename: item.file_size for item in old.infolist()}
    changes = sorted(((item.file_size - previous.get(item.filename, 0), item.file_size, item.filename)
                      for item in new.infolist()), reverse=True)
    print("Largest package changes:")
    for delta, size, name in changes[:12]:
        # Unity's exported names may include source URLs. Only print known package paths.
        safe = name if "?" not in name and "http" not in name and "eyJ" not in name else "[resource]"
        print(delta, size, safe)
    scene = "assets/SpatialAdapterExport/Assets/Scenes/GeoSandboxSearch.unity.glb"
    for label, package in (("previous", old), ("current", new)):
        data = package.read(scene)
        length = struct.unpack_from("<I", data, 12)[0]
        doc = json.loads(data[20:20 + length])
        names = [node.get("name", "") for node in doc.get("nodes", [])]
        cesium_tiles = [name for name in names if name.startswith("Cesium Tile") or
                        "tile.googleapis.com" in name or "/3dtiles/" in name]
        print(label, "scene bytes=", len(data), "nodes=", len(names),
              "meshes=", len(doc.get("meshes", [])), "downloaded tile nodes=", len(cesium_tiles))
        assert not cesium_tiles, "Downloaded online tiles embedded in spatial scene"
