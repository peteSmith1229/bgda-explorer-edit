#!/usr/bin/env python3
"""Check WorldExplorer on Linux.

WorldExplorer is a WPF application for Windows. Where NuGet can be reached, `full` builds the whole
solution for Windows here, and we_wine.py (beside this file) builds the app and runs it under Wine.
What can be done on a Linux machine with no access to NuGet is:

  lib    build the part of JetBlackEngineLib that doesn't need WPF, with small stand-ins for the few
         WPF types it touches
  test   build and run the library's NUnit tests against that, with a small stand-in for NUnit
  app    check the WPF application's C# files for syntax errors, and its XAML files for being
         well-formed and naming click handlers that exist
  full   the real thing: build the whole solution for Windows (compile only). Needs NuGet
         (api.nuget.org). Tried only when asked for.

Run it from anywhere:  python3 tools/linux-check/we_linux.py [doctor|setup|lib|test|app|full|all]
See README.md beside this file.
"""
import argparse
import html
import os
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
SOLUTION_DIR = REPO / "WorldExplorer"
LIB = SOLUTION_DIR / "JetBlackEngineLib"
TESTS = SOLUTION_DIR / "JetBlackEngineLib.Tests"
APP = SOLUTION_DIR / "WorldExplorer"

ERROR = re.compile(r"^\s*(?P<file>[^(\n]+?)\((?P<line>\d+),(?P<col>\d+)\): error (?P<code>[A-Z]+\d+): (?P<msg>.*?)(?: \[[^\]]*\])?\s*$")
BUILD_ERROR = re.compile(r"error (?P<code>[A-Z]+\d+): (?P<msg>.*)")

NO_WARN = "CS8632;CS0169;CS0649;CS0414;CS8618;CS8600;CS8601;CS8602;CS8603;CS8604;CS8625;CS0168;CS0219;CA1416;CS1591;CS8981"


def say(text=""):
    print(text, flush=True)


def work_dir(args):
    path = Path(args.work or os.environ.get("WE_LINUX_WORK") or "/tmp/we-linux")
    path.mkdir(parents=True, exist_ok=True)
    return path


def dotnet_env():
    env = dict(os.environ)
    env.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
               MSBUILDTERMINALLOGGER="off", DOTNET_CLI_UI_LANGUAGE="en",
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="1", DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK="1")
    return env


def run(command, cwd=None, timeout=1200):
    return subprocess.run(command, cwd=cwd, env=dotnet_env(), text=True, capture_output=True, timeout=timeout)


def target_framework():
    """net10.0 for the library's net10.0-windows10.0.22000.0."""
    text = (LIB / "JetBlackEngineLib.csproj").read_text(encoding="utf-8-sig")
    found = re.search(r"<TargetFramework>\s*(net\d+\.\d+)", text)
    return found.group(1) if found else "net10.0"


def sdk_versions():
    if not shutil.which("dotnet"):
        return []
    out = run(["dotnet", "--list-sdks"]).stdout
    return [line.split()[0] for line in out.splitlines() if line.strip()]


def have_sdk():
    major = target_framework()[3:].split(".")[0]
    return any(v.split(".")[0] == major for v in sdk_versions())


def nuget_reachable():
    try:
        done = subprocess.run(["curl", "-s", "-o", "/dev/null", "-m", "12", "-w", "%{http_code}",
                               "https://api.nuget.org/v3/index.json"], text=True, capture_output=True, timeout=20)
        return done.stdout.strip() == "200"
    except (OSError, subprocess.SubprocessError):
        return False


# ── setup ──

def cmd_doctor(args):
    framework = target_framework()
    major = framework[3:].split(".")[0]
    versions = sdk_versions()
    say(f"Repository          {REPO}")
    say(f"Library targets     {framework} (for Windows); the Linux check builds it as plain {framework}")
    say(f".NET SDKs installed {', '.join(versions) if versions else 'none'}")
    ok = have_sdk()
    say(f".NET {major} SDK         {'yes' if ok else 'NO - run: python3 ' + str(Path(__file__).relative_to(REPO)) + ' setup'}")
    reachable = nuget_reachable()
    say(f"NuGet reachable     {'yes - full builds the real thing, and we_wine.py can run it' if reachable else 'no - only lib, test and app are possible here'}")
    say(f"Work folder         {work_dir(args)}")
    files = test_files_dir(args)
    say(f"Game test files     {files if files else 'none - tests that need game files will be skipped (see README)'}")
    return 0 if ok else 1


