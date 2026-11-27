"""Verify live nested content, binary integrity, and attribution preservation."""
import hashlib
import json
import pathlib
import urllib.parse
import urllib.request
from GeoSandboxTileRelay import TileService

base = "http://127.0.0.1:8765"
config = pathlib.Path(__file__).resolve().parents[1] / "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json"
service = TileService(8765, config)


def read(url):
    with urllib.request.urlopen(url, timeout=40) as response:
        return response.read()


def uris(node):
    if isinstance(node, dict):
        for key, value in node.items():
            if key in ("uri", "url") and isinstance(value, str):
                yield value
            elif isinstance(value, (dict, list)):
                yield from uris(value)
    elif isinstance(node, list):
        for value in node:
            yield from uris(value)


try:
    endpoint = json.loads(read(f"{base}/ion/v1/assets/{service.config['cesiumIonAssetId']}/endpoint"))
    original = service.get_endpoint()
    assert endpoint.get("attributions") == original.get("attributions")
    current = endpoint.get("options", {}).get("url") or endpoint.get("url")
    seen = set()
    for depth in range(10):
        data = read(current)
        if data[:4] in (b"glTF", b"b3dm"):
            parsed = urllib.parse.urlsplit(current)
            upstream = "https://tile.googleapis.com" + parsed.path[len("/google"):] + "?" + parsed.query
            direct, _ = service.fetch(upstream)
            assert data == direct, "Binary tile changed"
            print(f"PASS live binary tile depth={depth} bytes={len(data)} SHA256={hashlib.sha256(data).hexdigest()}")
            break
        document = json.loads(data)
        links = list(uris(document))
        assert links and all(url.startswith(base + "/google/v1/3dtiles/") for url in links)
        assert all("key" in urllib.parse.parse_qs(urllib.parse.urlsplit(url).query) for url in links)
        seen.add(current)
        candidates = [url for url in links if url not in seen]
        assert candidates
        # Prefer an actual binary tile once one occurs in a descendant JSON.
        current = next((url for url in candidates if ".glb" in urllib.parse.urlsplit(url).path), candidates[0])
    else:
        raise AssertionError("No live binary tile within ten JSON levels")
    print("PASS endpoint attributions preserved; nested URIs stay on relay; key/session retained")
    try:
        read(base + "/google/https://example.com/")
        raise AssertionError("Unrestricted route accepted")
    except urllib.error.HTTPError as error:
        assert error.code == 404
    print("PASS unsupported upstream route rejected")
except Exception as error:
    print("FAIL", type(error).__name__)
    raise SystemExit(1)
