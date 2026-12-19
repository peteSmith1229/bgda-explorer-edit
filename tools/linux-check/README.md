# Checking WorldExplorer on Linux

For Claude sessions (and anyone else) working on this repository from a Linux sandbox.

**WorldExplorer cannot be built on Linux.** It is a WPF application: it builds and runs on Windows only, and its
packages come from NuGet, which most sandboxes block. Pete builds it in Rider on Windows. Do not spend time looking
for a way round that. What a Linux session can do is check most of its work before handing it over, and this folder
does that with one command:

```
python3 tools/linux-check/we_linux.py
```

Run from anywhere inside a clone of the repository. Nothing needs downloading except the .NET SDK, which the script
installs with `apt` if it is missing.

## What it checks, and what a pass means

| Command | What it does | A pass means | Time |
|---|---|---|---|
| `lib` | Builds `JetBlackEngineLib` without WPF: every file except those in `wpf-only.txt`, with stand-ins for the few WPF types the rest touch | Those files compile, with the same default usings as the real project | ~10 s |
| `test [text]` | Builds and runs `JetBlackEngineLib.Tests` against that, with a stand-in for NUnit. `text` runs only tests whose `Class.Method` contains it | Those tests pass, as far as the stand-in matches NUnit (it checks itself first) | seconds to ~4 min |
| `app` | Parses every C# file of the WPF application with the compiler's own parser; checks each XAML file is well-formed and that the event handlers it names exist in its code-behind | No syntax errors, no missing handler. **Nothing else** | ~3 s |
| *(none)* / `all` | `setup` if needed, then `test` (which includes `lib`), then `app` | | |
| `doctor` | Says what is installed and what is possible here | | |
| `setup` | Installs the .NET SDK with `apt-get install dotnet-sdk-10.0` | | |
| `full` | The real build of the solution for Windows (compile only). Needs NuGet. **Untested** - see below | | |

Exit code: `0` all good; `1` something failed; `2` everything that was built passed, but a file fell out that
wasn't expected to (read the report: it is usually a real compile error).

### What is not checked

- **The WPF application's types.** `app` finds a missing `;` but not a misspelt member, a missing `using`, a wrong
  argument or a broken binding. Anything changed under `WorldExplorer/WorldExplorer` is unverified until Pete builds
  it. Say so when handing work over.
- **The library files in `wpf-only.txt`** (25 of 202 when this was written: models, animation, the WPF texture
  decoders, level decoding into WPF models) and **the tests in `tests-not-on-linux.txt`** (3 of 59).
- **Running anything.** No window ever opens here.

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
- **A test file needs WPF or the application project**: add it to `tests-not-on-linux.txt`.

## Why it is built this way

- The real projects target `net10.0-windows` with `UseWPF`. The WPF reference assemblies, NUnit, HelixToolkit,
  SharpGLTF and Microsoft.Extensions.Logging all come from NuGet. From a Claude sandbox `api.nuget.org`,
  `packages.microsoft.com`, `dot.net` and `builds.dotnet.microsoft.com` were all refused (December 2026);
  `archive.ubuntu.com` was allowed, and Ubuntu 24.04's `noble-updates` has `dotnet-sdk-10.0`.
- So the script writes its own project files (in `/tmp/we-linux`, or `--work DIR` / `$WE_LINUX_WORK`) that
  compile the repository's source files in place as plain `net10.0`, with no package references:
  `Microsoft.Extensions.Logging` comes from the `Microsoft.AspNetCore.App` shared framework that ships with the
  SDK, and the C# parser used by `app` is the SDK's own `Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll`.
- A WPF project's implicit usings leave out `System.IO` and `System.Net.Http`; the generated library project
  removes them too. (Found the hard way: code that used `InvalidDataException` without `using System.IO;` built
  here and failed on Windows with 22 errors.)
- The generated projects use an empty NuGet source list, so restore doesn't wait on a blocked network.

## The real build (`full`) - untested

If the person allows NuGet for the sandbox (claude.ai > Settings > Capabilities > allowed domains:
`api.nuget.org`, and possibly `globalcdn.nuget.org`), then in principle

```
dotnet build WorldExplorer/WorldExplorer.sln -p:EnableWindowsTargeting=true
```

compiles the whole solution on Linux, application included, which would check everything `app` cannot.
`we_linux.py full` runs exactly that when it can reach NuGet. **This has never been run**: it was written where
NuGet is blocked. Ubuntu's SDK does include the `Microsoft.NET.Sdk.WindowsDesktop` folder, but whether it is
complete enough is not known. If you get to try it, record what happened here.

## Checked when written (19 December 2026, on top of branch `Claude` at 2fc1b86)

- From a fresh clone and an empty work folder: `lib` built 177 of 202 files in one pass; 56 of 59 test files
  built; 921 tests passed, 0 failed, 42 skipped (game files not to hand); `app` parsed 150 C# files clean.
- The stand-in's self-test: 71 of 71 checks give the result NUnit's documentation says NUnit gives (it was not
  compared with NUnit itself, which can't be installed here).
- Planted errors were caught: an undefined name in a library file, a missing `;` in an application file, a click
  handler that doesn't exist, and (with the patched executable) 156 genuinely failing tests.
- `setup` was run only where the SDK was already installed; the SDK itself was installed in this sandbox with the
  same `apt-get install -y dotnet-sdk-10.0`.
