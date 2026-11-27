"""Remove this task's isolated build copies after verified outputs were copied back."""
import pathlib
import shutil

root = pathlib.Path(__file__).resolve().parents[1]
assert (root / "Builds/GeoSandbox-PICO-Spatial-Domestic.apk").is_file()
assert (root / "Assets/Scenes/GeoSandboxDomestic.unity").is_file()
assert "PASS:" in (root / "Logs/GeoSandbox-domestic-apk-check.txt").read_text(encoding="utf-8")
assert "PASS:" in (root / "Logs/GeoSandbox-domestic-live-check.txt").read_text(encoding="utf-8")
for relative in ("Temp/GeoSandboxDomesticBuild", "Temp/GeoSandboxUnity", "Temp/GeoSandboxDomesticCompile"):
    path = root / relative
    if path.exists():
        shutil.rmtree("\\\\?\\" + str(path))
        print("Removed isolated task scratch:", relative)
