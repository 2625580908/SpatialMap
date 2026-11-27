"""Clean only generated outputs in the domestic build copy, with Windows long paths."""
import pathlib
import shutil
import sys

root = (pathlib.Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else
        pathlib.Path(__file__).resolve().parents[1] / "Temp/GeoSandboxDomesticBuild")
for relative in ("Library/Bee/Android/Prj", "Library/PlayerDataCache/Android",
                 "Temp/SpatialAdapterExport", "Temp/SpatialAdapterExportBackup",
                 "Assets/StreamingAssets/SpatialAdapterExport"):
    path = root / relative
    if path.exists():
        shutil.rmtree("\\\\?\\" + str(path))
        print("Cleaned generated output:", relative)
