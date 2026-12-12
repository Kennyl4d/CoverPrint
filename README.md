<h1 align="center">CoverPrint</h1>

<p align="center"><img width="112" height="112" alt="CoverPrint" src="assets/icon/coverprint.svg" /></p>

<p align="center"><strong>A lightweight DVD and Blu-ray cover printing tool for Windows and Linux.</strong><br>Prepare print-ready covers at accurate physical dimensions with a clean, native Fluent interface.</p>

<p align="center">
<a href="../../releases/latest"><img alt="Download" src="https://img.shields.io/badge/Download-Windows%20%7C%20Linux-0078D4?style=flat-square"></a>
<a href="../../actions/workflows/release.yml"><img alt="Release build" src="https://github.com/Kennyl4d/CoverPrint/actions/workflows/release.yml/badge.svg?branch=main"></a>
<a href="LICENSE"><img alt="License: GPL v3.0" src="https://img.shields.io/badge/License-GPL--3.0-blue?style=flat-square"></a>
</p>

CoverPrint converts existing PNG and JPEG cover artwork into A4 landscape PDFs for DVD and Blu-ray cases.

## Downloads

Get the latest version from the [Releases page](../../releases/latest).

**Windows 10/11 (64-bit):** run `CoverPrint-<version>-Windows-Setup.exe`, or extract `CoverPrint-<version>-Windows-Portable.zip` and launch `CoverPrint.exe`. Nothing else needs to be installed. The installer upgrades an existing CoverPrint installation in place.

**Linux:** install `CoverPrint.flatpak` with your software manager, or run:

```sh
flatpak install --user ./CoverPrint.flatpak
```

Without Flatpak, extract `CoverPrint-<version>-Linux-x64.tar.gz` and run `./install.sh` inside the extracted folder (installs for the current user; `./install.sh --uninstall` removes it).

## Features

- Accurate DVD and Blu-ray cover size presets.
- Exact fit, preserve aspect ratio, and fill-and-crop modes.
- Live A4 print preview with optional crop marks.
- Image size and effective print resolution (DPI) at a glance.
- A4 landscape PDF export at actual size, in the background, with safe replacement of existing files.
- Lossless output: compatible JPEG artwork is embedded unchanged; PNG artwork is stored losslessly.
- EXIF orientation support; transparent areas are printed as white.
- Remembered case format, image fitting, crop marks and appearance between launches.
- Built-in updates: CoverPrint checks GitHub for new versions once a day and can install them by itself (Windows installer and Linux archive; the portable ZIP and Flatpak link to the download).
- Light, dark and system appearance.
- Automatic language detection in 14 languages, with English fallback.
- Native WinUI 3 interface on Windows; Avalonia Fluent interface on Linux.
- Image processing is fully offline; the network is only used to check for updates, which can be turned off.

## Supported case sizes

| Case | Cover dimensions |
|---|---|
| DVD standard | 273 × 183 mm |
| DVD slim | 266 × 183 mm |
| Blu-ray 12 mm | 264 × 148 mm |
| Blu-ray 14 mm | 266 × 148 mm |
| Blu-ray 5 mm | 257 × 148 mm |

Measure the physical case before printing. Exact fit may stretch images with mismatched proportions; preserve aspect ratio may add margins; fill and crop may cut off image edges.

## Languages

CoverPrint follows the system language automatically. Supported languages (14):

English, Italian, Czech, German, Spanish, French, Japanese, Korean, Polish, Brazilian Portuguese, Russian, Turkish, Simplified Chinese, and Traditional Chinese.

## Printing

Export the cover as an A4 landscape PDF. Print at **100% / actual size**, with fit-to-page and automatic scaling disabled. Check the dimensions with a ruler before cutting.

## Source code and builds

CoverPrint is written in C# on .NET 10 and compiled to native code (Native AOT).

| Folder | Contents |
|---|---|
| [`src/CoverPrint.Core`](src/CoverPrint.Core) | Page layout, PDF writer, settings and translations shared by both editions |
| [`src/CoverPrint.Windows`](src/CoverPrint.Windows) | Windows edition (WinUI 3, Windows App SDK) |
| [`src/CoverPrint.Linux`](src/CoverPrint.Linux) | Linux edition (Avalonia, Fluent theme) |
| [`tests/CoverPrint.Tests`](tests/CoverPrint.Tests) | Automated tests |
| [`packaging`](packaging) | Flatpak manifest, desktop metadata and Windows installer |

Build locally with the .NET 10 SDK:

```sh
dotnet test tests/CoverPrint.Tests
dotnet publish src/CoverPrint.Linux -c Release -r linux-x64 -o dist/linux
```

The Windows edition is built on Windows with `dotnet publish src/CoverPrint.Windows -c Release -r win-x64 -p:Platform=x64 -o dist/windows`. GitHub Actions builds, tests and publishes every package from [`.github/workflows`](.github/workflows).

## Feedback

Found a problem? Open an [issue](../../issues) and include your operating system, CoverPrint version, reproduction steps, and error messages.

## License

CoverPrint is licensed under the **GNU General Public License v3.0**. See [LICENSE](LICENSE). Third-party components retain their respective licenses.

## Credits

| | |
|---|---|
| **KENNY** ([Kennyl4d](https://github.com/Kennyl4d)) | Author, maintainer |
| **Claude** (Anthropic) | Developer: 2.0 rewrite, Windows and Linux editions, icon |
