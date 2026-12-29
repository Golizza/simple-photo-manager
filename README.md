<p align="center">
  <img src="src/SimplePhotoManager.App/Assets/icon-256.png" width="96" alt="Simple Photo Manager icon">
</p>

<h1 align="center">Simple Photo Manager</h1>

<p align="center">
  Import, view and edit your photos in one calm desktop app.<br>
  Windows · C# / .NET 10 · Avalonia
</p>

<p align="center">
  <b>English</b> · <a href="README.vi.md">Tiếng Việt</a>
</p>

<p align="center"><img src="screenshots/en/view-grid.jpg" alt="The View screen: folder tree on the left, photo grid on the right"></p>

---

Simple Photo Manager does the three things a photographer does every day: copy photos off the memory card, look through them, and make simple colour edits. It does them in one window, and each screen shows only what you need right now.

It was built for personal use, after XnView, darktable and digiKam felt either cluttered or incomplete for this everyday loop.

> **Status:** 1.0 is out. Get the installer or the portable zip from the [Releases](../../releases) page.

## A quick tour

1. **Insert a memory card.** The app notices it and shows your photos grouped by day. Click **Import**: each photo is copied into the right folder and checked against the card.
2. **Look through the photos.** Browse the grid, open one photo, zoom in, check the camera settings, and pick the ones you like.
3. **Edit the good ones.** Move a few sliders, crop, or apply one preset to the whole set. Your original files stay as they were.
4. **Export.** Choose the JPEG quality and size, and keep browsing while it runs.

The pictures below show each step.

## Features

### Import

<p align="center"><img src="screenshots/en/import.jpg" alt="The Import screen: photos on the card grouped by day, with the destination folders on the left"></p>

<table>
  <tr>
    <td width="50%"><img src="screenshots/en/folder-template.jpg" alt="The folder template editor"><br><sub>Build your own folder template</sub></td>
    <td width="50%"><img src="screenshots/en/import-done.jpg" alt="The import result"><br><sub>Every copied file is checked against the card</sub></td>
  </tr>
</table>

- Detects a memory card (a removable drive with a `DCIM` folder) within about 3 seconds. One click on the notice, one more on **Import**.
- Sorts photos into folders from a template you build: `{camera}/{year}/{year}-{month}-{day}` gives `Sony A7C/2026/2026-12-21/`. Other fields: `{make}`, `{type}`, `{event}`.
- Safe copy:
  - checks free space before starting;
  - compares every copied file with the card, and retries once if it doesn't match;
  - if you pull the card, cancel or lose power, finished photos are kept and half-written ones are removed, and the next import copies only what is missing.
- Remembers what was already imported (same name, size and capture time) as long as the copy still exists. Same content is skipped. Same name with different content gets `_1`, `_2`…
- Handles JPEG, HEIC, RAW (CR2, CR3, ARW, NEF, NRW, RAF, ORF, RW2, PEF, SRW, DNG) and video files. RAW+JPEG pairs stay together.
- **Eject** button: safely remove the card without leaving the app.

### View

<p align="center"><img src="screenshots/en/view-photo.jpg" alt="One photo opened, with the info panel showing camera, lens and exposure"></p>

- Fast folder browser with a drive tree, three thumbnail sizes and a justified grid. The target is a 5,000-photo folder scrollable in under 2 seconds on a mid-range PC.
- Can be set as the default Windows photo viewer. Double-click a photo in Explorer and it opens straight away.
- Shows the camera's embedded preview for RAW files. RAW+JPEG pairs show as one photo.
- Shows the edited version of each photo. The original file is never changed.
- Pick flags, sorting by date or name, zoom from 10% to 800%, and an info panel (camera, lens, exposure, ISO…).
- Right-click menu: **Open with…**, **Copy image** (the edited version), **Info**.
- Network drives (NAS): browse, edit and export over the network. Copes with slow or dropped connections.

### Edit

<p align="center"><img src="screenshots/en/edit.jpg" alt="The Edit screen: sliders on the right, presets at the bottom"></p>

<table>
  <tr>
    <td width="50%"><img src="screenshots/en/crop.jpg" alt="Cropping a photo"><br><sub>Crop, rotate and straighten</sub></td>
    <td width="50%"><img src="screenshots/en/batch-preset.jpg" alt="Applying a preset to 20 photos"><br><sub>One preset for the whole selection</sub></td>
  </tr>
</table>

<sub>The four built-in presets have Vietnamese names for now: <i>Trong</i> (clear), <i>Chiều ấm</i> (warm afternoon), <i>Phai</i> (faded), <i>Đen trắng</i> (black and white).</sub>

- Ten sliders: exposure, contrast, highlights, shadows, temperature, tint, saturation, fade, vignette, grain. Each has a number box for exact values.
- Crop (free, original ratio, 1:1, 4:5, 3:2, 16:9, 9:16), rotate, and straighten up to ±15°.
- **Non-destructive.** Edits are saved automatically in a small sidecar file next to the photo. Move the folder and the edits move with it.
- Presets with a strength slider. Four built-in looks. Apply a preset to hundreds of photos at once and undo the whole batch in one click.
- Optional **Save to original**: the first time, it backs up the untouched file and checks the backup byte for byte. **Restore original** brings it back.

### Export

