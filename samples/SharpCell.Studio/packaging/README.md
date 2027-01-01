# Local Studio installers

Run the build on the target operating system. It publishes a self-contained .NET 10 Release into a temporary directory under `artifacts/studio-installers`. Only the resulting installer remains there. Rebuilding the same version for the same host replaces that file. The script does not invoke an installer, upload files, sign an installer or request notarization.

Use Python 3.9 or later, the repository's .NET 10 SDK and the platform tools below. NuGet access is needed for uncached dependencies and runtime packs.

| Host | Build prerequisite | Output and destination |
| --- | --- | --- |
| macOS arm64 or x64 | `pkgbuild`, `pkgutil`, `plutil` | Unsigned component package for `/Applications/SharpCell Studio.app` |
| Windows x64 | Inno Setup 6.3 or later with `ISCC.exe` on PATH | Per-user installer for `%LOCALAPPDATA%\Programs\SharpCell Studio` and a Start menu shortcut |
| Debian 12 or Ubuntu 24.04, arm64 or x64 | `dpkg-deb` | Debian package for `/opt/sharpcell-studio` and a desktop entry. The runtime needs system libraries and an X11 session or XWayland. |

## Build from the repository root

Use a numeric installer version with three components. This value is independent of the SharpCell dependency version. Without `--preview` the build uses the repository's stable package pins.

```sh
python3 -B samples/SharpCell.Studio/packaging/test_build.py
python3 -B samples/SharpCell.Studio/packaging/build.py --version 0.13.0
```

For preview features, prepare a feed containing matching `SharpCell`, `SharpCell.Xlsx` and `SharpCell.Testing` NuGet packages. The existing `samples/SharpCell.Studio/preview.sh --build-only` helper creates the default feed under `artifacts/studio-preview` and prints the package version. Pass that exact version to `--preview`. Use a unique package version for each new build of the engine to avoid stale NuGet cache entries. On Windows, copy the three packages from the build host if needed and use `py -3` in place of `python3`.

This example uses the local installer version 0.14.3 and a specific preview feed.

```sh
python3 -B samples/SharpCell.Studio/packaging/build.py --version 0.14.3 \
    --preview 0.14.0-preview.studio.20261229.3 --feed artifacts/studio-preview
```

Record the source revisions, installer version, package versions, SDK, target CPU and packaging tool versions to repeat a build. Native package tools can include timestamps, so package hashes may differ between runs.

## Checks without installation

All builds verify that the published folder contains the launcher, Studio assembly, .NET runtime and demo workbook. The macOS build validates the property list and expands the resulting package to check its payload. The Debian build reads the completed package metadata with `dpkg-deb --info`. The Python tests check the expected file layout without invoking native package tools.

For an additional macOS inspection, run the following commands against the generated file. An unsigned package reports `no signature` and the signature check can return a nonzero exit code.

```sh
pkgutil --payload-files artifacts/studio-installers/SharpCell-Studio-0.14.3-osx-arm64.pkg
pkgutil --check-signature artifacts/studio-installers/SharpCell-Studio-0.14.3-osx-arm64.pkg
```
