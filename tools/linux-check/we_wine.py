#!/usr/bin/env python3
"""Build WorldExplorer for Windows on Linux and run it under Wine, on a virtual screen.

  setup    install Wine, a virtual X screen, screenshot and input tools, fonts (apt; Ubuntu 24.04)
  publish  build WorldExplorer for Windows (win-x64, self-contained) into the work folder. Needs NuGet.
  prefix   make the Wine prefix: boot it, and give it the fonts WPF can't start without
  run      publish, make the prefix if needed, start the app on the virtual screen, wait for its window
           and leave it running. Arguments after the options go to the app; a Linux path to a file that
           exists is passed as its Windows (Z:) path, e.g.  run ~/games/TAVERN.GOB
  shot     save a screenshot of the virtual screen
  stop     close the app (stops Wine)
  env      print the variables to drive the app by hand:  eval "$(python3 tools/linux-check/we_wine.py env)"
  doctor   say what is installed and what is possible here

Run it from anywhere:  python3 tools/linux-check/we_wine.py <command>
See README.md beside this file.
"""
import argparse
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import we_linux  # noqa: E402  (same folder: SDK checks, NuGet check, work folder)

REPO = we_linux.REPO
APP_PROJECT = we_linux.SOLUTION_DIR / "WorldExplorer" / "WorldExplorer.csproj"
EXE = "WorldExplorer.exe"
SCREEN = "1600x1000x24"

# Wine's own install prompts for Mono and Gecko come from mscoree and mshtml. They are switched off while the
# prefix boots, and ONLY then: at run time Wine's mscoree must be there, because Wine's loader hands every
# IL-only DLL (System.Runtime.dll and the other facades, JetBlackEngineLib.dll) to it. With "mscoree=" the app
# dies at once with "Could not load file or assembly 'System.Runtime.dll'. Module not found."
BOOT_OVERRIDES = "mscoree,mshtml=;winemenubuilder.exe=d"
RUN_OVERRIDES = "winemenubuilder.exe=d"

# WPF's fallback fonts ("Global User Interface" etc.) name Arial, Times New Roman and Courier New for Latin text;
# when none of them is installed, WPF stops the app (FailFast in FontFamily.FirstFontFamily) as soon as it lays
# out the first TextBox. Wine has none of them, so the prefix gets Liberation's metric-compatible fonts under
# those names.
FONTS = {"Sans": ("Arial", "arial"), "Serif": ("Times New Roman", "times"), "Mono": ("Courier New", "cour")}
STYLES = {"Regular": ("Regular", ""), "Bold": ("Bold", "bd"), "Italic": ("Italic", "i"), "BoldItalic": ("Bold Italic", "bi")}
FONTS_DONE = ".we-fonts-1"

APT_PACKAGES = ["wine", "wine64", "xvfb", "xdotool", "imagemagick", "x11-utils", "fonts-liberation", "python3-fonttools"]
TOOLS = {"wine": "wine", "wineserver": "wine", "Xvfb": "xvfb", "xdotool": "xdotool", "import": "imagemagick",
         "xdpyinfo": "x11-utils"}


def say(text=""):
    print(text, flush=True)


def folders(args):
    root = we_linux.work_dir(args) / "wine"
    paths = {"root": root, "app": root / "app", "prefix": root / "prefix", "xdg": root / "xdg",
             "log": root / "app.log", "shot": root / "shot.png"}
    root.mkdir(parents=True, exist_ok=True)
    paths["xdg"].mkdir(mode=0o700, exist_ok=True)
    os.chmod(paths["xdg"], 0o700)
    return paths


def display(args):
    return args.display or os.environ.get("WE_WINE_DISPLAY") or ":99"


def wine_env(args, overrides=RUN_OVERRIDES):
    paths = folders(args)
    env = dict(os.environ)
    env.update(WINEPREFIX=str(paths["prefix"]), WINEARCH="win64", WINEDEBUG=os.environ.get("WINEDEBUG", "-all"),
               WINEDLLOVERRIDES=overrides, DISPLAY=display(args),
               XDG_RUNTIME_DIR=str(paths["xdg"]))
    make_server_folder()
    return env


def make_server_folder():
    """Debian's and Ubuntu's wineserver keeps its socket in /run/user/<uid>, whatever XDG_RUNTIME_DIR says. In a container
    that has no such folder it crashes at start ("free(): invalid pointer") and wineboot makes no prefix."""
    folder = Path("/run/user") / str(os.geteuid())
    try:
        folder.mkdir(mode=0o700, parents=True, exist_ok=True)
    except OSError as error:
        say(f"{folder} isn't there and can't be made ({error.strerror}): if Wine stops with \"free(): invalid pointer\", make it.")


