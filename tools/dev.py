"""Menu for quick play testing in the Dev profile: start the game right in R1A1, hand out items, endless ammo, enemies.

Usage: double-click tools/dev.cmd, or  py -3 -I tools/dev.py

Works only with the DuoArsenal-Dev profile (it has the test plugin). The player's own settings are not touched.
"""
import subprocess
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from gamedata import ROOT, load_sources  # noqa: E402
from run_game import PROFILES, game_running, read  # noqa: E402

PROFILE = "DuoArsenal-Dev"
LOG = PROFILES / PROFILE / "BepInEx" / "LogOutput.log"
MENU = """
 1  Запустить игру и сразу зайти в R1A1 (около трёх минут)
 2  Выдать себе предмет из пака
 3  Бесконечный запас патронов: включить или выключить
 4  Не получать урон: включить или выключить
 5  Поставить врагов перед собой
 6  Убрать врагов рядом
 0  Выйти из меню (игра останется открытой)"""
ENEMIES = [("страйкеры", 24, 13, 6), ("шутеры", 26, 11, 4), ("скаут", 20, 20, 1), ("чарджеры", 30, 30, 4), ("большой страйкер", 28, 16, 1),
           ("большой шутер", 18, 18, 1), ("паунсер", 46, 46, 1), ("мамка", 36, 36, 1), ("танк", 29, 29, 1)]


def bench(script: str, *args: str, timeout: int = 30, quiet: bool = False) -> bool:
    command = [sys.executable, "-I", "-X", "utf8", str(ROOT / "tools" / "bench" / "bench.py"), str(ROOT / "tools" / "bench" / "scripts" / script),
               "--timeout", str(timeout)]
    done = subprocess.run(command + (["--", *args] if args else []), capture_output=True, text=True, encoding="utf-8", errors="replace")
    if not quiet:
        for line in done.stdout.splitlines():
            if not line.startswith("#DONE") or "error" in line:
                print("  " + line[:200])
    return done.returncode == 0


def start() -> None:
    if game_running():
        print("  Игра уже запущена. Закрой её и выбери этот пункт ещё раз.")
        return
    began = time.time()
    subprocess.Popen([sys.executable, "-I", "-X", "utf8", str(ROOT / "tools" / "run_game.py"), PROFILE, "--play"],
                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
    print("  Игра запускается, жду главное меню...")
    while not (LOG.exists() and LOG.stat().st_mtime >= began and "BENCH READY" in read(LOG)):
        if time.time() - began > 150:
            print(f"  Игра не ответила за две с половиной минуты. Посмотри лог: {LOG}")
            return
        time.sleep(1)
    print("  Создаю приватное лобби R1A1...")
    if not bench("lobby.cs", timeout=120, quiet=True):
        print("  В лобби попасть не вышло: дойди до него сам, остальные пункты меню работают на уровне.")
        return
    print("  Спускаюсь на уровень...")
    for _ in range(4):
        if bench("drop.cs", timeout=70, quiet=True):
            print("  Готово, ты на уровне.")
            return
    print("  Уровень не загрузился. Нажми «Готово» в лобби сам.")


def pick(names: list[str], question: str) -> int | None:
    for number, name in enumerate(names, 1):
        print(f"  {number:2}  {name}")
    answer = input(question).strip()
    return int(answer) - 1 if answer.isdigit() and 0 < int(answer) <= len(names) else None


def main() -> None:
    for stream in (sys.stdout, sys.stdin):
        stream.reconfigure(encoding="utf-8")
    items = load_sources("guns") + load_sources("melee") + load_sources("gadgets")
    print("Проверка DuoArsenal, профиль " + PROFILE)
    while True:
        print(MENU)
        try:
            answer = input("Номер: ").strip()
            if answer == "1":
                start()
            elif answer == "2":
                choice = pick([f"{item['name']}: {item['hud'].lower()}" for item in items], "Какой предмет: ")
                if choice is not None:
                    bench("play.cs", "give", str(items[choice]["id"]))
            elif answer == "3":
                bench("play.cs", "ammo")
            elif answer == "4":
                bench("play.cs", "god")
            elif answer == "5":
                choice = pick([name for name, *_ in ENEMIES], "Каких врагов: ")
                if choice is not None:
                    _, asleep, awake, count = ENEMIES[choice]
                    wave = input("Спящих (Enter) или уже бегущих на тебя (1): ").strip() == "1"
                    bench("play.cs", "enemies", str(awake if wave else asleep), str(count), "wave" if wave else "sleep")
            elif answer == "6":
                bench("play.cs", "clear")
            elif answer == "0":
                return
        except (EOFError, KeyboardInterrupt):
            return


if __name__ == "__main__":
    main()
