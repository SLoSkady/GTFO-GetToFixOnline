"""Start GTFO with a chosen r2modman profile, wait for a log line, close it and report what happened.

Usage:
    py -3 -I tools/run_game.py <profile name> [--until REGEX] [--max SECONDS] [--after SECONDS] [-- game args]
    py -3 -I tools/run_game.py DuoArsenal-Dev --bench     (stays open for tools/bench/bench.py, up to 3 hours)
    py -3 -I tools/run_game.py DuoArsenal-Dev --play      (the same for a person: own settings and sound, no time limit; see tools/dev.py)

While the game runs, test settings are used (window, no sound, 60 fps). The user's settings and favourite loadout files
are saved before the start and put back after the exit, also when the script fails. Only the game process started here
is ever closed.
"""
import argparse
import ctypes
import json
import os
import re
import shutil
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
GAME = Path(r"E:\SteamLibrary\steamapps\common\GTFO")
PROFILES = Path(os.environ["APPDATA"]) / "r2modmanPlus-local" / "GTFO" / "profiles"
SAVES = Path(os.environ["USERPROFILE"]) / "AppData" / "LocalLow" / "10 Chambers Collective" / "GTFO"
SETTINGS = SAVES / "GTFO_Settings.txt"
STATE = ROOT / ".work" / "state"
KEEP = ("GTFO_Settings.txt", "GTFO_Favorites.txt", "GTFO_BotFavorites.txt")  # the game rewrites these during tests
# The title screen: from there on the game waits for a key press
MENU = r"CHANGE STATE FROM ?:? ?\w+ TO ?:? ?Offline"


def game_running() -> bool:
    out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq GTFO.exe", "/NH"], capture_output=True, text=True, errors="replace")
    return "GTFO.exe" in out.stdout


def saved(name: str) -> Path:
    return STATE / name.replace(".txt", ".user.txt")


def test_settings_on() -> None:
    STATE.mkdir(parents=True, exist_ok=True)
    for name in KEEP:  # a copy left by a broken run is the user's original: never overwrite it
        if (SAVES / name).exists() and not saved(name).exists():
            shutil.copy2(SAVES / name, saved(name))
    data = json.loads(saved(SETTINGS.name).read_text(encoding="utf-8-sig"))

    def put(node, name, value):
        if isinstance(node, dict):
            for key, item in node.items():
                if key == name and isinstance(item, dict) and "Value" in item:
                    if isinstance(value, dict):
                        item["Value"].update(value)
                    else:
                        item["Value"] = value
                else:
                    put(item, name, value)

    put(data, "MasterVolume", 0.0)
    put(data, "FullScreen", 3)  # UnityEngine.FullScreenMode.Windowed
    put(data, "Resolution", {"x": 1280.0, "y": 720.0})
    put(data, "TargetFramerate", 60)
    SETTINGS.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def test_settings_off() -> None:
    for name in KEEP:
        if saved(name).exists():
            shutil.copy2(saved(name), SAVES / name)
            saved(name).unlink()


def close(process: subprocess.Popen) -> str:
    if process.poll() is not None:
        return f"already exited with code {process.returncode}"
    subprocess.run(["taskkill", "/PID", str(process.pid)], capture_output=True)
    try:
        process.wait(12)
        return "closed normally"
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(10)
        return "had to be killed"


def read(path: Path) -> str:
    try:
        return path.read_text(encoding="utf-8", errors="replace")
    except OSError:
        return ""


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    argv, extra = sys.argv[1:], []
    if "--" in argv:
        cut = argv.index("--")
        argv, extra = argv[:cut], argv[cut + 1:]
    parser = argparse.ArgumentParser()
    parser.add_argument("profile")
    parser.add_argument("--until", default=MENU)
    parser.add_argument("--max", type=float, default=100)
    parser.add_argument("--after", type=float, default=15)
    parser.add_argument("--bench", action="store_true")
    parser.add_argument("--play", action="store_true")
    args = parser.parse_args(argv)
    if args.bench or args.play:
        extra += ["--bench", str(ROOT / ".work" / "bench")]
        args.until, args.max, args.after = "BENCH QUIT", 24 * 3600 if args.play else 3 * 3600, 0

    bepinex = PROFILES / args.profile / "BepInEx"
    target = bepinex / "core" / "BepInEx.Unity.IL2CPP.dll"
    if not target.is_file():
        raise SystemExit(f"No BepInEx in profile {args.profile}")
    if game_running():
        raise SystemExit("GTFO is already running: not started by this script, so nothing was touched")

    log, player = bepinex / "LogOutput.log", SAVES / "Player.log"
    start_time = time.time()
    marker = re.compile(args.until)
    if not args.play:
        test_settings_on()
    process, found, how = None, None, "not started"
    try:
        process = subprocess.Popen(
            [str(GAME / "GTFO.exe"), "--doorstop-enabled", "true", "--doorstop-target-assembly", str(target), *extra],
            cwd=GAME,
        )
        print(f"GTFO started, process {process.pid}", flush=True)
        while time.time() - start_time < args.max:
            time.sleep(1)
            texts = [read(p) for p in (log, player) if p.exists() and p.stat().st_mtime >= start_time]
            hit = next((m for m in (marker.search(t) for t in texts) if m), None)
            if hit:
                found = hit.group(0)
                break
            if process.poll() is not None:
                break
        waited = time.time() - start_time
        if found:
            time.sleep(args.after)
        how = close(process)
    finally:
        if process is not None and process.poll() is None:
            process.kill()
        time.sleep(1)
        if not args.play:
            test_settings_off()

    text = read(log)
    print(f"profile {args.profile}: marker {'FOUND: ' + found if found else 'NOT FOUND'} after {waited:.0f} s, game {how}")
    print("plugins:", len(re.findall(r"Loading \[", text)), "| chainloader complete:", "Chainloader startup complete" in text)
    bad = re.findall(r"^\[(?:Error|Fatal)[^\n]*", text, flags=re.M)
    print("errors:", len(bad))
    for line in list(dict.fromkeys(bad))[:25]:
        print("  ", line[:260])
    return 0 if found else 1


if __name__ == "__main__":
    ctypes.windll.kernel32.SetErrorMode(0x8007)  # no crash dialogs that would wait for a click at night
    sys.exit(main())
