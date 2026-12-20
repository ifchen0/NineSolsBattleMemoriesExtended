"""Build the all-in-one zip: installer scripts + BepInEx (taken from the game folder install) + config + plugin + README.

Zip layout:
  Install.bat / Uninstall.bat  double-click install / uninstall (run installer/*.ps1)
  installer/             PowerShell scripts doing the work
  files/                 everything that goes into the game folder (also used for manual install)
  README.txt, LICENSE.txt

Usage: python package/make_package.py [game_dir]
Run `dotnet build -c Release` first; the plugin DLL is taken from bin/Release.
"""
import re
import sys
import zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
PACKAGE = REPO / "package"
GAME_DIR = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(r"C:\Program Files (x86)\Steam\steamapps\common\Nine Sols")

# BepInEx loader files at the game root (keep in sync with $LoaderFiles in installer/common.ps1)
ROOT_FILES = ["winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt"]
PLUGIN_DLL = REPO / "bin" / "Release" / "NineSolsMemoryPractice.dll"

# The .bat files stay ASCII so cmd reads them the same under every code page
BATCH_FILES = {
    "Install.bat": "install.ps1",
    "Uninstall.bat": "uninstall.ps1",
}
BATCH_TEMPLATE = '@echo off\r\npowershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\\{script}"\r\n'


def plugin_version() -> str:
    text = (REPO / "Plugin.cs").read_text(encoding="utf-8")
    return re.search(r'PluginVersion\s*=\s*"([^"]+)"', text).group(1)


def crlf(text: str) -> str:
    return text.replace("\r\n", "\n").replace("\n", "\r\n")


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
    out = dist / f"NineSolsBattleMemoriesExtended-v{version}.zip"
    readme = (PACKAGE / "README.txt").read_text(encoding="utf-8").replace("{VERSION}", f"v{version}")

    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for name, script in BATCH_FILES.items():
            z.writestr(name, BATCH_TEMPLATE.format(script=script))
        # UTF-8 BOM: Windows PowerShell 5.1 reads BOM-less scripts as ANSI and garbles the Chinese messages
        for ps1 in sorted((PACKAGE / "installer").glob("*.ps1")):
            z.writestr(f"installer/{ps1.name}", "\ufeff" + crlf(ps1.read_text(encoding="utf-8")))

        for name in ROOT_FILES:
            z.write(GAME_DIR / name, f"files/{name}")
        for f in sorted((GAME_DIR / "BepInEx" / "core").iterdir()):
            z.write(f, f"files/BepInEx/core/{f.name}")
        z.writestr("files/BepInEx/config/BepInEx.cfg", cfg)
        z.write(PLUGIN_DLL, "files/BepInEx/plugins/NineSolsMemoryPractice/NineSolsMemoryPractice.dll")

        # UTF-8 BOM so Windows Notepad shows the Chinese text correctly
        z.writestr("README.txt", "\ufeff" + crlf(readme))
        z.writestr("LICENSE.txt", crlf((REPO / "LICENSE").read_text(encoding="utf-8")))

    print(out)
    for info in zipfile.ZipFile(out).infolist():
        print(f"  {info.file_size:>9}  {info.filename}")


if __name__ == "__main__":
    main()
