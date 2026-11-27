"""Check the domestic 3D Tiles source and its geographic centre."""
import json
import math
import struct
import urllib.parse
import urllib.request

URL = "https://data.mars3d.cn/3dtiles/qx-dyt/tileset.json"


def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0", "Accept": "application/json"})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(request, timeout=25) as response:
                return json.load(response)
        except (TimeoutError, OSError):
            if attempt == 2:
                raise


def content_urls(node):
    content = node.get("content") or {}
    path = content.get("uri") or content.get("url")
    if path:
        yield path
    for child in node.get("children") or []:
        yield from content_urls(child)


def main():
    document = fetch(URL)
    node = document["root"]
    box = node["boundingVolume"]["box"]
    transform = node["transform"]
    x, y, z = [sum(transform[c * 4 + row] * box[c] for c in range(3)) + transform[12 + row]
               for row in range(3)]
    a, e2 = 6378137.0, 0.00669437999014
    p = math.hypot(x, y)
    lat = math.atan2(z, p * (1 - e2))
    for _ in range(10):
        n = a / math.sqrt(1 - e2 * math.sin(lat) ** 2)
        lat = math.atan2(z + e2 * n * math.sin(lat), p)
    n = a / math.sqrt(1 - e2 * math.sin(lat) ** 2)
    height = p / math.cos(lat) - n
    print("HTTP/JSON: PASS; domestic host:", urllib.parse.urlparse(URL).hostname)
    print("Centre WGS84 latitude,longitude,height:", math.degrees(lat), math.degrees(math.atan2(y, x)), height)
    print("Bounding box half-diagonal metres:", math.sqrt(sum(v * v for v in box[3:])))
    paths = list(content_urls(document["root"]))
    assert paths, "No tile content"
    assert all(urllib.parse.urlparse(urllib.parse.urljoin(URL, path)).hostname == "data.mars3d.cn" for path in paths)
    print("Tile content references:", len(paths), "; all use the domestic host.")
    tile = urllib.parse.urljoin(URL, paths[0])
    for _ in range(8):
        if not urllib.parse.urlparse(tile).path.endswith(".json"):
            break
        nested = fetch(tile)
        nested_paths = list(content_urls(nested["root"]))
        assert nested_paths
        tile = urllib.parse.urljoin(tile, nested_paths[0])
        assert urllib.parse.urlparse(tile).hostname == "data.mars3d.cn"
    request = urllib.request.Request(tile, headers={"User-Agent": "Mozilla/5.0"})
    with urllib.request.urlopen(request, timeout=25) as response:
        prefix = response.read(65536)
        magic = prefix[:4]
        assert magic in (b"b3dm", b"glTF", b"i3dm", b"pnts"), magic
        offset = prefix.find(b"glTF")
        assert offset >= 0 and struct.unpack_from("<I", prefix, offset + 4)[0] == 2
        print("Live 3D tile content: PASS;", magic.decode(), "; host:", urllib.parse.urlparse(tile).hostname)


if __name__ == "__main__":
    main()