def cmd_setup(args):
    if have_sdk():
        say(f".NET SDK is already installed: {', '.join(sdk_versions())}")
        return 0
    major = target_framework()[3:].split(".")[0]
    package = f"dotnet-sdk-{major}.0"
    if not shutil.which("apt-get"):
        say(f"No apt-get here. Install the .NET {major} SDK some other way, so that `dotnet --list-sdks` shows {major}.x.")
        return 1
    sudo = [] if os.geteuid() == 0 else ["sudo"]
    env = dict(os.environ, DEBIAN_FRONTEND="noninteractive")
    for command in (sudo + ["apt-get", "update", "-q"], sudo + ["apt-get", "install", "-y", "-q", package]):
        say("$ " + " ".join(command))
        done = subprocess.run(command, env=env)
        if done.returncode != 0 and command[-1] == package:
            say(f"\napt couldn't install {package}. On Ubuntu 24.04 it comes from noble-updates/main (archive.ubuntu.com).")
            say("Other routes need hosts a sandbox may block: packages.microsoft.com, or https://dot.net/v1/dotnet-install.sh.")
            return 1
    if not have_sdk():
        say(f"{package} was installed but `dotnet --list-sdks` doesn't show it.")
        return 1
    say(f"Installed: {', '.join(sdk_versions())}")
    return 0


def need_sdk():
    if have_sdk():
        return True
    say(f"The .NET {target_framework()[3:]} SDK isn't installed. Run: python3 {Path(__file__).relative_to(REPO)} setup")
    return False


# ── building a project out of whichever files compile ──

def q(path):
    """A path as the inside of an XML attribute."""
    return html.escape(str(path), quote=True)


def write_if_changed(path, text):
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists() or path.read_text(encoding="utf-8") != text:
        path.write_text(text, encoding="utf-8")


def offline_nuget(folder):
    # Nothing here needs a package; an empty source list stops restore waiting on a blocked network.
    write_if_changed(folder / "nuget.config",
                     '<?xml version="1.0" encoding="utf-8"?>\n<configuration><packageSources><clear /></packageSources></configuration>\n')


def source_files(folder):
    skip = {"obj", "bin"}
    return sorted(p for p in folder.rglob("*.cs") if not skip & set(p.relative_to(folder).parts))


def read_list(path):
    """Lines of `relative/path.cs` or `relative/path.cs => stand-in.cs`; # starts a comment."""
    entries = {}
    if path.exists():
        for line in path.read_text(encoding="utf-8").splitlines():
            line = line.split("#", 1)[0].strip()
            if not line:
                continue
            name, _, stand_in = (part.strip() for part in line.partition("=>"))
            entries[name.replace("\\", "/")] = stand_in or None
    return entries


def build(project, timeout=1500):
    done = run(["dotnet", "build", str(project), "-v", "q", "-nologo", "-clp:NoSummary", "-tl:off"], timeout=timeout)
    errors, other = [], []
    seen = set()
    for line in (done.stdout + "\n" + done.stderr).splitlines():
        found = ERROR.match(line)
        if found:
            key = (found["file"], found["line"], found["col"], found["code"])
            if key not in seen:
                seen.add(key)
                errors.append(found.groupdict())
        elif " error " in line and BUILD_ERROR.search(line):
            other.append(line.strip())
    return done.returncode, errors, sorted(set(other))


def prune_build(project, write_project, files, expected, label, max_rounds=20):
    """Builds, leaving out every file that has errors, until what is left builds.

    `files` maps a path the report can show to the file. `expected` is the set of those already known
    not to build here (left out from the start). Returns (ok, left out now: {name: (round, first error)}).
    With everything in, round 1 can only find a file's own errors; later rounds find the files that
    needed one already left out.
    """
    included = {name: path for name, path in files.items() if name not in expected}
    by_path = {str(path): name for name, path in files.items()}
    dropped = {}
    for round_number in range(1, max_rounds + 1):
        write_project(list(included.values()))
        code, errors, other = build(project)
        if code == 0:
            return True, dropped
        failing = {}
        foreign = []
        for error in errors:
            name = by_path.get(str(Path(error["file"]).resolve())) or by_path.get(error["file"])
            if name is None:
                foreign.append(error)
            else:
                failing.setdefault(name, f'{error["code"]} line {error["line"]}: {error["msg"]}')
        if foreign or not failing:
            say(f"\n{label}: the build fails outside the files being checked:")
            for error in foreign[:15]:
                say(f'  {error["file"]}({error["line"]}): {error["code"]}: {error["msg"]}')
            for line in other[:15]:
                say("  " + line)
            return False, dropped
        for name, first in failing.items():
            dropped[name] = (round_number, first)
            included.pop(name, None)
        say(f"  {label}: round {round_number} left out {len(failing)} file(s) with errors; building again")
    say(f"{label}: still failing after {max_rounds} rounds.")
    return False, dropped


