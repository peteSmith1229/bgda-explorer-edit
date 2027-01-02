# WorldExplorer on Linux: build it, run it under Wine, check it

For Claude sessions (and anyone else) working on this repository from a Linux sandbox. WorldExplorer is a WPF
application for Windows; Pete builds it in Rider on Windows. What a Linux session can do depends on one thing:
whether it can reach NuGet (`api.nuget.org`). Ask first:

```
python3 tools/linux-check/we_linux.py doctor
```

- **NuGet reachable** (a Claude Code cloud session on its Default network settings, which allow package
  managers, could on 19 December 2026): the real thing works here.
  - `python3 tools/linux-check/we_linux.py full` builds the whole solution for Windows, application included:
    every compile error Rider would show.
  - `python3 tools/linux-check/we_wine.py run path/to/TAVERN.GOB` builds the app and **runs it under Wine** on a
    virtual screen, where it can be screenshotted and clicked. See [Running it under Wine](#running-it-under-wine).
- **NuGet blocked**: the app can't be built, because its packages and the Windows runtime come from NuGet. This
  folder still checks most of a change with one command, below: the library and its tests for real, and the
  application's C# and XAML for syntax.

```
python3 tools/linux-check/we_linux.py
```

Then check the application's types, which needs only GitHub:

```
python3 tools/linux-check/we_types.py
```

It compiles the whole library and application against Microsoft's own WPF reference sources and HelixToolkit's sources
(fetched from GitHub, about 9 MB, kept in `/tmp/we-types`), and checks every XAML file against the real types: elements,
attributes, enum and number values, event handlers, resource keys and the `TargetType` of styles. It finds nearly every
error the real build would, in about 30 seconds. It can't run anything, doesn't check bindings, and leaves
`VifGltfExporter.cs` out (it needs SharpGLTF).

Run any of the scripts from anywhere inside a clone of the repository. Nothing needs downloading for the checks except
the .NET SDK, which `we_linux.py` installs with `apt` if it is missing.

## What it checks, and what a pass means

| Command | What it does | A pass means | Time |
|---|---|---|---|
| `lib` | Builds `JetBlackEngineLib` without WPF: every file except those in `wpf-only.txt`, with stand-ins for the few WPF types the rest touch | Those files compile, with the same default usings as the real project | ~10 s |
| `test [text]` | Builds and runs `JetBlackEngineLib.Tests` against that, with a stand-in for NUnit. `text` runs only tests whose `Class.Method` contains it | Those tests pass, as far as the stand-in matches NUnit (it checks itself first) | seconds to ~4 min |
| `app` | Parses every C# file of the WPF application with the compiler's own parser; checks each XAML file is well-formed and that the event handlers it names exist in its code-behind | No syntax errors, no missing handler. **Nothing else** | ~3 s |
| *(none)* / `all` | `setup` if needed, then `test` (which includes `lib`), then `app` | | |
| `doctor` | Says what is installed and what is possible here | | |
| `setup` | Installs the .NET SDK with `apt-get install dotnet-sdk-10.0` | | |
| `full` | The real build of the solution for Windows (compile only). Needs NuGet - see [below](#the-real-build-full) | The solution compiles, as it would in Rider | ~30 s |

Exit code: `0` all good; `1` something failed; `2` everything that was built passed, but a file fell out that
wasn't expected to (read the report: it is usually a real compile error).

### What is not checked

- **The WPF application's types.** `app` finds a missing `;` but not a misspelt member, a missing `using`, a wrong
  argument or a broken binding. `we_types.py` finds all of those but the bindings. Anything changed under
  `WorldExplorer/WorldExplorer` is unverified until it is built: with `full` where NuGet can be reached, otherwise by
  Pete. Say which when handing work over.
- **The library files in `wpf-only.txt`** (25 of 202 when this was written: models, animation, the WPF texture
  decoders, level decoding into WPF models) and **the tests in `tests-not-on-linux.txt`** (2 of 66).
- **Running anything.** Without NuGet no window ever opens here; with it, see [Running it under Wine](#running-it-under-wine).

So: put logic in `JetBlackEngineLib` in files that don't need WPF, with tests, and keep what goes into the WPF
project thin. That part can then be proved here.

## Game files for the tests

Most tests read the game's own files from a folder called `Test_files`, and skip themselves when a file is not
there. The script looks for the folder in this order: `--test-files DIR`, `$WE_TEST_FILES`, `Test_files` in the
repository, `Test_files` beside the repository. The files are copyright game data: never commit them.

On Pete's machine they are in `C:\dev\CLAUDE\Baldur's Gate Dark Alliance\Test_files\` (the whole disc). A session
connected to that machine can copy what it needs (`device_stage_files`); each skipped test names the file it
wanted. With 23 files (13 level `.GOB`/`.TEX`, `SLES_506.72`, `ARMOR.YAK`, `EQUIPMNT.LMP`, `CUTTOWN.GOB`,
`GTEXT.LMP`, `LANGMENU.LMP`, `TMAN1.LMP`, `TMAN2.LMP`, `SHELLS1.GOB`, `PMAINMNU.LMP`) 921 tests passed and 42 were skipped.

**`SLES_506.72` must be the stock PAL executable** (MD5 `34874fe1aaed80fe52ad3911a7f304aa`). On 19 December 2026
the copy in Pete's `Test_files` was the ADRIANNA26 three-player build (MD5 `5745e9328a8ed3e940ab49ef01b80346`),
and 156 executable tests fail against it; the stock one was at `BGDA_iso\SLES_506.72`.

## Reading the report

```
Library: built 177 of 202 files.
Library: 25 file(s) left out as listed in wpf-only.txt.
```

is the normal result. If instead you see

```
Library: 1 file(s) have errors of their own and were left out:
  Data/World/BgdaWorldLight.cs
      CS0103 line 94: The name 'NoSuchName' does not exist in the current context
Library: 1 more fell out because they use a file left out above:
  Data/World/WorldTexFile.cs
```

then the first file has a compile error (the message is the first one in it) and the second only fell out because
it uses the first. The script leaves failing files out and carries on, so one error doesn't hide the rest of the
results; it does not mean the error is acceptable. Fix it, unless the file really needs WPF (below).

## Keeping it working as the code changes

All in this folder; none of it is part of the real build.

- **A new library file needs WPF** (`System.Windows...`): add its path to `wpf-only.txt`. If other files only hold
  a reference to a type in it, give it a small stand-in: `path => Name.cs`, with `stubs/Name.cs` declaring just
  enough (see `stubs/Model.cs`).
- **A library file touches one more WPF member in passing**: add the least that compiles to
  `stubs/WpfStandIns.cs`. Do not put behaviour there that a test could come to rely on.
- **A test uses a part of NUnit the stand-in lacks**: it shows up as a test file with errors of its own
  (`'Is' does not contain a definition for ...`). Add the member to `nunit/NUnitStandIn.cs` with NUnit's meaning,
  and a line to its `SelfTest`. Do not rewrite the test to suit the stand-in.
- **A test file needs WPF**: add it to `tests-not-on-linux.txt`. Tests of the application's own arithmetic run here
  when the file they test uses no WPF and the test project links it (`YawDragMath.cs`, `ZoomMath.cs`).

## Why it is built this way

- The real projects target `net10.0-windows` with `UseWPF`. The WPF reference assemblies, NUnit, HelixToolkit,
  SharpGLTF and Microsoft.Extensions.Logging all come from NuGet. From the Claude sandbox this folder was first
  written in, `api.nuget.org`, `packages.microsoft.com`, `dot.net` and `builds.dotnet.microsoft.com` were all
  refused (December 2026). From a Claude Code cloud session on the same day, `api.nuget.org` answered (package
  managers are allowed by default there) while `builds.dotnet.microsoft.com` (where `dot.net`'s downloads come
  from) and `dl.winehq.org` were refused. Both had
  `archive.ubuntu.com`, and Ubuntu 24.04's `noble-updates` has `dotnet-sdk-10.0`.
- So the script writes its own project files (in `/tmp/we-linux`, or `--work DIR` / `$WE_LINUX_WORK`) that
  compile the repository's source files in place as plain `net10.0`, with no package references:
  `Microsoft.Extensions.Logging` comes from the `Microsoft.AspNetCore.App` shared framework that ships with the
  SDK, and the C# parser used by `app` is the SDK's own `Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll`.
- A WPF project's implicit usings leave out `System.IO` and `System.Net.Http`; the generated library project
  removes them too. (Found the hard way: code that used `InvalidDataException` without `using System.IO;` built
  here and failed on Windows with 22 errors.)
- The generated projects use an empty NuGet source list, so restore doesn't wait on a blocked network.

## The real build (`full`)

```
dotnet build WorldExplorer/WorldExplorer.sln -p:EnableWindowsTargeting=true
```

compiles the whole solution on Linux, application included, with Ubuntu's `dotnet-sdk-10.0` (10.0.115): its
`Microsoft.NET.Sdk.WindowsDesktop` folder is complete enough, and the Windows reference and runtime packs come from
NuGet. `we_linux.py full` runs exactly that and needs only `api.nuget.org`. Warnings (CS4014 and the like) are
normal; errors are real. It checks everything `app` can't, but runs nothing; the tests still need `test` (their
real project needs the Windows desktop runtime to run).

If NuGet is refused in a Claude Code cloud session, the person allows it in the environment's settings (the
environment menu in the session's title bar, Edit, Network access: keep *Allow package managers* ticked, or add
`api.nuget.org` to the allowed domains).

## Running it under Wine

`we_wine.py` publishes WorldExplorer for Windows (`win-x64`, self-contained, so no .NET has to be installed in
Wine), runs it with Ubuntu's own Wine on a virtual X screen (Xvfb, 1600x1000), and leaves it running so that it can
be screenshotted and driven with `xdotool`. It needs NuGet (for the publish), and `apt` for the tools.

```
python3 tools/linux-check/we_wine.py setup                  # once per container: Wine, Xvfb, xdotool, ImageMagick, fonts
python3 tools/linux-check/we_wine.py run --shot /tmp/a.png ~/files/TAVERN.GOB
eval "$(python3 tools/linux-check/we_wine.py env)"          # DISPLAY, WINEPREFIX ... for driving it by hand
xdotool mousemove 290 205 click 1; xdotool type '.world'    # e.g. the explorer's filter box
xdotool key ctrl+s
python3 tools/linux-check/we_wine.py shot /tmp/b.png        # then look at the picture
python3 tools/linux-check/we_wine.py stop
```

| Command | What it does |
|---|---|
| `setup` | `apt-get install` Wine (64-bit only is enough), Xvfb, xdotool, ImageMagick, x11-utils, the Liberation fonts and fontTools; the .NET SDK too if it is missing |
| `doctor` | Says what is installed, whether NuGet can be reached, and whether the app and the Wine prefix are ready |
| `publish` | `dotnet publish` the app for `win-x64` into the work folder (`--configuration Debug` for a debug build) |
| `prefix` | Makes the Wine prefix and gives it the fonts WPF needs (`--fresh` throws it away first) |
| `run [args]` | `publish`, `prefix` if needed, starts the app on the virtual screen and waits for its window. A Linux path that exists is passed as its Windows `Z:` path. `--no-publish` reuses the last build; `--shot FILE` saves a screenshot once the window is up |
| `shot [FILE]` | Screenshot of the whole virtual screen |
| `stop` | Closes the app (stops Wine) |
| `env` | Prints the `export` line for driving Wine and the app by hand |

Everything goes in `/tmp/we-linux/wine` (`--work DIR` / `$WE_LINUX_WORK`, as for `we_linux.py`): `app/` the
published app, `prefix/` the Wine prefix, `app.log` what the app wrote. From nothing (no `obj`, empty NuGet cache,
no prefix) `run` took 41 s; after a change, about half a minute. On disk: about 620 MB of NuGet packages, 210 MB
of published app, 700 MB of prefix.

Driving it: there is no window manager, so the window has no title bar; it opens at about (124, 110), 1352 x 806,
on the 1600 x 1000 screen. Take a screenshot and read the coordinates off it. `xdotool windowsize` resizes it (for
narrow layouts). Open and Save use Wine's own file dialogs: type a path in *File name* and press Enter. The app keeps
its `settings.ini` in `app/`, so it reopens the last file it had open (`Files.ReopenLastFile`); delete the file to
start clean.

What is different from Windows:

- **3D is drawn by WPF's software renderer** (there is no GPU). The level view works, but surfaces can show dark
  streaks that a GPU doesn't draw: TAVERN's `pub.world` walls and floors have them here and not on Windows (compared
  19 December 2026). Don't chase those as bugs in the app; judge 3D detail on Windows.
- **The colour picker closes the app when the mouse is over its colour square**: Wine can't make the cross-shaped
  pointer on this screen (*X Error ... BadMatch ... RenderCreatePicture* in app.log). Move the mouse away as the picker
  opens (`xdotool mousedown 1; xdotool mouseup 1 mousemove 1450 950`) and type the hex value. Windows isn't affected.
- Fonts are Liberation's (metric-compatible stand-ins for Arial and so on), not Segoe UI, so text widths are close
  but not exact.
- Not tried yet: sound, video playback, drag and drop from outside the app.

### Why it is set up this way (each found the hard way)

- **Ubuntu's Wine 9.0 is enough.** No newer Wine from WineHQ is needed (and `dl.winehq.org` may be refused).
- **Wine's `mscoree.dll` must be left on when the app runs.** Wine's loader hands every IL-only DLL
  (`System.Runtime.dll` and the other facades, `JetBlackEngineLib.dll`) to it. With `WINEDLLOVERRIDES=mscoree=`
  (the usual way to skip the Wine Mono install prompt) the app dies at once: *Could not load file or assembly
  'System.Runtime.dll'. Module not found.* The script switches mscoree off only while `wineboot` makes the prefix.
- **WPF needs a font called Arial, Times New Roman or Courier New**, registered under
  `HKLM\Software\Microsoft\Windows NT\CurrentVersion\Fonts`; a file merely copied into `C:\windows\Fonts` is not
  seen (Wine's DirectWrite lists the registry). Without one the app stops as it lays out its first text box:
  *FailFast in FontFamily.get_FirstFontFamily*. The script renames Liberation Sans, Serif and Mono to those names.
- **wineserver needs the folder `/run/user/<uid>`**, whatever `XDG_RUNTIME_DIR` says: Debian's and Ubuntu's keeps its socket there, and where
  the folder is missing, as in a bare container, it crashes at start (*free(): invalid pointer*) and no prefix is made. The script makes it.
- **Publish to a folder, not a single file.** `PublishSingleFile` doesn't start under Wine 9.0: *Failed to load
  System.Private.CoreLib.dll ... Incorrect alignment (0x8007046C)*.

## Checked when written

### `full` and `we_wine.py` (19 December 2026, Claude Code cloud session, on top of `master` at 94205cd)

- `full` from no `obj`/`bin` folders and an empty NuGet cache: *Build succeeded* in 27 s.
- `we_wine.py run TAVERN.GOB` from an empty work folder (new prefix, 64-bit Wine 9.0 only): the window came up in
  41 s with the Overview and its Contents tree; the explorer filter, opening `pub.world` in the 3D level view, the
  Open dialog, resizing to a narrow window, `shot`, `env`, `stop` and `run --no-publish` all worked as described.
- `setup` was run where the packages were already installed; they had been installed with the same `apt-get`.

### `lib`, `test` and `app` (19 December 2026, on top of branch `Claude` at 2fc1b86)

- From a fresh clone and an empty work folder: `lib` built 177 of 202 files in one pass; 56 of 59 test files
  built; 921 tests passed, 0 failed, 42 skipped (game files not to hand); `app` parsed 150 C# files clean.
- The stand-in's self-test: 71 of 71 checks give the result NUnit's documentation says NUnit gives (it was not
  compared with NUnit itself, which can't be installed here).
- Planted errors were caught: an undefined name in a library file, a missing `;` in an application file, a click
  handler that doesn't exist, and (with the patched executable) 156 genuinely failing tests.
- `setup` was run only where the SDK was already installed; the SDK itself was installed in this sandbox with the
  same `apt-get install -y dotnet-sdk-10.0`.
