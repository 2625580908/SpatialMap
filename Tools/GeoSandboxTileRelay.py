"""Loopback-only live tile relay for an adb reverse USB connection."""
import argparse
import copy
import json
import pathlib
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ROOT = pathlib.Path(__file__).resolve().parents[1]


class TileService:
    def __init__(self, port, config_path):
        self.config = json.loads(config_path.read_text("utf-8-sig"))
        self.base = f"http://127.0.0.1:{port}"
        self.lock = threading.Lock()
        self.endpoint = None
        self.expires = 0
        self.counts = {"json": 0, "binary": 0, "errors": 0}

    @staticmethod
    def fetch(url):
        with urllib.request.urlopen(urllib.request.Request(url, headers={
                "User-Agent": "GeoSandbox-USB-TileRelay/1.0"}), timeout=30) as response:
            # Validate redirects before accepting any response.
            if urllib.parse.urlsplit(response.url).hostname not in ("api.cesium.com", "tile.googleapis.com"):
                raise ValueError("Unexpected upstream")
            return response.read(), response.headers.get("Content-Type", "application/octet-stream")

    def get_endpoint(self):
        with self.lock:
            if self.endpoint is None or time.monotonic() >= self.expires:
                url = "https://api.cesium.com/v1/assets/{}/endpoint?{}".format(
                    self.config["cesiumIonAssetId"], urllib.parse.urlencode({
                        "access_token": self.config["cesiumIonToken"]}))
                data, _ = self.fetch(url)
                endpoint = json.loads(data)
                root = endpoint.get("options", {}).get("url") or endpoint.get("url")
                if not root or urllib.parse.urlsplit(root).hostname != "tile.googleapis.com":
                    raise ValueError("Configured asset is not Google photorealistic tiles")
                self.endpoint = endpoint
                self.expires = time.monotonic() + 180
            return copy.deepcopy(self.endpoint)

    def local_url(self, url):
        parsed = urllib.parse.urlsplit(url)
        if parsed.scheme != "https" or parsed.hostname != "tile.googleapis.com" or parsed.port not in (None, 443):
            raise ValueError("Unsupported tile origin")
        return self.base + "/google" + parsed.path + ("?" + parsed.query if parsed.query else "")

    def rewrite(self, value, source):
        """Resolve each content URI against its own JSON, keeping key and session."""
        if isinstance(value, dict):
            for key, item in value.items():
                if key in ("uri", "url") and isinstance(item, str) and not item.startswith("data:"):
                    absolute = urllib.parse.urljoin(source, item)
                    parsed = urllib.parse.urlsplit(absolute)
                    fields = urllib.parse.parse_qs(parsed.query, keep_blank_values=True)
                    root = self.get_endpoint()
                    root_url = root.get("options", {}).get("url") or root.get("url")
                    root_fields = urllib.parse.parse_qs(urllib.parse.urlsplit(root_url).query)
                    # Google content URIs carry session, but omit the root API key.
                    if "key" not in fields and root_fields.get("key"):
                        query = parsed.query + ("&" if parsed.query else "") + urllib.parse.urlencode({
                            "key": root_fields["key"][0]})
                        absolute = urllib.parse.urlunsplit(parsed._replace(query=query))
                    value[key] = self.local_url(absolute)
                elif isinstance(item, (dict, list)):
                    self.rewrite(item, source)
        elif isinstance(value, list):
            for item in value:
                self.rewrite(item, source)
        return value

    def handle(self, path):
        parsed = urllib.parse.urlsplit(path)
        if parsed.path == "/health":
            return json.dumps({"service": "GeoSandboxTileRelay", **self.counts}).encode(), "application/json"
        expected = f"/ion/v1/assets/{self.config['cesiumIonAssetId']}/endpoint"
        if parsed.path == expected:
            endpoint = self.get_endpoint()
            if endpoint.get("options", {}).get("url"):
                endpoint["options"]["url"] = self.local_url(endpoint["options"]["url"])
            if endpoint.get("url"):
                endpoint["url"] = self.local_url(endpoint["url"])
            return json.dumps(endpoint).encode(), "application/json"
        if not parsed.path.startswith("/google/v1/3dtiles/") or ".." in parsed.path:
            raise FileNotFoundError()
        upstream = "https://tile.googleapis.com" + parsed.path[len("/google"):]
        if parsed.query:
            upstream += "?" + parsed.query
        data, content_type = self.fetch(upstream)
        if "json" in content_type or data.lstrip().startswith(b"{"):
            data = json.dumps(self.rewrite(json.loads(data), upstream), separators=(",", ":")).encode()
            self.counts["json"] += 1
            content_type = "application/json"
        else:
            self.counts["binary"] += 1
        print(f"Tiles JSON={self.counts['json']} binary={self.counts['binary']} errors={self.counts['errors']}", flush=True)
        return data, content_type


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass  # Request URLs contain API keys; never print them.

    def do_GET(self):
        try:
            data, content_type = self.server.service.handle(self.path)
            status = 200
        except FileNotFoundError:
            data, content_type, status = b'{"error":"route"}', "application/json", 404
        except Exception as error:
            self.server.service.counts["errors"] += 1
            status = error.code if isinstance(error, urllib.error.HTTPError) else 502
            data, content_type = b'{"error":"upstream"}', "application/json"
            print(f"Upstream failure HTTP={status} type={type(error).__name__}", flush=True)
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        try:
            self.wfile.write(data)
        except (BrokenPipeError, ConnectionResetError):
            pass


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=8765)
    parser.add_argument("--config", type=pathlib.Path,
                        default=ROOT / "Assets/GeoSandbox/Resources/GeoSandboxPicoConfig.json")
    args = parser.parse_args()
    service = TileService(args.port, args.config)
    try:
        service.get_endpoint()
    except Exception as error:
        print("Cannot resolve live map asset:", type(error).__name__, flush=True)
        return 1
    server = ThreadingHTTPServer(("127.0.0.1", args.port), Handler)
    server.daemon_threads = True
    server.service = service
    print(f"GeoSandboxTileRelay ready on loopback port {args.port}; upstream=Google", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