def missing_tools():
    return sorted({package for tool, package in TOOLS.items() if not shutil.which(tool)})


def have_fonttools():
    try:
        import fontTools.ttLib  # noqa: F401
        return True
    except ImportError:
        return False


def liberation_folder():
    for candidate in (Path("/usr/share/fonts/truetype/liberation"), Path("/usr/share/fonts/truetype/liberation2")):
        if (candidate / "LiberationSans-Regular.ttf").exists():
            return candidate
    found = next(Path("/usr/share/fonts").rglob("LiberationSans-Regular.ttf"), None) if Path("/usr/share/fonts").is_dir() else None
    return found.parent if found else None


def need_tools():
    gone = missing_tools()
    if not have_fonttools():
        gone.append("python3-fonttools")
    if liberation_folder() is None:
        gone.append("fonts-liberation")
    if gone:
        say(f"Not installed: {', '.join(gone)}. Run: python3 {Path(__file__).relative_to(REPO)} setup")
        return False
    return True


def wine_version():
    if not shutil.which("wine"):
        return None
    done = subprocess.run(["wine", "--version"], text=True, capture_output=True)
    return done.stdout.strip() or None


# ── setup ──

def cmd_setup(args):
    packages = list(APT_PACKAGES)
    if not we_linux.have_sdk():
        packages.append(f"dotnet-sdk-{we_linux.target_framework()[3:].split('.')[0]}.0")
    if not shutil.which("apt-get"):
        say("No apt-get here. Install these some other way: " + ", ".join(packages))
        return 1
    sudo = [] if os.geteuid() == 0 else ["sudo"]
    env = dict(os.environ, DEBIAN_FRONTEND="noninteractive")
    for command in (sudo + ["apt-get", "update", "-q"], sudo + ["apt-get", "install", "-y", "-q"] + packages):
        say("$ " + " ".join(command))
        if subprocess.run(command, env=env).returncode != 0:
            say("apt couldn't install them. On Ubuntu 24.04 Wine comes from noble/universe (archive.ubuntu.com).")
            return 1
    say(f"Installed. {wine_version() or 'wine: not found'}")
    say("Only 64-bit Wine is needed (WorldExplorer is x64); wineboot's \"wine32 is missing\" note can be ignored.")
    return 0


def cmd_doctor(args):
    paths = folders(args)
    version = wine_version()
    say(f"Wine                {version or 'NO'}")
    gone = missing_tools()
    say(f"Screen and tools    {'yes' if not gone else 'missing: ' + ', '.join(gone)}")
    say(f"fontTools, fonts    {'yes' if have_fonttools() and liberation_folder() else 'NO'}")
    say(f".NET SDK            {', '.join(we_linux.sdk_versions()) or 'NO'}")
    reachable = we_linux.nuget_reachable()
    say(f"NuGet reachable     {'yes - publish can build the app' if reachable else 'NO - the app cannot be built here'}")
    app = paths["app"] / EXE
    say(f"Published app       {app if app.exists() else 'not yet (publish)'}")
    say(f"Wine prefix         {paths['prefix'] if (paths['prefix'] / FONTS_DONE).exists() else 'not yet (prefix)'}")
    say(f"Virtual screen      {display(args)} {'running' if screen_up(args) else 'not running (run starts it)'}")
    ok = version and not gone and have_fonttools() and liberation_folder() and we_linux.have_sdk()
    if not ok:
        say(f"To install what is missing: python3 {Path(__file__).relative_to(REPO)} setup")
    return 0 if ok and reachable else 1


# ── publish ──

def cmd_publish(args):
    if not we_linux.need_sdk():
        return 1
    if not we_linux.nuget_reachable():
        say("NuGet (https://api.nuget.org) can't be reached, so the app can't be built: its packages and the Windows")
        say("runtime it is published with come from there. Use we_linux.py (lib, test, app) instead.")
        return 1
    out = folders(args)["app"]
    command = ["dotnet", "publish", str(APP_PROJECT), "-c", args.configuration, "-r", "win-x64", "--self-contained", "true",
               "-p:EnableWindowsTargeting=true", "-o", str(out), "-v", "q", "-nologo", "-clp:NoSummary", "-tl:off"]
    say(f"Publishing WorldExplorer ({args.configuration}, win-x64, self-contained) to {out} ...")
    started = time.time()
    done = we_linux.run(command, timeout=3600)
    errors = sorted({line.strip() for line in (done.stdout + done.stderr).splitlines() if " error " in line})
    if done.returncode != 0:
        say("\n".join(errors[:60]) or (done.stdout + done.stderr)[-3000:])
        say("Publish failed.")
        return 1
    say(f"Published in {time.time() - started:.0f} s.")
    return 0