def lib_project(work):
    return work / "lib" / "JetBlackEngineLib.csproj"


def write_lib_project(work, compile_files, stand_ins):
    folder = work / "lib"
    offline_nuget(folder)
    resources = []
    text = (LIB / "JetBlackEngineLib.csproj").read_text(encoding="utf-8-sig")
    for found in re.finditer(r'<EmbeddedResource\s+Include="([^"]+)"(?:\s+LogicalName="([^"]+)")?', text):
        relative = found.group(1).replace("\\", "/")
        logical = found.group(2) or "JetBlackEngineLib." + relative.replace("/", ".")
        resources.append(f'    <EmbeddedResource Include="{q(LIB / relative)}" LogicalName="{q(logical)}" />')
    items = [f'    <Compile Include="{q(path)}" />' for path in list(compile_files) + list(stand_ins)]
    write_if_changed(lib_project(work), f"""<Project Sdk="Microsoft.NET.Sdk">
  <!-- Written by tools/linux-check/we_linux.py. JetBlackEngineLib without WPF, for Linux. -->
  <PropertyGroup>
    <TargetFramework>{target_framework()}</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AssemblyName>JetBlackEngineLib</AssemblyName>
    <RootNamespace>JetBlackEngineLib</RootNamespace>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <EnableDefaultEmbeddedResourceItems>false</EnableDefaultEmbeddedResourceItems>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
    <NuGetAudit>false</NuGetAudit>
    <NoWarn>$(NoWarn);{NO_WARN}</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <!-- Microsoft.Extensions.Logging comes from NuGet in the real project; this shared framework has it without NuGet. -->
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <InternalsVisibleTo Include="JetBlackEngineLib.Tests" />
{chr(10).join(items)}
{chr(10).join(resources)}
  </ItemGroup>
  <!-- The real library is a WPF project, and a WPF project's implicit usings leave these two out. -->
  <ItemGroup><Using Remove="System.IO" /><Using Remove="System.Net.Http" /></ItemGroup>
</Project>
""")


def report_left_out(title, expected, dropped, known_name):
    if expected:
        say(f"{title}: {len(expected)} file(s) left out as listed in {known_name}.")
    if not dropped:
        return
    own = {name: first for name, (round_number, first) in dropped.items() if round_number == 1}
    knock_on = {name: first for name, (round_number, first) in dropped.items() if round_number > 1}
    say(f"\n{title}: {len(own)} file(s) have errors of their own and were left out:")
    for name, first in sorted(own.items()):
        say(f"  {name}\n      {first}")
    say(f"  Each is a real error to fix - or a file that needs Windows, which belongs in {known_name}.")
    if knock_on:
        say(f"{title}: {len(knock_on)} more fell out because they use a file left out above:")
        for name, first in sorted(knock_on.items()):
            say(f"  {name}\n      {first}")


def cmd_lib(args, quiet=False):
    if not need_sdk():
        return 1
    work = work_dir(args)
    listed = read_list(HERE / "wpf-only.txt")
    files = {str(p.relative_to(LIB)).replace("\\", "/"): p for p in source_files(LIB)}
    missing = sorted(set(listed) - set(files))
    expected = set(listed) & set(files)

    def stand_ins(included_paths):
        included = {str(p) for p in included_paths}
        out = [HERE / "stubs" / "WpfStandIns.cs"]
        for name, stand_in in listed.items():
            if stand_in and name in files and str(files[name]) not in included:
                out.append(HERE / "stubs" / stand_in)
        return out

    say(f"Library: building {len(files) - len(expected)} of {len(files)} files without WPF ...")
    ok, dropped = prune_build(lib_project(work), lambda paths: write_lib_project(work, paths, stand_ins(paths)),
                              files, expected, "Library")
    if not ok:
        return 1
    built = len(files) - len(expected) - len(dropped)
    say(f"Library: built {built} of {len(files)} files.")
    report_left_out("Library", expected, dropped, "wpf-only.txt")
    if missing and not quiet:
        say(f"Note: wpf-only.txt lists {len(missing)} file(s) that no longer exist: {', '.join(missing)}")
    (work / "lib" / "left-out.txt").write_text("\n".join(sorted(expected | set(dropped))) + "\n", encoding="utf-8")
    return 2 if dropped else 0


