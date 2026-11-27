"""Check the configured live tile service without printing credentials."""
import json
import pathlib
import urllib.error
import urllib.parse
import urllib.request

config = json.loads((pathlib.Path(__file__).resolve().parents[1] /
                     "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json").read_text("utf-8-sig"))
print("Configured proxy protocols:", ",".join(sorted(urllib.request.getproxies())) or "none")
try:
    endpoint_url = "https://api.cesium.com/v1/assets/{}/endpoint?{}".format(
        config["cesiumIonAssetId"], urllib.parse.urlencode({"access_token": config["cesiumIonToken"]}))
    with urllib.request.urlopen(endpoint_url, timeout=20) as response:
        endpoint = json.load(response)
        print("Ion endpoint HTTP:", response.status)
    root_url = endpoint.get("options", {}).get("url", endpoint.get("url"))
    if not root_url:
        raise ValueError("Missing root URL")
    with urllib.request.urlopen(root_url, timeout=25) as response:
        root = json.load(response)
        print("Google root HTTP:", response.status)
    print("External type:", endpoint.get("externalType", "none"))
    print("Attributions:", len(endpoint.get("attributions") or []))
    print("Root children:", len(root.get("root", {}).get("children") or []))
    shown = set()
    def describe(node):
        if isinstance(node, dict):
            for key, value in node.items():
                if key in ("uri", "url") and isinstance(value, str):
                    parsed = urllib.parse.urlsplit(value)
                    shape = (parsed.scheme or "relative", parsed.hostname or "same-host",
                             ",".join(urllib.parse.parse_qs(parsed.query)))
                    if shape not in shown:
                        shown.add(shape)
                        print("Content URL shape:", *shape)
                elif isinstance(value, (dict, list)):
                    describe(value)
        elif isinstance(node, list):
            for value in node:
                describe(value)
    describe(root)
except Exception as error:
    print("Probe failed:", type(error).__name__,
          "HTTP=" + str(error.code) if isinstance(error, urllib.error.HTTPError) else "")
    raise SystemExit(1)
