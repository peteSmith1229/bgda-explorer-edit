#!/usr/bin/env python3
"""Type-check the whole WorldExplorer solution on Linux without NuGet.

`we_linux.py full` needs NuGet. Where only GitHub can be reached, this compiles the application's C# against Microsoft's own
WPF reference sources (github.com/dotnet/wpf) and HelixToolkit's sources, and checks every XAML file against the real types:
elements, attributes, enum and number values, event handlers, resource keys and the TargetType of styles.

  python3 tools/linux-check/we_types.py [--work DIR]

Nothing can be run with it: the reference sources have no code in them. SharpGLTF isn't built, so VifGltfExporter.cs is left
out (a stand-in has its members). The first run downloads about 9 MB and takes a couple of minutes; later ones about 30 s.
Exit code 0: no errors and no XAML problems.
"""
import argparse
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

HERE = Path(__file__).resolve().parent
SOLUTION = HERE.parent.parent / "WorldExplorer"
APP, LIB = SOLUTION / "WorldExplorer", SOLUTION / "JetBlackEngineLib"
WPF = ("https://github.com/dotnet/wpf.git", "6bdc37ecaa75215588bf41ee80704df115756be8", ["/src/Microsoft.DotNet.Wpf/src/**/ref/**"])
HELIX = ("https://github.com/helix-toolkit/helix-toolkit.git", "v2.27.3",
         ["/Source/HelixToolkit.Wpf/", "/Source/HelixToolkit.Core.Wpf/", "/Source/HelixToolkit.Shared/", "/Source/HelixToolkit.Wpf.Shared/"])

COMMON = """<TargetFramework>net10.0</TargetFramework><LangVersion>latest</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <NuGetAudit>false</NuGetAudit><EnableDefaultCompileItems>false</EnableDefaultCompileItems><WarningLevel>0</WarningLevel>
    <GenerateAssemblyInfo>false</GenerateAssemblyInfo><NoWarn>$(NoWarn);WPF0001;SYSLIB0003;SYSLIB0050;SYSLIB0051;CA1416</NoWarn>"""

X = "{http://schemas.microsoft.com/winfx/2006/xaml}"
PRESENTATION = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"
USINGS = ["System", "System.Windows", "System.Windows.Controls", "System.Windows.Controls.Primitives", "System.Windows.Data",
          "System.Windows.Documents", "System.Windows.Shapes", "System.Windows.Media", "System.Windows.Media.Animation",
          "System.Windows.Media.Imaging", "System.Windows.Media.Media3D", "System.Windows.Navigation", "System.Windows.Shell"]
KNOWN_XAML = ("TreeViewItem has no Selected", "DataObject has no Pasting", "ModifierKeys has no Control+Shift")  # right in WPF


def run(command, cwd=None):
    done = subprocess.run([str(c) for c in command], cwd=cwd, text=True, capture_output=True)
    return done.returncode, done.stdout + done.stderr


def fetch(where, source):
    """A shallow clone of only the folders that are needed."""
    url, at, paths = source
    if (where / ".done").exists():
        return
    where.mkdir(parents=True, exist_ok=True)
    print(f"Fetching {url} ...", flush=True)
    for command in (["init", "-q"], ["remote", "add", "origin", url], ["sparse-checkout", "set", "--no-cone", *paths],
                    ["fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", at], ["checkout", "-q", "FETCH_HEAD"]):
        code, out = run(["git", *command], where)
        if code and command[0] != "remote":
            sys.exit(f"git {command[0]} failed for {url}:\n{out}")
    (where / ".done").touch()


def project(folder, name, body, properties=""):
    folder.mkdir(parents=True, exist_ok=True)
    text = f'<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>{COMMON}\n    <AssemblyName>{name}</AssemblyName>{properties}</PropertyGroup>\n' \
           f'  <ItemGroup>\n    {body}\n  </ItemGroup>\n</Project>\n'
    path = folder / f"{name}.csproj"
    if not path.exists() or path.read_text() != text:
        path.write_text(text)
    return path


def reference(folder, name):
    return f'<Reference Include="{name}"><HintPath>{folder}/bin/Debug/net10.0/{name}.dll</HintPath></Reference>'


def build(path, what):
    code, out = run(["dotnet", "build", path, "-v", "q", "-nologo"])
    errors = sorted({re.sub(r" \[[^\]]*\]$", "", line.strip()) for line in out.splitlines() if re.search(r"\berror [A-Z]+\d+", line)})
    print(f"{what}: {'no errors' if code == 0 else f'{len(errors)} error(s)'}", flush=True)
    for error in errors[:40]:
        print("  " + error.replace(str(SOLUTION) + "/", ""))
    if code and not errors:
        print(out[-2000:])
    return code == 0


