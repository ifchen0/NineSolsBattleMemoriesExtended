"""Build the all-in-one zip: BepInEx (taken from the game folder install) + config + plugin + README.

Usage: python package/make_package.py [game_dir]
Run `dotnet build -c Release` first; the plugin DLL is taken from bin/Release.
"""
import re
import sys
import zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
GAME_DIR = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(r"C:\Program Files (x86)\Steam\steamapps\common\Nine Sols")

# BepInEx loader files at the game root
ROOT_FILES = ["winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt"]
PLUGIN_DLL = REPO / "bin" / "Release" / "NineSolsMemoryPractice.dll"


def plugin_version() -> str:
    text = (REPO / "Plugin.cs").read_text(encoding="utf-8")
    return re.search(r'PluginVersion\s*=\s*"([^"]+)"', text).group(1)


def main() -> None:
    version = plugin_version()
    if not PLUGIN_DLL.exists():
        sys.exit(f"Missing {PLUGIN_DLL}; run dotnet build -c Release first")

    cfg = (GAME_DIR / "BepInEx" / "config" / "BepInEx.cfg").read_text(encoding="utf-8")
    # The game destroys the BepInEx manager object unless it is hidden; the plugin does not run without this
    if not re.search(r"^HideManagerGameObject\s*=\s*true", cfg, re.MULTILINE):
        sys.exit("BepInEx.cfg in the game folder does not have HideManagerGameObject = true")

    dist = REPO / "dist"
    dist.mkdir(exist_ok=True)
    out = dist / f"NineSolsMemoryPractice-v{version}.zip"
    readme = (REPO / "package" / "README.txt").read_text(encoding="utf-8").replace("{VERSION}", f"v{version}")

    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for name in ROOT_FILES:
            z.write(GAME_DIR / name, name)
        for f in sorted((GAME_DIR / "BepInEx" / "core").iterdir()):
            z.write(f, f"BepInEx/core/{f.name}")
        z.writestr("BepInEx/config/BepInEx.cfg", cfg)
        z.write(PLUGIN_DLL, "BepInEx/plugins/NineSolsMemoryPractice/NineSolsMemoryPractice.dll")
        # UTF-8 BOM so Windows Notepad shows the Chinese text correctly
        z.writestr("README.txt", "\ufeff" + readme.replace("\n", "\r\n"))
        z.writestr("LICENSE.txt", (REPO / "LICENSE").read_text(encoding="utf-8").replace("\n", "\r\n"))

    print(out)
    for info in zipfile.ZipFile(out).infolist():
        print(f"  {info.file_size:>9}  {info.filename}")


if __name__ == "__main__":
    main()
