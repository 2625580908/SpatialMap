"""Temporarily keep the USB-connected headset awake, relaunch and capture scoped runtime evidence."""
import argparse
import pathlib
import re
import subprocess

parser = argparse.ArgumentParser()
parser.add_argument("--device", required=True)
parser.add_argument("--logs-dir", type=pathlib.Path, required=True)
args = parser.parse_args()
logs = args.logs_dir
logs.mkdir(parents=True, exist_ok=True)
adb = "C:/Program Files/Unity/Hub/Editor/6000.0.70f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
prefix = [adb, "-s", args.device]
app = "com.picoxr.geosandbox.domestic.search"


def call(*parts):
    return subprocess.run(prefix + list(parts), capture_output=True, text=True, check=True).stdout


original = call("shell", "settings", "get", "global", "stay_on_while_plugged_in").strip()
try:
    call("shell", "svc", "power", "stayon", "usb")
    call("shell", "input", "keyevent", "224")
    call("shell", "am", "force-stop", app)
    call("shell", "am", "start", "-W", "-n", app + "/com.unity3d.player.SpatialAdapterPlayerActivity")
    pid = call("shell", "pidof", app).strip()
    stream = subprocess.Popen(prefix + ["logcat", "--pid=" + pid, "-v", "threadtime",
                                        "Unity:I", "AndroidRuntime:E", "libc:F", "*:S"],
                              stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    try:
        raw, error = stream.communicate(timeout=50)
    except subprocess.TimeoutExpired:
        stream.kill()
        raw, error = stream.communicate()
    raw += error
    (logs / "GeoSandbox-domestic-search-awake-raw.log").write_text(raw, encoding="utf-8")
    safe = re.sub(r"https?://\S+", "[URL REDACTED]", raw)
    safe = re.sub(r"\beyJ[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+){1,2}\b", "[TOKEN REDACTED]", safe)
    safe = re.sub(r"(?i)((?:access_?token|cesiumIonToken|api_?key|tk)\s*[=:]\s*)\S+", r"\1[REDACTED]", safe)
    (logs / "GeoSandbox-domestic-search-awake.log").write_text(safe, encoding="utf-8")
    power = call("shell", "dumpsys", "power")
    state = re.search(r"mWakefulness=(\w+)", power)
    synced = len(re.findall(r"\[GeoSandboxSpatialTiles\] mesh=Synced", safe))
    textures = len(re.findall(r"\[GeoSandboxSpatialTiles\] upload=Success", safe))
    fatal = any(s in safe for s in ("FATAL EXCEPTION", "Fatal signal", "SIGSEGV"))
    png = subprocess.run(prefix + ["exec-out", "screencap", "-p"], capture_output=True, check=True).stdout
    (logs / "GeoSandbox-domestic-search-awake.png").write_bytes(png)
    note = f"pid={pid}; wakefulness={state.group(1) if state else 'unknown'}; nativeMeshSyncRecords={synced}; nativeTextureUploadRecords={textures}; fatal={fatal}.\n"
    (logs / "GeoSandbox-domestic-search-awake-check.txt").write_text(note, encoding="utf-8")
    print(note)
    assert not fatal
finally:
    if original == "null":
        call("shell", "settings", "delete", "global", "stay_on_while_plugged_in")
    else:
        call("shell", "settings", "put", "global", "stay_on_while_plugged_in", original)