def xaml_classes(out):
    """The .g.cs part of every XAML class: its named fields and InitializeComponent."""
    out.mkdir(parents=True, exist_ok=True)
    for old in out.glob("*.g.cs"):
        old.unlink()

    def type_of(tag):
        uri, name = tag[1:].split("}")
        if uri == PRESENTATION:  # WorldExplorer.TreeView is a namespace too
            return "global::System.Windows.Controls.TreeView" if name == "TreeView" else name
        if "helix" in uri:
            return f"global::HelixToolkit.Wpf.{name}"
        clr = re.match(r"clr-namespace:([^;]+)", uri)
        return f"global::{clr.group(1)}.{name}" if clr else name

    for path in APP.rglob("*.xaml"):
        if {"obj", "bin"} & set(path.parts):
            continue
        root = ET.parse(path).getroot()
        full = root.get(X + "Class")
        if not full:
            continue
        namespace, name = full.rsplit(".", 1)
        fields = []

        def walk(element, in_template):
            for child in element:
                if not isinstance(child.tag, str):
                    continue
                kind = child.tag.split("}")[-1]
                template = in_template or kind in ("DataTemplate", "ControlTemplate", "HierarchicalDataTemplate", "ItemsPanelTemplate")
                field = child.get(X + "Name") or (child.get("Name") if kind != "Style" else None)
                if field and not template and "." not in kind:
                    fields.append((type_of(child.tag), field))
                walk(child, template)

        if root.get(X + "Name") or root.get("Name"):
            fields.append((type_of(root.tag), root.get(X + "Name") or root.get("Name")))
        walk(root, False)
        base = type_of(root.tag)
        (out / f"{name}.g.cs").write_text(
            "".join(f"using {u};\n" for u in USINGS) + f"#nullable disable\nnamespace {namespace}\n{{\npartial class {name} : {base}\n{{\n" +
            "".join(f"    internal {t} {f};\n" for t, f in fields) + "    public void InitializeComponent() { }\n" +
            ("    public static void Main() { }\n" if base == "Application" else "") + "}\n}\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--work", default="/tmp/we-types", help="where to download and build (kept for the next run)")
    work = Path(parser.parse_args().work).resolve()
    work.mkdir(parents=True, exist_ok=True)
    (work / "nuget.config").write_text('<?xml version="1.0" encoding="utf-8"?><configuration><packageSources><clear /></packageSources></configuration>')
    fetch(work / "src/wpf", WPF)
    fetch(work / "src/helix", HELIX)
    stubs = HERE / "types"
    wpf, helix, lib, app, check = (work / n for n in ("wpf", "helix", "lib", "app", "xaml"))
    s = f"{work}/src/wpf/src/Microsoft.DotNet.Wpf/src"
    refs = ["System.Xaml", "WindowsBase", "PresentationCore", "PresentationFramework", "UIAutomation/UIAutomationTypes",
            "UIAutomation/UIAutomationProvider", "System.Windows.Input.Manipulations"]
    if not (wpf / "bin/Debug/net10.0/WpfRef.dll").exists():
        body = "".join(f'<Compile Include="{s}/{r}/ref/{r.split("/")[-1]}.cs" />' for r in refs) + f'<Compile Include="{stubs}/WpfStubs.cs" />'
        if not build(project(wpf, "WpfRef", body), "WPF's reference sources"):
            return 1
    if not (helix / "bin/Debug/net10.0/HelixToolkit.Core.Wpf.dll").exists():
        s = f"{work}/src/helix/Source"
        body = f'<Compile Include="{s}/HelixToolkit.Wpf/ShaderEffects/*.cs;{s}/HelixToolkit.Shared/**/*.cs;{s}/HelixToolkit.Wpf.Shared/**/*.cs" ' \
               f'Exclude="{s}/**/WiggleView3D*.cs;{s}/**/StereoView3D.xaml.cs;{s}/**/InterlacedView3D*.cs;{s}/**/AnaglyphView3D*.cs" />' + reference(wpf, "WpfRef")
        if not build(project(helix, "HelixToolkit.Core.Wpf", body, "<DefineConstants>$(DefineConstants);NETCOREAPP</DefineConstants>"), "HelixToolkit"):
            return 1

    asp = '<FrameworkReference Include="Microsoft.AspNetCore.App" />'  # for System.IO.Packaging and the like
    body = f'<Using Remove="System.IO" /><Using Remove="System.Net.Http" />{asp}<Compile Include="{LIB}/**/*.cs" Exclude="{LIB}/obj/**;{LIB}/bin/**" />' \
           f'<EmbeddedResource Include="{LIB}/**/*.json;{LIB}/**/*.bin" />' + reference(wpf, "WpfRef")
    if not build(project(lib, "JetBlackEngineLib", body, "<Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings>"), "JetBlackEngineLib, all of it"):
        return 1
    xaml_classes(app / "g")
    body = f'{asp}<Compile Include="{APP}/**/*.cs" Exclude="{APP}/DataExporters/VifGltfExporter.cs;{APP}/obj/**;{APP}/bin/**" />' \
           f'<Compile Include="{app}/g/*.cs;{stubs}/AppStubs.cs" />' + reference(wpf, "WpfRef") + reference(helix, "HelixToolkit.Core.Wpf") + \
           reference(lib, "JetBlackEngineLib")
    if not build(project(app, "WorldExplorer", body, "<RootNamespace>WorldExplorer</RootNamespace><Nullable>enable</Nullable>"), "The application"):
        return 1
    if not build(project(check, "XamlCheck", f'{asp}<Compile Include="{stubs}/XamlCheck.cs" />',
                         "<OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings>"), "The XAML checker"):
        return 1
    _, out = run(["dotnet", check / "bin/Debug/net10.0/XamlCheck.dll", app / "bin/Debug/net10.0", APP])
    problems = [line for line in out.splitlines()[:-1] if not any(k in line for k in KNOWN_XAML)]
    print("XAML: " + out.splitlines()[-1].rsplit(",", 1)[0] + f", {len(problems)} problem(s)")
    for line in problems:
        print("  " + line)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
