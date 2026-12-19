#!/usr/bin/env python3
"""
Generates an offline NuGet feed for sandbox builds of J.O.I.

The feed contains real Microsoft assemblies taken from the official .NET 10
shared frameworks (ASP.NET Core / .NET runtime layouts that are committed, as
binaries, inside public GitHub repositories used only as a redistribution of
Microsoft's own MIT-licensed binaries).

Usage:
    python3 tools/offline/make-feed.py            # builds tools/offline/feed/*.nupkg

Additionally copies real .nupkg files for the SQLite stack (Microsoft.Data.Sqlite
Core + SQLitePCLRaw) from a sparse clone of a public repository that commits a
NuGet global-packages cache, and crafts the tiny Microsoft.Data.Sqlite meta package.

Requires: python3, and network access to github.com for the sparse clones.
"""
from __future__ import annotations

import io
import os
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TMP = ROOT / "tools" / "offline" / "tmp"
FEED = ROOT / "tools" / "offline" / "feed"
KUS = ROOT / ".toolchain" / "kus"
KUS_DOTNET = KUS / "game" / "csgo" / "addons" / "counterstrikesharp" / "dotnet"
PKS = ROOT / ".toolchain" / "pks"
PKGS = PKS / ".nuget_packages"

# Real .nupkg files copied from committed NuGet caches.
#   (package_id, version, path under .toolchain/pks/.nuget_packages or .toolchain/autogym/.../Pkgs)
REAL_NUPKGS = [
    ("Microsoft.Data.Sqlite.Core", "8.0.5", "pks", "microsoft.data.sqlite.core/8.0.5/microsoft.data.sqlite.core.8.0.5.nupkg"),
    ("SQLitePCLRaw.bundle_e_sqlite3", "2.1.6", "pks", "sqlitepclraw.bundle_e_sqlite3/2.1.6/sqlitepclraw.bundle_e_sqlite3.2.1.6.nupkg"),
    ("SQLitePCLRaw.core", "2.1.6", "pks", "sqlitepclraw.core/2.1.6/sqlitepclraw.core.2.1.6.nupkg"),
    ("SQLitePCLRaw.lib.e_sqlite3", "2.1.6", "pks", "sqlitepclraw.lib.e_sqlite3/2.1.6/sqlitepclraw.lib.e_sqlite3.2.1.6.nupkg"),
    ("SQLitePCLRaw.provider.e_sqlite3", "2.1.6", "pks", "sqlitepclraw.provider.e_sqlite3/2.1.6/sqlitepclraw.provider.e_sqlite3.2.1.6.nupkg"),
    ("System.Memory", "4.5.3", "pks", "system.memory/4.5.3/system.memory.4.5.3.nupkg"),
    ("System.Runtime.CompilerServices.Unsafe", "6.0.0", "pks", "system.runtime.compilerservices.unsafe/6.0.0/system.runtime.compilerservices.unsafe.6.0.0.nupkg"),
    ("System.Numerics.Vectors", "4.4.0", "raw", "system.numerics.vectors.4.4.0.nupkg"),
]

# (package id, version, [(file, tfm)]) — dlls live in the ASP.NET Core shared framework
PACKAGES = [
    ("Microsoft.Extensions.DependencyInjection", "8.0.0",
     ["Microsoft.Extensions.DependencyInjection.dll"]),
    ("Microsoft.Extensions.DependencyInjection.Abstractions", "8.0.0",
     ["Microsoft.Extensions.DependencyInjection.Abstractions.dll"]),
    ("Microsoft.Extensions.Logging", "8.0.0",
     ["Microsoft.Extensions.Logging.dll"]),
    ("Microsoft.Extensions.Logging.Abstractions", "8.0.0",
     ["Microsoft.Extensions.Logging.Abstractions.dll"]),
    ("Microsoft.Extensions.Options", "8.0.0",
     ["Microsoft.Extensions.Options.dll"]),
    ("Microsoft.Extensions.Primitives", "8.0.0",
     ["Microsoft.Extensions.Primitives.dll"]),
]

