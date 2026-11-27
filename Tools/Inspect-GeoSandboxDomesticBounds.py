"""Report actual ECEF root bounds and verify all index references stay domestic."""
import json
import math
import urllib.parse
import urllib.request
import argparse

parser = argparse.ArgumentParser()
parser.add_argument("--survey", help="Use previously downloaded metadata when the public host is unavailable")
parser.add_argument("--datasets", nargs="+", default=["jzw-hefei", "qx-dyt"])
args = parser.parse_args()
survey = {}
if args.survey:
    with open(args.survey, encoding="utf-8-sig") as stream:
        survey = {r["dataset"]: r for r in map(json.loads, stream)}


def geographic(p):
    x, y, z = p
    a, e2 = 6378137, 6.6943799901413165e-3
    lon, lat = math.atan2(y, x), math.atan2(z, math.hypot(x, y) * (1 - e2))
    for _ in range(8):
        n = a / math.sqrt(1 - e2 * math.sin(lat) ** 2)
        h = math.hypot(x, y) / math.cos(lat) - n
        lat = math.atan2(z, math.hypot(x, y) * (1 - e2 * n / (n + h)))
    return [math.degrees(lon), math.degrees(lat), h]


for dataset in args.datasets:
    url = f"https://data.mars3d.cn/3dtiles/{dataset}/tileset.json"
    if args.survey:
        row = survey[dataset]
        root = {"boundingVolume": row["rootVolume"], "transform": row["transform"]}
    else:
        req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(req, timeout=30) as response:
            document = json.load(response)
        root = document["root"]
    b, t = root["boundingVolume"]["box"], root["transform"]

    def transform(p):
        return [sum(t[col * 4 + row] * p[col] for col in range(3)) + t[12 + row]
                for row in range(3)]

    corners = [geographic(transform([b[i] + sx * b[i + 3] + sy * b[i + 6] + sz * b[i + 9]
                                    for i in range(3)]))
               for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    references = []

    def walk(node):
        content = node.get("content") or {}
        ref = content.get("uri") or content.get("url")
        if ref:
            target = urllib.parse.urljoin(url, ref)
            assert urllib.parse.urlparse(target).hostname == "data.mars3d.cn"
            references.append(target)
        for child in node.get("children") or []:
            walk(child)

    walk(root)
    print(json.dumps({"dataset": dataset, "center": geographic(transform(b[:3])),
                      "min": [min(c[i] for c in corners) for i in range(3)],
                      "max": [max(c[i] for c in corners) for i in range(3)],
                      "references": len(references), "domesticIndexReferences": not args.survey},
                     ensure_ascii=False))
