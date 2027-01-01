"""Build a native, unsigned Studio installer on the target operating system."""

import argparse
import platform
import plistlib
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
ARTIFACTS = REPO / "artifacts"
APP_ID = "com.github.ifmelate.sharpcell.studio"


def check_payload(payload, rid):
    host, runtime = {
        "osx": ("SharpCell.Studio", "libcoreclr.dylib"),
        "linux": ("SharpCell.Studio", "libcoreclr.so"),
        "win": ("SharpCell.Studio.exe", "coreclr.dll"),
    }[rid.split("-")[0]]
    for name in (host, "SharpCell.Studio.dll", "budget.xlsx", runtime):
        if not (payload / name).is_file():
            raise FileNotFoundError(payload / name)


def app_bundle(payload, root, version):
    app = root / "SharpCell Studio.app"
    contents = app / "Contents"
    contents.mkdir(parents=True)
    payload.rename(contents / "MacOS")
    info = {
        "CFBundleIdentifier": APP_ID,
        "CFBundleName": "SharpCell Studio",
        "CFBundleExecutable": "SharpCell.Studio",
        "CFBundlePackageType": "APPL",
        "CFBundleVersion": version,
        "CFBundleShortVersionString": version,
        "NSHighResolutionCapable": True,
    }
    (contents / "Info.plist").write_bytes(plistlib.dumps(info))
    return app


def debian_tree(payload, root, version, rid):
    metadata = root / "DEBIAN"
    metadata.mkdir(parents=True)
    arch = "amd64" if rid == "linux-x64" else "arm64"
    (metadata / "control").write_text(
        f"Package: sharpcell-studio\nVersion: {version}\nArchitecture: {arch}\n"
        "Maintainer: SharpCell Studio local builds <studio@localhost.invalid>\n"
        "Section: office\nPriority: optional\n"
        "Depends: libc6, libgcc-s1, libstdc++6, libfontconfig1, libx11-6, libice6, libsm6, "
        "libxrandr2, libxi6, libxcursor1, libxext6, libicu72 | libicu74 | libicu76, libssl3, zlib1g\n"
        "Description: Review and compare Excel workbooks with SharpCell Studio\n",
        encoding="utf-8",
    )
    (root / "opt").mkdir()
    payload.rename(root / "opt/sharpcell-studio")
    applications = root / "usr/share/applications"
    applications.mkdir(parents=True)
    (applications / "sharpcell-studio.desktop").write_text(
        "[Desktop Entry]\nType=Application\nName=SharpCell Studio\n"
        "Exec=/opt/sharpcell-studio/SharpCell.Studio %f\nTerminal=false\n"
        "Categories=Office;Spreadsheet;\n",
        encoding="utf-8",
    )


def publish(stage, rid, preview, feed):
    payload = stage / "publish"
    args = [
        "dotnet", "publish", HERE.parent / "SharpCell.Studio.csproj",
        "-c", "Release", "-f", "net10.0", "-r", rid, "--self-contained", "true",
        "--artifacts-path", stage / "artifacts", "-o", payload, "-m:1",
        "-p:UseSharedCompilation=false", "-p:UsedAvaloniaProducts=", "-p:DebugType=None",
    ]
    if preview:
        for name in ("SharpCell", "SharpCell.Testing", "SharpCell.Xlsx"):
            archive = feed / f"{name}.{preview}.nupkg"
            if not archive.is_file():
                raise FileNotFoundError(archive)
        args.extend([f"-p:SharpCellPreviewVersion={preview}", f"-p:RestoreAdditionalProjectSources={feed}"])
    subprocess.run(args, cwd=REPO, check=True)
    check_payload(payload, rid)
    shutil.copyfile(REPO / "LICENSE", payload / "SharpCell.Grid.LICENSE.txt")
    return payload


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", required=True, help="numeric installer version, e.g. 0.14.3")
    parser.add_argument("--preview", help="exact SharpCell preview package version")
    parser.add_argument("--feed", type=Path, default=ARTIFACTS / "studio-preview")
    options = parser.parse_args()
    version = options.version
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
        parser.error("--version requires three decimal components")
    if options.preview and not re.fullmatch(r"[0-9A-Za-z.-]+", options.preview):
        parser.error("invalid preview version")
    system = platform.system()
    arch = {"arm64": "arm64", "aarch64": "arm64", "x86_64": "x64", "amd64": "x64"}.get(platform.machine().lower())
    if not arch or system not in ("Darwin", "Linux", "Windows") or (system == "Windows" and arch != "x64"):
        parser.error("supported hosts: macOS or Linux x64/arm64, Windows x64")
    prefix, tool, suffix = {
        "Darwin": ("osx", "pkgbuild", "pkg"),
        "Linux": ("linux", "dpkg-deb", "deb"),
        "Windows": ("win", "ISCC.exe", "exe"),
    }[system]
    if not shutil.which(tool):
        parser.error(f"{tool} is required on PATH")
    rid = f"{prefix}-{arch}"
    out = ARTIFACTS / "studio-installers"
    out.mkdir(parents=True, exist_ok=True)
    name = f"SharpCell-Studio-{version}-{rid}"
    with tempfile.TemporaryDirectory(dir=out) as folder:
        stage = Path(folder)
        payload = publish(stage, rid, options.preview, options.feed.resolve())
        root = stage / "root"
        package = stage / f"{name}.{suffix}"
        if system == "Darwin":
            bundle = app_bundle(payload, root, version)
            subprocess.run(["plutil", "-lint", bundle / "Contents/Info.plist"], check=True)
            subprocess.run([tool, "--root", root, "--install-location", "/Applications",
                            "--identifier", APP_ID, "--version", version, package], check=True)
            extracted = stage / "expanded"
            subprocess.run(["pkgutil", "--expand-full", package, extracted], check=True)
            check_payload(extracted / "Payload" / bundle.name / "Contents/MacOS", rid)
        elif system == "Linux":
            debian_tree(payload, root, version, rid)
            subprocess.run([tool, "--root-owner-group", "--build", root, package], check=True)
            subprocess.run([tool, "--info", package], check=True)
        else:
            subprocess.run([tool, f"/DStudioVersion={version}", f"/DSourceDirPath={payload}",
                            f"/O{stage}", f"/F{name}", HERE / "studio.iss"], check=True)
        result = package.replace(out / package.name)
        print(result)


if __name__ == "__main__":
    main()