<p align="center"><img src="screenshots/en/export.jpg" alt="The export box: JPEG quality, long edge, destination and GPS"></p>

- JPEG export with quality, long-edge size and GPS options. Exports in sRGB, keeps camera info and applies the correct rotation.
- Batch export keeps running in the background while you browse.

### Everywhere

<table>
  <tr>
    <td width="50%"><img src="screenshots/en/theme-default-dark.jpg" alt="Default dark theme"><br><sub>Default dark</sub></td>
    <td width="50%"><img src="screenshots/en/edit-dark.jpg" alt="The Edit screen in the dark theme"><br><sub>Editing in the dark theme</sub></td>
  </tr>
</table>

<table>
  <tr>
    <td width="50%"><img src="screenshots/en/theme-windows11-light.jpg" alt="Windows 11 light theme"><br><sub>Windows 11 light</sub></td>
    <td width="50%"><img src="screenshots/en/theme-windows11-dark.jpg" alt="Windows 11 dark theme"><br><sub>Windows 11 dark</sub></td>
  </tr>
</table>

<p align="center"><img src="screenshots/en/settings.jpg" alt="The Settings screen"></p>

- English and Vietnamese interface.
- Four themes: default light and dark, and Windows 11 light and dark. Follows the Windows text size setting.
- One window, three screens (Import, View, Edit). No floating windows and no shortcut-only features.

<sub>The photos in these screenshots are CC0 samples from Wikimedia Commons. See the [list of sources](screenshots/CREDITS.md).</sub>

## Safety rules

These rules are enforced in the code and covered by tests.

| | |
|---|---|
| **Your originals are never modified** | unless you click *Save to original* and confirm. A verified backup is kept first. |
| **Nothing is ever written to a memory card** | on any screen. Not even a sidecar file. |
| **Nothing is overwritten** | Name clashes get `_1`, `_2`… |
| **Delete means Recycle Bin** | and the app asks first. Drives without a Recycle Bin can't be deleted from. |

## Install

1. Download `SimplePhotoManager-…-Setup.exe` from [Releases](../../releases).
2. Run it. It installs for the current user only: no admin rights are needed, and no separate .NET install either.

Windows may warn that the installer isn't signed. Choose *More info → Run anyway*.

A portable `.zip` is also available. Unzip it and run `SimplePhotoManager.exe`.

**Requirements:** Windows 11, 64-bit (Windows 10 may work but is not tested). Linux and macOS are planned. The code is kept portable, with the Windows-only parts isolated in `Platform.Windows`.

## Build from source

You need the [.NET SDK 10.0.405](https://dotnet.microsoft.com/download) (pinned in `global.json`).

```bash
git clone https://github.com/Golizza/simple-photo-manager.git
cd simple-photo-manager
dotnet run --project src/SimplePhotoManager.App      # run the app (Windows)
dotnet test                                          # run all tests (Windows, Linux or WSL)
```

On Linux or WSL, the scripts in `bin/` wrap the same steps and are what CI runs:

| Script | Does |
|---|---|
| `bin/setup.sh` | Restore packages |
| `bin/test.sh` | Run every test; writes JUnit XML to `build/test-results/` |
| `bin/lint.sh` | `dotnet format` check (warnings are errors) |
| `bin/build.sh` | Trimmed Windows build plus a portable zip; also an NSIS `Setup.exe` if `makensis` is installed |

## How the code is organised

A modular monolith with MVVM:

```
src/
  SimplePhotoManager.SharedKernel       shared types and OS-facing interfaces
  SimplePhotoManager.Modules.Import     card scanning, folder templates, safe copy
  SimplePhotoManager.Modules.Library    folders, metadata, pick flags
  SimplePhotoManager.Modules.Editing    colour pipeline, crop, sidecar edits
  SimplePhotoManager.Modules.Presets    presets and strength scaling
  SimplePhotoManager.Modules.Export     JPEG export, Save to original
  SimplePhotoManager.Imaging            decoding (SkiaSharp, Magick.NET) and rendering
  SimplePhotoManager.Platform.Common    file system and portable fallbacks
  SimplePhotoManager.Platform.Windows   card detection, Recycle Bin, Open with, eject
  SimplePhotoManager.Presentation       view models (no UI framework types)
  SimplePhotoManager.App                Avalonia views, themes, composition
tests/                                  xUnit v3 tests
```

The core modules never call the UI or the operating system directly. File access, time and drives are passed in, so tests can simulate a pulled card, a full disk or a corrupt file.

## Feedback

This repository is a read-only mirror of the source code, updated at each release. Development happens elsewhere, so **pull requests are not accepted**.

Bug reports and ideas are welcome: please [open an issue](../../issues). For a bug, include the steps to reproduce it and the app version (Settings → bottom of the page → *Copy*).

## License

**Source-available, non-commercial.** Simple Photo Manager is released under the [PolyForm Noncommercial License 1.0.0](LICENSE). You may use, copy, modify and share it for any **non-commercial** purpose, including personal use, study, research, hobby projects, and use by charities, schools and public bodies. **Commercial use is not allowed** without a separate licence from the author. That includes selling it, bundling it into a paid product or service, and using it inside a business for commercial advantage.

Because it restricts commercial use, this licence is not an OSI-approved "open source" licence.

Third-party components keep their own licences. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Copyright © 2026 Golizza.
