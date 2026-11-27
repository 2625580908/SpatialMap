"""Audit all configured tile-index URLs and one embedded glTF per region."""
import collections
import json
import pathlib
import struct
import urllib.parse
import urllib.request
import argparse

parser = argparse.ArgumentParser()
parser.add_argument("--prefix-bytes", type=int, default=65536)
parser.add_argument("--max-index-documents", type=int, default=96)
args = parser.parse_args()

root = pathlib.Path(__file__).resolve().parents[1]
config = json.loads((root / "Assets/GeoSandbox/Resources/GeoSandboxDomesticConfig.json").read_text(encoding="utf-8-sig"))
hosts = set(config["allowedTileHosts"])


def allowed(url):
    parsed = urllib.parse.urlparse(url)
    assert parsed.scheme == "https" and parsed.hostname in hosts, "Non-domestic reference"


def read(url, size=None):
    allowed(url)
    headers = {"User-Agent": "Mozilla/5.0"}
    if size is not None:
        headers["Range"] = f"bytes=0-{size - 1}"
    request = urllib.request.Request(url, headers=headers)
    with urllib.request.urlopen(request, timeout=25) as response:
        allowed(response.geturl())
        return response.read() if size is None else response.read(size)


def paths(node):
    entries = [node.get("content") or {}] + (node.get("contents") or [])
    for entry in entries:
        if entry.get("uri") or entry.get("url"):
            yield entry.get("uri") or entry.get("url")
    for child in node.get("children") or []:
        yield from paths(child)


for region in config["regions"]:
    queue = collections.deque([region["tilesetUrl"]])
    seen, binaries = set(), []
    while queue and len(seen) < args.max_index_documents:
        url = queue.popleft()
        if url in seen:
            continue
        seen.add(url)
        document = json.loads(read(url))
        for path in paths(document["root"]):
            target = urllib.parse.urljoin(url, path)
            allowed(target)
            if urllib.parse.urlparse(target).path.endswith(".json"):
                queue.append(target)
            else:
                binaries.append(target)
    assert binaries
    print(json.dumps({"region": region["id"], "indexDocuments": len(seen),
                      "binaryReferences": len(binaries), "domesticIndexReferences": True,
                      "completeIndexAudit": not queue, "pendingIndexDocuments": len(queue)}), flush=True)
    blob = read(binaries[0], args.prefix_bytes)
    offset = blob.find(b"glTF")
    assert offset >= 0 and struct.unpack_from("<I", blob, offset + 4)[0] == 2
    length = struct.unpack_from("<I", blob, offset + 12)[0]
    assert offset + 20 + length <= len(blob), "glTF JSON sample incomplete"
    document = json.loads(blob[offset + 20:offset + 20 + length])
    assert document.get("meshes")
    for kind in ("buffers", "images"):
        for entry in document.get(kind, []):
            path = entry.get("uri")
            if path and not path.startswith("data:"):
                allowed(urllib.parse.urljoin(binaries[0], path))
    print(json.dumps({"region": region["id"], "indexDocuments": len(seen),
                      "binaryReferences": len(binaries), "sampleGltfMeshes": len(document["meshes"]),
                      "auditedReferencesDomestic": True, "completeIndexAudit": not queue},
                     ensure_ascii=False), flush=True)
