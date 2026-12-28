"""One archive for the second player: the mod list for r2modman, our zip and the instructions.

Usage:
    py -3 -I tools/friend_pack.py

Reads the profile DuoArsenal (it must have been started once with the current version, the code of the data comes from its log).
The .r2z is the format of r2modman's own "Export profile": a zip with export.r2x. Our pack is left out of the list, because
r2modman cannot find it on Thunderstore, and so are the mods that are switched off. Settings are not sent: every mod in the
profile runs on its defaults, and the files could hold something personal.
"""
import json
import os
import re
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PROFILE = Path(os.environ["APPDATA"]) / "r2modmanPlus-local" / "GTFO" / "profiles" / "DuoArsenal"
CACHE = PROFILE.parent.parent / "cache"
RELEASE = ROOT / ".work" / "release"
OURS = "SLoSkady-DuoArsenal"


def mods() -> list[tuple[str, str, bool]]:
    found = []
    for item in re.split(r"(?m)^- ", (PROFILE / "mods.yml").read_text(encoding="utf-8"))[1:]:
        def field(key: str) -> str:
            return re.search(rf"(?m)^\s*{key}: (\S+)", item)[1]
        found.append((field("name"), ".".join(field(k) for k in ("major", "minor", "patch")), field("enabled") == "true"))
    return found


def export(chosen: list[tuple[str, str, bool]]) -> str:
    lines = ["profileName: DuoArsenal", "mods:"]
    for name, version, _ in chosen:
        major, minor, patch = version.split(".")
        lines += [f"  - name: {name}", "    version:", f"      major: {major}", f"      minor: {minor}", f"      patch: {patch}", "    enabled: true"]
    return "\n".join(lines) + "\n"


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    version = json.loads((ROOT / "pack" / "manifest.json").read_text(encoding="utf-8"))["version_number"]
    pack = RELEASE / f"{OURS}-{version}.zip"
    if not pack.is_file():
        raise SystemExit(f"No {pack.name}: run tools/build_pack.py first")
    every = mods()
    if (OURS, version, True) not in every:
        raise SystemExit(f"The profile DuoArsenal does not have {OURS} {version}")
    log = (PROFILE / "BepInEx" / "LogOutput.log").read_text(encoding="utf-8", errors="replace")
    code = re.search(rf"DuoArsenal {re.escape(version)}, data (\w+)", log)
    if not code:
        raise SystemExit(f"Start the profile DuoArsenal once with version {version}: its log has another one")
    chosen = [m for m in every if m[2] and m[0] != OURS]
    size = sum(f.stat().st_size for name, v, _ in chosen for f in [CACHE / name / f"{v}.zip"] if f.is_file())
    text = (ROOT / "tools" / "friend_readme.txt").read_text(encoding="utf-8").format(
        version=version, data=code[1], pack=pack.name, mods=len(chosen), size=round(size / 1e6) or "около 45")

    list_file = RELEASE / "DuoArsenal.r2z"
    with zipfile.ZipFile(list_file, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("export.r2x", export(chosen))
    target = RELEASE / f"GTFO-DuoArsenal-dlya-druga-{version}.zip"
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("Как установить.txt", text.replace("\n", "\r\n").encode("utf-8-sig"))
        z.write(list_file, list_file.name)
        z.write(pack, pack.name)
    with zipfile.ZipFile(target) as z:
        if z.testzip():
            raise SystemExit("The archive is damaged")
        for info in z.infolist():
            print(f"  {info.file_size:>8} {info.filename}")
    print(f"{target} ({target.stat().st_size / 1000:.0f} KB), mods in the list: {len(chosen)}, off: {[m[0] for m in every if not m[2]]}")


if __name__ == "__main__":
    main()