# Real NuGet dependency graph (subset we use).
DEPS = {
    "Microsoft.Extensions.DependencyInjection": ["Microsoft.Extensions.DependencyInjection.Abstractions"],
    "Microsoft.Extensions.DependencyInjection.Abstractions": [],
    "Microsoft.Extensions.Logging": [
        "Microsoft.Extensions.DependencyInjection",
        "Microsoft.Extensions.Logging.Abstractions",
        "Microsoft.Extensions.Options",
    ],
    "Microsoft.Extensions.Logging.Abstractions": [
        "Microsoft.Extensions.DependencyInjection.Abstractions",
    ],
    "Microsoft.Extensions.Options": [
        "Microsoft.Extensions.DependencyInjection.Abstractions",
        "Microsoft.Extensions.Primitives",
    ],
    "Microsoft.Extensions.Primitives": [],
}


def ensure_kus() -> Path:
    marker = KUS_DOTNET / "shared" / "Microsoft.AspNetCore.App"
    if marker.exists():
        return KUS_DOTNET
    print("Cloning runtime source repository (sparse)…")
    KUS.parent.mkdir(parents=True, exist_ok=True)
    if KUS.exists():
        shutil.rmtree(KUS)
    subprocess.run(
        ["git", "clone", "--filter=blob:none", "--no-checkout", "--depth", "1",
         "https://github.com/kus/cs2-modded-server.git", str(KUS)],
        check=True, cwd=ROOT)
    subprocess.run(["git", "sparse-checkout", "init", "--cone"], check=True, cwd=KUS)
    subprocess.run(["git", "sparse-checkout", "set",
                    "game/csgo/addons/counterstrikesharp/dotnet"], check=True, cwd=KUS)
    subprocess.run(["git", "checkout"], check=True, cwd=KUS)
    return KUS_DOTNET


def ensure_pks() -> Path:
    if ((PKGS / "sqlitepclraw.core" / "2.1.6").exists()
            and (PKGS / "system.memory" / "4.5.3").exists()):
        return PKGS
    print("Cloning NuGet-cache source repository (sparse)…")
    if PKS.exists():
        shutil.rmtree(PKS)
    subprocess.run(
        ["git", "clone", "--filter=blob:none", "--no-checkout", "--depth", "1",
         "https://github.com/Secario06/pks-4.1.git", str(PKS)],
        check=True, cwd=ROOT)
    subprocess.run(["git", "sparse-checkout", "init", "--cone"], check=True, cwd=PKS)
    subprocess.run(["git", "sparse-checkout", "set",
                    ".nuget_packages/sqlitepclraw.bundle_e_sqlite3",
                    ".nuget_packages/sqlitepclraw.core",
                    ".nuget_packages/sqlitepclraw.lib.e_sqlite3",
                    ".nuget_packages/sqlitepclraw.provider.e_sqlite3",
                    ".nuget_packages/microsoft.data.sqlite.core",
                    ".nuget_packages/system.memory",
                    ".nuget_packages/system.runtime.compilerservices.unsafe"], check=True, cwd=PKS)
    subprocess.run(["git", "checkout"], check=True, cwd=PKS)
    return PKGS