# ── the Wine prefix ──

def write_fonts(fonts_dir):
    """Liberation's fonts under the names WPF falls back to; returns {file name: full name}."""
    from fontTools.ttLib import TTFont
    source = liberation_folder()
    written = {}
    for key, (family, stem) in FONTS.items():
        for style_key, (style, suffix) in STYLES.items():
            font = TTFont(source / f"Liberation{key}-{style_key}.ttf")
            full = family if style == "Regular" else f"{family} {style}"
            postscript = family.replace(" ", "") + ("" if style == "Regular" else "-" + style.replace(" ", ""))
            names = font["name"]
            names.names = [n for n in names.names if n.nameID not in (1, 2, 3, 4, 6, 16, 17, 21, 22)]
            for name_id, text in ((1, family), (2, style), (3, postscript), (4, full), (6, postscript)):
                names.setName(text, name_id, 3, 1, 0x409)
                names.setName(text, name_id, 1, 0, 0)
            file_name = f"{stem}{suffix}.ttf"
            font.save(fonts_dir / file_name)
            written[file_name] = full
    return written


def cmd_prefix(args):
    if not need_tools():
        return 1
    paths = folders(args)
    prefix = paths["prefix"]
    if (prefix / FONTS_DONE).exists() and not args.fresh:
        say(f"Wine prefix is ready: {prefix}")
        return 0
    if args.fresh and prefix.exists():
        subprocess.run(["wineserver", "-k"], env=wine_env(args), capture_output=True)
        shutil.rmtree(prefix)
    if not (prefix / "system.reg").exists():
        say(f"Booting a new Wine prefix in {prefix} (a minute or so) ...")
        env = wine_env(args, BOOT_OVERRIDES)
        done = subprocess.run(["wineboot", "-i"], env=env, text=True, capture_output=True, timeout=600)
        subprocess.run(["wineserver", "-w"], env=env, timeout=600)
        if not (prefix / "system.reg").exists():
            say((done.stdout + done.stderr)[-3000:])
            say("wineboot didn't make the prefix.")
            return 1
    fonts_dir = prefix / "drive_c" / "windows" / "Fonts"
    fonts_dir.mkdir(parents=True, exist_ok=True)
    written = write_fonts(fonts_dir)
    # WPF finds system fonts through DirectWrite, and Wine's DirectWrite lists the fonts registered here; a file
    # dropped into C:\windows\Fonts without this is not seen.
    reg = paths["root"] / "fonts.reg"
    lines = ["REGEDIT4", "", r"[HKEY_LOCAL_MACHINE\Software\Microsoft\Windows NT\CurrentVersion\Fonts]"]
    lines += [f'"{full} (TrueType)"="{file_name}"' for file_name, full in sorted(written.items())]
    reg.write_text("\r\n".join(lines) + "\r\n", encoding="ascii")
    env = wine_env(args)
    subprocess.run(["wine", "regedit", "/S", str(reg)], env=env, capture_output=True, timeout=300)
    subprocess.run(["wineserver", "-w"], env=env, timeout=300)
    (prefix / FONTS_DONE).write_text("Arial, Times New Roman and Courier New from Liberation\n", encoding="utf-8")
    say(f"Wine prefix is ready: {prefix} ({len(written)} fonts added)")
    return 0


# ── running ──

def screen_up(args):
    if not shutil.which("xdpyinfo"):
        return False
    return subprocess.run(["xdpyinfo"], env=dict(os.environ, DISPLAY=display(args)), capture_output=True).returncode == 0


def start_screen(args):
    if screen_up(args):
        return True
    log = folders(args)["root"] / "xvfb.log"
    subprocess.Popen(["Xvfb", display(args), "-screen", "0", SCREEN, "-nolisten", "tcp"], stdout=open(log, "w"),
                     stderr=subprocess.STDOUT, start_new_session=True)
    for _ in range(50):
        if screen_up(args):
            return True
        time.sleep(0.2)
    say(f"The virtual screen {display(args)} didn't start; see {log}")
    return False


def windows_path(argument):
    path = Path(argument).expanduser()
    if path.exists():
        return "Z:" + str(path.resolve()).replace("/", "\\")
    return argument


def app_window(args):
    done = subprocess.run(["xdotool", "search", "--name", "WorldExplorer"], env=dict(os.environ, DISPLAY=display(args)),
                          text=True, capture_output=True)
    for window in done.stdout.split():
        title = subprocess.run(["xdotool", "getwindowname", window], env=dict(os.environ, DISPLAY=display(args)),
                               text=True, capture_output=True).stdout.strip()
        if title.endswith("WorldExplorer"):
            return window, title
    return None, None


