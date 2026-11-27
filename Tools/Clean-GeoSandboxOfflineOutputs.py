"""Remove only generated outputs from the isolated offline build project."""
import pathlib
import shutil
import sys

root = pathlib.Path(__file__).resolve().parents[1]
isolated = root / "Temp/GeoSandboxOfflineBuild"
if "--scratch" in sys.argv:
    targets = [root / "Temp/GeoSandboxOfflineBuild", root / "Temp/GeoSandboxUnity",
               root / "Temp/GeoSandbox-offline-rejected.apk"]
else:
    targets = [isolated / relative for relative in (
        "Library/Bee/Android/Prj", "Library/PlayerDataCache/Android",
        "Temp/SpatialAdapterExport", "Temp/SpatialAdapterExportBackup",
        "Assets/StreamingAssets/SpatialAdapterExport",
    )]
for path in targets:
    extended = "\\\\?\\" + str(path)
    if path.exists():
        if path.is_dir():
            shutil.rmtree(extended)
        else:
            pathlib.Path(extended).unlink()
        print("Cleaned isolated generated output:", path.relative_to(root))