# ── tests ──

def test_files_dir(args):
    for candidate in (getattr(args, "test_files", None), os.environ.get("WE_TEST_FILES")):
        if candidate and Path(candidate).is_dir():
            return Path(candidate).resolve()
    found = [p for p in (REPO / "Test_files", REPO.parent / "Test_files", work_dir(args) / "Test_files") if p.is_dir()]
    return found[0].resolve() if found else None


def tests_project(work):
    return work / "tests" / "JetBlackEngineLib.Tests.csproj"


def linked_test_sources():
    """The application's own files the test project takes in (<Compile Include="..\\WorldExplorer\\YawDragMath.cs" />)."""
    text = (TESTS / "JetBlackEngineLib.Tests.csproj").read_text(encoding="utf-8-sig")
    found = [(TESTS / name.replace("\\", "/")).resolve() for name in re.findall(r'<Compile\s+Include="(\.\.[^"]+\.cs)"', text)]
    return [path for path in found if path.exists()]


def write_tests_project(work, compile_files):
    folder = work / "tests"
    offline_nuget(folder)
    sources = list(compile_files) + linked_test_sources() + [HERE / "nunit" / "NUnitStandIn.cs"]
    items = [f'    <Compile Include="{q(path)}" />' for path in sources]
    write_if_changed(tests_project(work), f"""<Project Sdk="Microsoft.NET.Sdk">
  <!-- Written by tools/linux-check/we_linux.py. The library's tests with a stand-in for NUnit, for Linux. -->
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>{target_framework()}</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AssemblyName>JetBlackEngineLib.Tests</AssemblyName>
    <RootNamespace>JetBlackEngineLib.Tests</RootNamespace>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <StartupObject>NUnit.Framework.Runner</StartupObject>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
    <NuGetAudit>false</NuGetAudit>
    <NoWarn>$(NoWarn);{NO_WARN}</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
{chr(10).join(items)}
    <ProjectReference Include="../lib/JetBlackEngineLib.csproj" />
  </ItemGroup>
</Project>
""")


def cmd_test(args):
    code = cmd_lib(args, quiet=True)
    if code == 1:
        return 1
    work = work_dir(args)
    listed = read_list(HERE / "tests-not-on-linux.txt")
    files = {p.name if p.parent == TESTS else str(p.relative_to(TESTS)).replace("\\", "/"): p for p in source_files(TESTS)}
    expected = set(listed) & set(files)
    say(f"\nTests: building {len(files) - len(expected)} of {len(files)} test files ...")
    ok, dropped = prune_build(tests_project(work), lambda paths: write_tests_project(work, paths), files, expected, "Tests")
    if not ok:
        return 1
    report_left_out("Tests", expected, dropped, "tests-not-on-linux.txt")

    # The tests look for a folder called Test_files above where they run.
    link = work / "Test_files"
    wanted = test_files_dir(args)
    if wanted and wanted != link.resolve():
        if link.is_symlink():
            link.unlink()
        if not link.exists():
            link.symlink_to(wanted, target_is_directory=True)
    say(f"Tests: game files from {wanted}" if wanted else
        "Tests: no Test_files folder - tests that read game files are skipped (see README).")

    runner = ["dotnet", "run", "--project", str(tests_project(work)), "--no-build", "--"]
    check = run(runner + ["--self-test"])
    say(check.stdout.strip())
    if check.returncode != 0:
        say("Tests: the NUnit stand-in doesn't behave as NUnit does (nunit/NUnitStandIn.cs); its results can't be trusted, so the tests were not run.")
        return 1

    command = runner + ([args.filter] if args.filter else [])
    done = run(command, timeout=3600)
    lines = (done.stdout + done.stderr).splitlines()
    shown = [l for l in lines if args.verbose or not l.startswith("ok ")]
    say("\n".join(shown))
    if done.returncode != 0:
        return 1
    return 2 if (dropped or code == 2) else 0


# ── the WPF application: what can be checked without WPF ──