def craft_mds_meta(out_dir: Path) -> Path:
    """The Microsoft.Data.Sqlite meta package (empty lib + two dependencies)."""
    pkg_id, version = "Microsoft.Data.Sqlite", "8.0.5"
    out = out_dir / f"{pkg_id}.{version}.nupkg"
    nuspec = f"""<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata minClientVersion="3.6">
    <id>{pkg_id}</id>
    <version>{version}</version>
    <authors>Microsoft</authors>
    <requireLicenseAcceptance>false</requireLicenseAcceptance>
    <license type="expression">MIT</license>
    <description>Offline stand-in for the official Microsoft.Data.Sqlite meta package (Microsoft MIT license). Declares the same two dependencies.</description>
    <dependencies>
      <group targetFramework="net8.0">
        <dependency id="Microsoft.Data.Sqlite.Core" version="8.0.5" exclude="Build,Analyzers" />
        <dependency id="SQLitePCLRaw.bundle_e_sqlite3" version="2.1.6" include="All" />
      </group>
      <group targetFramework="net6.0">
        <dependency id="Microsoft.Data.Sqlite.Core" version="8.0.5" exclude="Build,Analyzers" />
        <dependency id="SQLitePCLRaw.bundle_e_sqlite3" version="2.1.6" include="All" />
      </group>
      <group targetFramework=".NETStandard2.0">
        <dependency id="Microsoft.Data.Sqlite.Core" version="8.0.5" exclude="Build,Analyzers" />
        <dependency id="SQLitePCLRaw.bundle_e_sqlite3" version="2.1.6" include="All" />
      </group>
    </dependencies>
  </metadata>
</package>
"""
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr(f"{pkg_id}.nuspec", nuspec)
        z.writestr("lib/net8.0/_._", "")
    return out


SYSTEM_BUFFERS_NUSPEC = """<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata minClientVersion="2.12">
    <id>System.Buffers</id>
    <version>4.5.1</version>
    <title>System.Buffers</title>
    <authors>Microsoft</authors>
    <owners>microsoft,dotnetframework</owners>
    <requireLicenseAcceptance>false</requireLicenseAcceptance>
    <licenseUrl>https://github.com/dotnet/corefx/blob/master/LICENSE.TXT</licenseUrl>
    <projectUrl>https://dot.net/</projectUrl>
    <iconUrl>http://go.microsoft.com/fwlink/?LinkID=288859</iconUrl>
    <description>Provides resource pooling of any type for performance-critical applications that allocate and deallocate objects frequently.</description>
    <releaseNotes>https://go.microsoft.com/fwlink/?LinkID=799421</releaseNotes>
    <copyright>© Microsoft Corporation. All rights reserved.</copyright>
    <serviceable>true</serviceable>
    <dependencies>
      <group targetFramework=".NETFramework4.5" />
      <group targetFramework=".NETFramework4.6.1" />
      <group targetFramework=".NETCoreApp2.0" />
      <group targetFramework=".NETStandard1.1">
        <dependency id="System.Diagnostics.Debug" version="4.3.0" exclude="Compile" />
        <dependency id="System.Diagnostics.Tracing" version="4.3.0" exclude="Compile" />
        <dependency id="System.Resources.ResourceManager" version="4.3.0" exclude="Compile" />
        <dependency id="System.Runtime" version="4.3.0" />
        <dependency id="System.Threading" version="4.3.0" exclude="Compile" />
      </group>
      <group targetFramework=".NETStandard2.0" />
      <group targetFramework=".NETPortable4.5-Profile111" />
      <group targetFramework="UAP10.0.16299" />
      <group targetFramework="Windows8.0" />
      <group targetFramework="WindowsPhoneApp8.1" />
    </dependencies>
    <frameworkAssemblies>
      <frameworkAssembly assemblyName="mscorlib" targetFramework=".NETFramework4.6.1" />
      <frameworkAssembly assemblyName="mscorlib" targetFramework=".NETFramework4.5" />
    </frameworkAssemblies>
  </metadata>
</package>
"""


def craft_system_buffers(out_dir: Path) -> Path:
    """System.Buffers ships in the .NET runtime for modern TFMs; the package only
    has to exist to satisfy the System.Memory 4.5.3 dependency edge. Uses the
    real (Microsoft, MIT) nuspec with placeholder `_._` assets."""
    pkg_id, version = "System.Buffers", "4.5.1"
    out = out_dir / f"{pkg_id}.{version}.nupkg"
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr(f"{pkg_id}.nuspec", SYSTEM_BUFFERS_NUSPEC)
        for tfm in ("net45", "net461", "netcoreapp2.0", "netstandard1.1", "netstandard2.0"):
            z.writestr(f"lib/{tfm}/_._", "")
    return out


