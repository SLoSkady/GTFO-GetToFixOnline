"""Put an unpacked Thunderstore package into an r2modman profile and list it in mods.yml.

Usage:
    py -3 -I tools/install_mod.py <profile_dir> <Namespace> <unpacked_package_dir> [more package dirs of the same form]
    (several packages: repeat the pair <Namespace> <dir>)

The layout is the one r2modman uses: BepInEx/plugins/<Namespace>-<Name>/. The profile "Default" is refused on purpose:
it is the user's own profile and must stay as it is.
"""
import json
import re
import shutil
import sys
from pathlib import Path

# Folders of a package that r2modman maps to a place of their own instead of the plugin folder
SPECIAL = {"plugins", "patchers", "config", "core", "monomod", "assets", "custom", "gamedata", "bepinex"}


def entry(namespace: str, manifest: dict, online: bool = True) -> str:
    full = f"{namespace}-{manifest['name']}"
    major, minor, patch = manifest["version_number"].split(".")
    deps = manifest.get("dependencies") or []
    deps_text = "\n" + "\n".join(f"    - {d}" for d in deps) if deps else " []"
    url = f"https://thunderstore.io/c/gtfo/p/{namespace}/{manifest['name']}/" if online else manifest.get("website_url", "")
    return (
        "- manifestVersion: 1\n"
        f"  name: {full}\n"
        f"  authorName: {namespace}\n"
        f"  websiteUrl: {url}\n"
        f"  displayName: {manifest['name']}\n"
        f"  description: {json.dumps(manifest.get('description', ''), ensure_ascii=False)}\n"
        "  gameVersion: '0'\n"
        "  networkMode: both\n"
        "  packageType: other\n"
        "  installMode: managed\n"
        "  installedAtTime: 0\n"
        "  loaders: []\n"
        f"  dependencies:{deps_text}\n"
        "  incompatibilities: []\n"
        "  optionalDependencies: []\n"
        "  versionNumber:\n"
        f"    major: {int(major)}\n"
        f"    minor: {int(minor)}\n"
        f"    patch: {int(patch)}\n"
        "  enabled: true\n"
        f"  onlineSource: {str(online).lower()}\n"
        "  trustedPackage: false\n"
    )


def drop_entry(text: str, full: str) -> str:
    """Remove an older entry of the same mod, so that the list never holds it twice."""
    parts = re.split(r"(?m)^(?=- manifestVersion:)", text)
    return "".join(p for p in parts if not re.search(rf"(?m)^  name: {re.escape(full)}\s*$", p))


def register(profile: Path, namespace: str, manifest: dict, online: bool = True) -> None:
    """Put the mod into mods.yml, the list that r2modman shows. online=False marks a local mod that is not on Thunderstore."""
    if profile.name.lower() == "default":
        raise SystemExit("The profile Default belongs to the user: not changed")
    mods = profile / "mods.yml"
    text = drop_entry(mods.read_text(encoding="utf-8"), f"{namespace}-{manifest['name']}")
    if text and not text.endswith("\n"):
        text += "\n"
    mods.write_text(text + entry(namespace, manifest, online), encoding="utf-8", newline="\n")


def install(profile: Path, namespace: str, package: Path) -> None:
    manifest = json.loads((package / "manifest.json").read_text(encoding="utf-8-sig"))
    full = f"{namespace}-{manifest['name']}"
    special = [p.name for p in package.iterdir() if p.is_dir() and p.name.lower() in SPECIAL]
    if special:
        raise SystemExit(f"{full}: folders {special} need a layout this script does not know yet")
    target = profile / "BepInEx" / "plugins" / full
    if target.exists():
        shutil.rmtree(target)
    shutil.copytree(package, target)
    register(profile, namespace, manifest)
    print(f"{profile.name}: {full} {manifest['version_number']}")


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    profile = Path(sys.argv[1])
    if profile.name.lower() == "default":
        raise SystemExit("The profile Default belongs to the user: not changed")
    if not (profile / "mods.yml").is_file():
        raise SystemExit(f"Not an r2modman profile: {profile}")
    rest = sys.argv[2:]
    for namespace, package in zip(rest[::2], rest[1::2]):
        install(profile, namespace, Path(package))


if __name__ == "__main__":
    main()