SYNTAX_PROGRAM = r"""
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

var options = new CSharpParseOptions(LanguageVersion.Preview);
var bad = 0;
foreach (var path in File.ReadAllLines(args[0]))
{
    if (path.Length == 0) continue;
    var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path);
    foreach (var d in tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
    {
        var at = d.Location.GetLineSpan().StartLinePosition;
        Console.WriteLine($"{path}({at.Line + 1},{at.Character + 1}): {d.Id}: {d.GetMessage()}");
        bad++;
    }
}
return bad == 0 ? 0 : 1;
"""


def roslyn_folder():
    out = run(["dotnet", "--list-sdks"]).stdout
    major = target_framework()[3:].split(".")[0]
    for line in reversed(out.splitlines()):
        found = re.match(r"(\S+) \[(.+)\]", line.strip())
        if found and found.group(1).split(".")[0] == major:
            folder = Path(found.group(2)) / found.group(1) / "Roslyn" / "bincore"
            if (folder / "Microsoft.CodeAnalysis.CSharp.dll").exists():
                return folder
    return None


def syntax_check(work, paths):
    """C# syntax errors, found with the compiler's own parser (it ships inside the SDK)."""
    roslyn = roslyn_folder()
    if roslyn is None:
        say("App: the SDK's Roslyn folder wasn't found; C# syntax not checked.")
        return None
    folder = work / "syntax"
    offline_nuget(folder)
    write_if_changed(folder / "Program.cs", SYNTAX_PROGRAM)
    write_if_changed(folder / "syntax.csproj", f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>{target_framework()}</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <NuGetAudit>false</NuGetAudit>
    <NoWarn>$(NoWarn);{NO_WARN}</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Microsoft.CodeAnalysis"><HintPath>{q(roslyn / 'Microsoft.CodeAnalysis.dll')}</HintPath></Reference>
    <Reference Include="Microsoft.CodeAnalysis.CSharp"><HintPath>{q(roslyn / 'Microsoft.CodeAnalysis.CSharp.dll')}</HintPath></Reference>
  </ItemGroup>
</Project>
""")
    code, errors, other = build(folder / "syntax.csproj")
    if code != 0:
        say("App: the syntax checker itself didn't build; C# syntax not checked.")
        for error in errors[:5]:
            say(f'  {error["file"]}({error["line"]}): {error["code"]}: {error["msg"]}')
        for line in other[:5]:
            say("  " + line)
        return None
    listing = folder / "files.txt"
    listing.write_text("\n".join(str(p) for p in paths) + "\n", encoding="utf-8")
    done = run(["dotnet", "run", "--project", str(folder / "syntax.csproj"), "--no-build", "--", str(listing)])
    return [line for line in done.stdout.splitlines() if line.strip()]


HANDLER = re.compile(r"^[A-Za-z_]\w*$")
EVENT_NAMES = re.compile(r"^(Preview)?(Click|Loaded|Unloaded|Closing|Closed|Opened|Checked|Unchecked|Indeterminate|KeyDown|KeyUp|"
                         r"TextInput|MouseDown|MouseUp|MouseMove|MouseWheel|MouseEnter|MouseLeave|MouseLeftButtonDown|"
                         r"MouseLeftButtonUp|MouseRightButtonDown|MouseRightButtonUp|MouseDoubleClick|Drop|DragOver|DragEnter|"
                         r"DragLeave|GotFocus|LostFocus|GotKeyboardFocus|LostKeyboardFocus|Executed|CanExecute|Completed|"
                         r"DragStarted|DragDelta|DragCompleted|Expanded|Collapsed|Selected|Unselected|Scroll|Navigating|"
                         r"RequestNavigate|ContextMenuOpening|ContextMenuClosing|ToolTipOpening|Activated|Deactivated|"
                         r"ContentRendered|SourceInitialized|Initialized|[A-Z]\w*Changed)$")


def xaml_check(folder):
    """Each .xaml is well-formed XML, and handlers its events name exist in the code-behind."""
    problems = []
    for xaml in sorted(p for p in folder.rglob("*.xaml") if not {"obj", "bin"} & set(p.relative_to(folder).parts)):
        try:
            root = ET.parse(xaml).getroot()
        except ET.ParseError as error:
            problems.append(f"{xaml.relative_to(REPO)}: not well-formed XML: {error}")
            continue
        behind = Path(str(xaml) + ".cs")
        if not behind.exists():
            continue
        code = behind.read_text(encoding="utf-8-sig", errors="replace")
        # A handler may live in another part of the class; look in the folder's other files too before complaining.
        names = set()
        for element in root.iter():
            for attribute, value in element.attrib.items():
                local = attribute.rsplit("}", 1)[-1].rsplit(".", 1)[-1]
                if EVENT_NAMES.match(local) and HANDLER.match(value) and value not in ("True", "False", "Auto"):
                    names.add((local, value))
        for local, value in sorted(names):
            if re.search(r"\b" + re.escape(value) + r"\s*\(", code):
                continue
            class_name = xaml.name.split(".")[0]
            elsewhere = any(re.search(r"\b" + re.escape(value) + r"\s*\(", other.read_text(encoding="utf-8-sig", errors="replace"))
                            for other in xaml.parent.glob(class_name + "*.cs") if other != behind)
            if not elsewhere:
                problems.append(f"{xaml.relative_to(REPO)}: {local}=\"{value}\" but {behind.name} has no method {value}")
    return problems


def cmd_app(args):
    if not need_sdk():
        return 1
    work = work_dir(args)
    paths = source_files(APP)
    say(f"App: checking {len(paths)} C# files for syntax errors (nothing more can be checked without WPF) ...")
    syntax = syntax_check(work, paths)
    bad = 0
    if syntax:
        bad += len(syntax)
        say(f"App: {len(syntax)} syntax error(s):")
        for line in syntax[:60]:
            say("  " + line.replace(str(REPO) + "/", ""))
    elif syntax is not None:
        say("App: no C# syntax errors.")
    problems = xaml_check(APP)
    if problems:
        bad += len(problems)
        say(f"App: {len(problems)} XAML problem(s):")
        for line in problems[:60]:
            say("  " + line)
    else:
        say("App: every XAML file is well-formed, and the event handlers it names exist.")
    say("App: NOT checked - types, members, usings and bindings. Only the real build (full) can tell.")
    return 1 if bad else 0


# ── the real build ──

def cmd_full(args):
    if not need_sdk():
        return 1
    if not nuget_reachable():
        say("NuGet (https://api.nuget.org) can't be reached from here, so the real build can't restore its packages:")
        say("  the Windows desktop reference pack, HelixToolkit.Core.Wpf, SharpGLTF.Toolkit, NUnit, Microsoft.Extensions.Logging.")
        say("In a Claude Code cloud session the person allows it in the environment's network settings (environment menu >")
        say("Edit > Network access: tick Allow package managers, or add api.nuget.org). Until then use: lib, test, app.")
        return 1
    say("Building the whole solution for Windows (compile only; to run it, use we_wine.py run) ...")
    command = ["dotnet", "build", str(SOLUTION_DIR / "WorldExplorer.sln"), "-p:EnableWindowsTargeting=true",
               "-v", "q", "-nologo", "-clp:NoSummary", "-tl:off"]
    say("$ " + " ".join(command))
    done = run(command, timeout=3600)
    lines = [l for l in (done.stdout + done.stderr).splitlines() if " error " in l or "Build succeeded" in l]
    say("\n".join(sorted(set(lines))[:80]) or done.stdout[-3000:])
    return 0 if done.returncode == 0 else 1


def cmd_all(args):
    if not have_sdk():
        code = cmd_setup(args)
        if code != 0:
            return code
    results = {"test": cmd_test(args)}
    say()
    results["app"] = cmd_app(args)
    say()
    words = {0: "ok", 1: "FAILED", 2: "ok, but some files were left out that weren't expected to be (see above)"}
    say(f"Library and tests: {words[results['test']]}")
    say(f"Application:       {words[results['app']]}")
    say("This is not a build of WorldExplorer. Where NuGet can be reached, `full` builds it and we_wine.py runs it;")
    say("otherwise it must still be built and tried on Windows.")
    return max(results.values())


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", nargs="?", default="all", choices=["doctor", "setup", "lib", "test", "app", "full", "all"])
    parser.add_argument("filter", nargs="?", help="test: run only tests whose name contains this")
    parser.add_argument("--work", help="folder for generated projects and build output (default /tmp/we-linux, or $WE_LINUX_WORK)")
    parser.add_argument("--test-files", help="folder of game files for the tests (default: a Test_files folder in or beside the repository, or $WE_TEST_FILES)")
    parser.add_argument("-v", "--verbose", action="store_true", help="test: also list the tests that passed")
    args = parser.parse_args()
    code = {"doctor": cmd_doctor, "setup": cmd_setup, "lib": cmd_lib, "test": cmd_test, "app": cmd_app,
            "full": cmd_full, "all": cmd_all}[args.command](args)
    sys.exit(code)


if __name__ == "__main__":
    main()
