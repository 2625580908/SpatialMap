"""Inspect public Mars3D demo datasets for a modern, directly decodable GLB tile."""
import concurrent.futures
import json
import struct
import urllib.parse
import urllib.request

DATASETS = ["max-shihua", "qx-dyt", "qx-teh", "jzw-hefei", "bim-daxue", "bim-qiaoliang", "qx-hfd"]


def get(url):
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"}), timeout=25) as r:
        return r.read() if urllib.parse.urlparse(url).path.endswith(".json") else r.read(65536)


def contents(node):
    content = node.get("content") or {}
    if content.get("uri") or content.get("url"):
        yield content.get("uri") or content.get("url")
    for child in node.get("children") or []:
        yield from contents(child)


def inspect(name):
    url = f"https://data.mars3d.cn/3dtiles/{name}/tileset.json"
    try:
        root = json.loads(get(url))
        base = url
        document = root
        for _ in range(10):
            tile = urllib.parse.urljoin(base, next(contents(document["root"])))
            blob = get(tile)
            if blob.lstrip().startswith(b"{"):
                document = json.loads(blob)
                base = tile
                continue
            offset = blob.find(b"glTF")
            version = struct.unpack_from("<I", blob, offset + 4)[0] if offset >= 0 else None
            return {"dataset": name, "url": url, "asset": root.get("asset"), "glbVersion": version,
                    "tile": tile, "prefixBytes": len(blob), "rootVolume": root["root"].get("boundingVolume"),
                    "transform": root["root"].get("transform")}
        return {"dataset": name, "error": "Too many nested indices"}
    except Exception as error:
        return {"dataset": name, "error": str(error)}


with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
    for result in pool.map(inspect, DATASETS):
        print(json.dumps(result, ensure_ascii=False), flush=True)