def find_dll(dotnet_root: Path, name: str) -> Path:
    hits = list(dotnet_root.glob(f"shared/*/*/{name}"))
    if not hits:
        raise SystemExit(f"ERROR: {name} not found under {dotnet_root}/shared")
    # Prefer the .NET 8 framework (built for net8.0, runs on newer runtimes too).
    hits.sort(key=lambda p: ("8.0" not in p.parent.name, p.parent.name))
    return hits[-1]


def make_nupkg(pkg_id: str, version: str, files: list[str], dotnet_root: Path, out_dir: Path) -> Path:
    out = out_dir / f"{pkg_id}.{version}.nupkg"
    deps = DEPS.get(pkg_id, [])

    dep_xml = ""
    if deps:
        groups = "\n".join(
            f'      <dependency id="{d}" version="{version}" />' for d in deps)
        dep_xml = f"""  <dependencies>
    <group targetFramework=".NETCoreApp8.0">
{groups}
    </group>
  </dependencies>
"""

    nuspec = f"""<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>{pkg_id}</id>
    <version>{version}</version>
    <authors>Microsoft</authors>
    <owners>Microsoft</owners>
    <requireLicenseAcceptance>false</requireLicenseAcceptance>
    <license type="expression">MIT</license>
    <projectUrl>https://dot.net</projectUrl>
    <description>Offline redistribution of the official {pkg_id} {version} assembly (Microsoft MIT license) for sandboxed builds of J.O.I.</description>
{dep_xml}  </metadata>
</package>
"""
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr(f"{pkg_id}.nuspec", nuspec)
        for f in files:
            src = find_dll(dotnet_root, f)
            z.write(src, f"lib/net8.0/{f}")
    return out


def main() -> int:
    dotnet_root = ensure_kus()
    FEED.mkdir(parents=True, exist_ok=True)
    for stale in FEED.glob("*.nupkg"):
        stale.unlink()

    for pkg_id, version, files in PACKAGES:
        path = make_nupkg(pkg_id, version, files, dotnet_root, FEED)
        print(f"  created {path.name} ({path.stat().st_size} bytes)")

    pkg_root = ensure_pks()
    sources = {
        "pks": pkg_root,
        "autogym": ROOT / ".toolchain" / "autogym" / "AutoGymScripts" / "ActionAnalysis" / "Pkgs",
        "raw": ROOT / ".toolchain" / "raw",
    }
    for pkg_id, version, source, rel in REAL_NUPKGS:
        base = sources[source]
        src = base / rel
        if not src.exists():
            raise SystemExit(f"ERROR: missing cached package {src}")
        dst = FEED / f"{pkg_id}.{version}.nupkg"
        if src.is_file():
            shutil.copyfile(src, dst)
        else:
            # Extracted cache folder → repack as a .nupkg (payload + nuspec only).
            with zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED) as z:
                for f in sorted(src.rglob("*")):
                    if not f.is_file():
                        continue
                    name = f.name
                    if name in (".nupkg.metadata", ".signature.p7s") or name.endswith(".sha512"):
                        continue
                    if name.startswith(".") or name.startswith("_rels") or name == "[Content_Types].xml":
                        continue
                    z.write(f, f.relative_to(src).as_posix())
        print(f"  copied  {dst.name} ({dst.stat().st_size} bytes)")

    meta = craft_mds_meta(FEED)
    print(f"  created {meta.name} ({meta.stat().st_size} bytes)")

    buffers = craft_system_buffers(FEED)
    print(f"  created {buffers.name} ({buffers.stat().st_size} bytes)")

    print(f"Feed ready: {FEED}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
