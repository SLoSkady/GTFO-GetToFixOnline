"""Compile a small C# script and run it inside the running game (see plugin/TestBench.cs).

Usage:
    py -3 -I tools/bench/bench.py <script.cs> [--timeout SECONDS] [--profile NAME] [-- script args]

The game must have been started with:  py -3 -I tools/run_game.py DuoArsenal-Dev --bench
Every script is compiled together with all files of tools/bench/lib. The answer is printed as it arrives.
"""
import argparse
import os
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
BENCH = ROOT / ".work" / "bench"
PROFILES = Path(os.environ["APPDATA"]) / "r2modmanPlus-local" / "GTFO" / "profiles"
DOTNET = Path(os.environ["ProgramFiles"]) / "dotnet"
SKIP = {"netstandard.dll", "newtonsoft.json.dll"}  # these two clash with the .NET and BepInEx ones


def newest(folder: Path) -> Path:
    found = sorted((p for p in folder.iterdir() if p.is_dir()), key=lambda p: [int(x) if x.isdigit() else 0 for x in p.name.split(".")])
    return found[-1]


def references(profile: str) -> list[Path]:
    bepinex = PROFILES / profile / "BepInEx"
    packs = Path(os.environ["USERPROFILE"]) / ".nuget" / "packages" / "microsoft.netcore.app.ref"
    refs = list((newest(packs) / "ref" / "net6.0").glob("*.dll"))
    core = ("BepInEx.Core", "BepInEx.Unity.IL2CPP", "0Harmony", "Il2CppInterop.Runtime", "Il2CppInterop.Common")
    refs += [bepinex / "core" / f"{name}.dll" for name in core]
    refs += [p for p in (bepinex / "interop").glob("*.dll") if p.name.lower() not in SKIP]
    refs += [bepinex / "plugins" / "DuoArsenal-TestBench" / "DuoArsenal.TestBench.dll"]
    mods = ("SLoSkady-DuoArsenal/DuoArsenal.dll", "Dinorush-ExtraToolCustomization/ExtraToolCustomization.dll")
    refs += [p for p in (bepinex / "plugins" / mod for mod in mods) if p.is_file()]
    return refs


def compile_script(script: Path, name: str, profile: str) -> Path:
    csc = newest(DOTNET / "sdk") / "Roslyn" / "bincore" / "csc.dll"
    build = BENCH / "build"
    build.mkdir(parents=True, exist_ok=True)
    target = build / f"{name}.dll"
    lines = ["-nologo", "-utf8output", "-preferreduilang:en-US", "-target:library", "-unsafe", "-optimize+", "-debug:embedded", "-langversion:latest", "-nostdlib",
             "-nowarn:CS1701,CS1702,CS0436,CS8632", f'-out:"{target}"']
    lines += [f'-r:"{p}"' for p in references(profile)]
    lines += [f'"{script}"'] + [f'"{p}"' for p in sorted((HERE / "lib").glob("*.cs"))]
    rsp = build / f"{name}.rsp"
    rsp.write_text("\n".join(lines), encoding="utf-8")
    done = subprocess.run([str(DOTNET / "dotnet.exe"), str(csc), "-shared", f"@{rsp}"], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if done.returncode:
        raise SystemExit("Does not compile:\n" + done.stdout[-6000:])
    return target


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    argv, extra = sys.argv[1:], []
    if "--" in argv:
        cut = argv.index("--")
        argv, extra = argv[:cut], argv[cut + 1:]
    parser = argparse.ArgumentParser()
    parser.add_argument("script", type=Path)
    parser.add_argument("--timeout", type=float, default=60)
    parser.add_argument("--profile", default="DuoArsenal-Dev")
    args = parser.parse_args(argv)

    name = f"{args.script.stem}_{int(time.time() * 1000) % 10**9}"
    dll = compile_script(args.script.resolve(), name, args.profile)
    inbox, answer = BENCH / "in", BENCH / "out" / f"{name}.txt"
    if extra:
        (inbox / f"{name}.args").write_text("\n".join(extra), encoding="utf-8")
    os.replace(dll, inbox / dll.name)

    start, shown = time.time(), 0
    while time.time() - start < args.timeout:
        time.sleep(0.1)
        try:
            text = answer.read_text(encoding="utf-8", errors="replace")
        except OSError:
            continue
        print(text[shown:], end="", flush=True)
        shown = len(text)
        if "#DONE" in text:
            return 0 if "#DONE ok" in text else 1
    print(f"No answer in {args.timeout:.0f} s: is the game running with --bench?")
    return 2


if __name__ == "__main__":
    sys.exit(main())