def take_shot(args, path):
    path = Path(path).expanduser().resolve()
    path.parent.mkdir(parents=True, exist_ok=True)
    done = subprocess.run(["import", "-display", display(args), "-window", "root", str(path)], capture_output=True, text=True)
    if done.returncode != 0:
        say(done.stderr.strip())
        return None
    return path


def cmd_run(args):
    if not need_tools():
        return 1
    paths = folders(args)
    if not args.no_publish or not (paths["app"] / EXE).exists():
        if cmd_publish(args) != 0:
            return 1
    if cmd_prefix(args) != 0 or not start_screen(args):
        return 1
    subprocess.run(["wineserver", "-k"], env=wine_env(args), capture_output=True)
    app_arguments = [windows_path(a) for a in args.app_args]
    log = open(paths["log"], "w")
    process = subprocess.Popen(["wine", str(paths["app"] / EXE)] + app_arguments, cwd=paths["app"], env=wine_env(args),
                               stdout=log, stderr=subprocess.STDOUT, start_new_session=True)
    say(f"Starting WorldExplorer under Wine on {display(args)} {' '.join(app_arguments)} ...")
    deadline = time.time() + args.timeout
    window = title = None
    while time.time() < deadline:
        window, title = app_window(args)
        if window or process.poll() is not None:
            break
        time.sleep(1)
    if not window:
        text = paths["log"].read_text(errors="replace")
        say(text[-4000:])
        state = f"exited with code {process.poll()}" if process.poll() is not None else f"no window after {args.timeout} s"
        say(f"WorldExplorer didn't start ({state}). Log: {paths['log']}")
        if "FirstFontFamily" in text:
            say("It found no usable font: make the prefix again with  prefix --fresh")
        return 1
    time.sleep(args.settle)
    say(f"Running: \"{title}\" (window {window}, process {process.pid}). Its output goes to {paths['log']}")
    if args.shot:
        shot = take_shot(args, args.shot)
        if shot:
            say(f"Screenshot: {shot}")
    say(f"Screenshot: python3 {Path(__file__).relative_to(REPO)} shot FILE    Stop: ... stop")
    say(f"Drive it:   DISPLAY={display(args)} xdotool mousemove X Y click 1   (or key, type; see README)")
    return 0


def cmd_shot(args):
    if not screen_up(args):
        say(f"Nothing is running on {display(args)}.")
        return 1
    shot = take_shot(args, args.app_args[0] if args.app_args else folders(args)["shot"])
    if not shot:
        return 1
    say(f"Screenshot: {shot}")
    return 0


def cmd_stop(args):
    if shutil.which("wineserver"):
        subprocess.run(["wineserver", "-k"], env=wine_env(args), capture_output=True)
    say("Stopped Wine (the virtual screen is left running; it costs nothing).")
    return 0


def cmd_env(args):
    env = wine_env(args)
    names = ["DISPLAY", "WINEPREFIX", "WINEARCH", "WINEDEBUG", "WINEDLLOVERRIDES", "XDG_RUNTIME_DIR"]
    print("export " + " ".join(f"{name}='{env[name]}'" for name in names))
    print(f"# then: cd '{folders(args)['app']}' && wine ./{EXE} &")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=["setup", "doctor", "publish", "prefix", "run", "shot", "stop", "env"])
    parser.add_argument("app_args", nargs="*",
                        help="run: arguments for WorldExplorer (e.g. a .GOB); shot: the file to save")
    parser.add_argument("--work", help="work folder (default /tmp/we-linux, or $WE_LINUX_WORK); Wine's things go in its wine/")
    parser.add_argument("--display", help="X display for the virtual screen (default :99, or $WE_WINE_DISPLAY)")
    parser.add_argument("--configuration", default="Release", help="publish: Debug or Release (default Release)")
    parser.add_argument("--no-publish", action="store_true", help="run: use the app already published, don't build")
    parser.add_argument("--fresh", action="store_true", help="prefix: throw the Wine prefix away and make it again")
    parser.add_argument("--shot", help="run: save a screenshot here once the window is up")
    parser.add_argument("--timeout", type=int, default=180, help="run: seconds to wait for the window (default 180)")
    parser.add_argument("--settle", type=float, default=5, help="run: seconds to wait after the window appears (default 5)")
    args = parser.parse_intermixed_args()
    commands = {"setup": cmd_setup, "doctor": cmd_doctor, "publish": cmd_publish, "prefix": cmd_prefix, "run": cmd_run,
                "shot": cmd_shot, "stop": cmd_stop, "env": cmd_env}
    sys.exit(commands[args.command](args))


if __name__ == "__main__":
    main()
