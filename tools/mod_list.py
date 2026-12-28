"""List of all mods and versions of the play profile -> docs/ru/04-friend.md, between the two "mods" marks.

Usage:
    py -3 -I tools/mod_list.py

Run it after every change of the profile: both players need the same mods in the same versions.
"""
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from gamedata import PROFILES, ROOT  # noqa: E402

PROFILE = "DuoArsenal"
ADDED = {"Localia-DeadBodyFix", "randomuserhi-ShooterBugFix", "Dinorush-MeleeSwingCustomization", "Dinorush-BetterMeleeHitbox"}


def mods() -> list[tuple[str, str, bool]]:
    found = []
    for item in re.split(r"(?m)^- ", (PROFILES / PROFILE / "mods.yml").read_text(encoding="utf-8"))[1:]:
        def value(key: str) -> str:
            return re.search(rf"(?m)^\s*{key}: (\S+)", item).group(1)
        found.append((value("name"), ".".join(value(k) for k in ("major", "minor", "patch")), value("enabled") == "true"))
    return found


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    rows = ["| Мод | Версия | Заметка |", "|---|---|---|"]
    for name, version, enabled in sorted(mods(), key=lambda m: m[0].lower()):
        author, _, mod = name.partition("-")
        if name == "SLoSkady-DuoArsenal":
            note = "**наш пак, ставится из zip**"
        elif not enabled:
            note = "выключен, другу можно не ставить"
        else:
            note = "добавлен на этапе 1" if name in ADDED else ""
        link = mod if name == "SLoSkady-DuoArsenal" else f"[{mod}](https://thunderstore.io/c/gtfo/p/{author}/{mod}/)"
        rows.append(f"| {author} / {link} | {version} | {note} |")
    target = ROOT / "docs" / "ru" / "04-friend.md"
    text = target.read_text(encoding="utf-8")
    new, count = re.subn(r"(?s)(<!-- mods:start -->\n).*?(<!-- mods:end -->)", lambda m: m.group(1) + "\n".join(rows) + "\n" + m.group(2), text)
    if count != 1:
        raise SystemExit("The marks <!-- mods:start --> and <!-- mods:end --> were not found")
    target.write_text(new, encoding="utf-8", newline="\n")
    print(f"{len(rows) - 2} mods -> {target.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
