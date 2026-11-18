"""Validate local Markdown references and compile the repository's C# examples."""

from html import escape
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.parse import unquote, urlsplit
import os
import re
import subprocess


root = Path(__file__).resolve().parents[1]
pages = sorted([*root.glob("*.md"), *(root / "docs").rglob("*.md")])
links = 0
examples = []
for page in pages:
    content = page.read_text(encoding="utf-8")
    for target in re.findall(r"\[[^\]\n]+\]\(([^)\n]+)\)", content):
        url = urlsplit(target)
        if url.scheme or url.netloc:
            continue
        linked = (page.parent / unquote(url.path)).resolve() if url.path else page
        if not linked.exists():
            raise SystemExit(f"{page.relative_to(root)}: missing link target {target!r}")
        if url.fragment and linked.suffix.lower() == ".md":
            headings = re.findall(r"^#{1,6} (.+)$", linked.read_text(encoding="utf-8"), re.M)
            ids = {re.sub(r"[^\w -]", "", heading.lower()).replace(" ", "-") for heading in headings}
            if unquote(url.fragment) not in ids:
                raise SystemExit(f"{page.relative_to(root)}: missing heading {target!r}")
        links += 1
    examples.extend((page, snippet) for snippet in re.findall(r"```csharp\n(.*?)```", content, re.S))

print(f"{links} local links checked. Compiling {len(examples)} C# examples.", flush=True)
scratch = root / "obj"
scratch.mkdir(exist_ok=True)
with TemporaryDirectory(prefix="docs-", dir=scratch) as temporary:
    base = Path(temporary)
    projects = []
    for i, (page, code) in enumerate(examples, 1):
        name = f"Example{i}"
        folder = base / name
        folder.mkdir()
        output = "<OutputType>Exe</OutputType>" if "\nnew Application()" in code else ""
        refs = [root / "src/Else/Else.csproj"]
        if "using Else.Sandbox;" in code:
            refs.append(root / "samples/Else.Sandbox/Else.Sandbox.csproj")
        if "using Else.Editor;" in code:
            refs.append(root / "src/Else.Editor/Else.Editor.csproj")
        includes = "".join(f'<ProjectReference Include="{escape(path.as_posix())}" />' for path in refs)
        (folder / f"{name}.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            f"{output}<TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable>"
            "<ImplicitUsings>enable</ImplicitUsings></PropertyGroup>"
            f"<ItemGroup>{includes}</ItemGroup></Project>", encoding="utf-8")
        (folder / "Example.cs").write_text(code, encoding="utf-8")
        projects.append(f'  <Project Path="{name}/{name}.csproj" />')
        print(f"{name}: {page.relative_to(root)}", flush=True)
    solution = base / "Examples.slnx"
    solution.write_text("\n".join(["<Solution>", *projects, "</Solution>"]), encoding="utf-8")
    subprocess.run(["dotnet", "build", str(solution), "-c", "Release"], cwd=root, check=True,
                   env={**os.environ, "AVALONIA_TELEMETRY_OPTOUT": "1"})
