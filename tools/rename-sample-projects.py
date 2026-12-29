#!/usr/bin/env python3
"""One-time v0.2.4-dev1 migration of the three pre-existing sample projects.
Run at a clean checkout after the replacement dev1 patch. No push or commit.
"""
import re
import subprocess
from pathlib import Path


def git(*args):
    return subprocess.check_output(["git", *args])


root = Path(git("rev-parse", "--show-toplevel").decode().strip())
import os
os.chdir(root)
if git("status", "--porcelain", "--untracked-files=all"):
    raise SystemExit("Use a clean checkout (commit the dev1 patch first).")

names = {"Viewer.Android": "StereoKit.Viewer.Android",
         "Viewer": "StereoKit.Viewer",
         "LibraryHost": "StereoKit.LibraryHost"}
old_names = "|".join(map(re.escape, names))
# Match complete old path segments, not GaussianSplat.Viewer or new prefixes.
project = re.compile(r"(?<![\w.-])(" + old_names + r")\.csproj\b")
segment = re.compile(r"(?<![\w.-])(" + old_names + r")(?=[/\\])")
folder = re.compile(r"(samples[/\\])(" + old_names + r")(?![\w.-])")
# Versioned external source links must remain links to the historical checkout.
url = re.compile(r"https?://[^\s<>`\"')]+")


def rewrite(s):
    def local(t):
        t = folder.sub(lambda m: m[1] + names[m[2]], t)
        t = segment.sub(lambda m: names[m[1]], t)
        return project.sub(lambda m: names[m[1]] + ".csproj", t)
    out, start = [], 0
    for m in url.finditer(s):
        out.append(local(s[start:m.start()]))
        out.append(m[0])
        start = m.end()
    out.append(local(s[start:]))
    return "".join(out)


def target(path):
    parts = path.parts
    if len(parts) >= 3 and parts[0] == "samples" and parts[1] in names:
        old = parts[1]
        rest = list(parts[2:])
        if rest == [old + ".csproj"]:
            rest = [names[old] + ".csproj"]
        return Path("samples", names[old], *rest)
    return path


for old, new in names.items():
    src, dst = Path("samples", old), Path("samples", new)
    if not (src / (old + ".csproj")).is_file() or dst.exists():
        raise SystemExit(f"Unexpected project layout: {src} -> {dst}")
    # Do not move pre-existing generated or ignored files. Use a fresh clone.
    if git("ls-files", "--others", "--ignored", "--exclude-standard", "--", str(src)):
        raise SystemExit(f"Generated/ignored files under {src}; use a fresh clone.")

tracked = [Path(os.fsdecode(p)) for p in git("ls-files", "-z").split(b"\0") if p]
planned = {}
for path in tracked:
    if path == Path("tools/rename-sample-projects.py") or path.is_symlink():
        continue
    raw = path.read_bytes()
    if b"\0" in raw:
        continue
    try:
        s = raw.decode("utf-8")
    except UnicodeDecodeError:
        continue
    new = rewrite(s)
    # MSBuild defaults follow the project filename; keep legacy binary identity.
    for old in names:
        if path == Path("samples", old, old + ".csproj"):
            extra = ""
            if "<AssemblyName>" not in new:
                extra += f"<AssemblyName>{old}</AssemblyName>"
            if "<RootNamespace>" not in new:
                extra += f"<RootNamespace>{old}</RootNamespace>"
            if extra:
                if "<PropertyGroup>" not in new:
                    raise SystemExit(f"Cannot preserve project identity: {path}")
                new = new.replace("<PropertyGroup>", "<PropertyGroup>" + extra, 1)
            break
    if new != s:
        planned[target(path)] = new.encode("utf-8")

# All preflight checks above complete before touching the worktree.
for old, new in names.items():
    git("mv", f"samples/{old}", f"samples/{new}")
    git("mv", f"samples/{new}/{old}.csproj", f"samples/{new}/{new}.csproj")
for path, content in planned.items():
    path.write_bytes(content)
    print("Updated", path)
for old, new in names.items():
    assert not Path("samples", old).exists()
    assert Path("samples", new, new + ".csproj").is_file()
print("Migration complete. Review git diff HEAD, then commit. No commit or push made.")
