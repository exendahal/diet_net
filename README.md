<div align="center">

<img src="docs/icon.png" width="96" alt="DietNet logo" />

# DietNet

**Put your .NET installation on a diet.**

See exactly how much disk space your .NET SDK and workloads are using —
and reclaim it safely, with one click.

</div>

![DietNet screenshot](docs/screenshot.png)

---

## What is DietNet?

If you build with .NET — especially mobile apps with MAUI, Android, iOS or WASM —
your `dotnet` folder quietly grows to **tens of gigabytes**. Old workload packs
pile up every time you update the SDK, and the only way to clear them is a set of
CLI commands most developers have never heard of.

DietNet is a small, native desktop app that shows you where all that space went
and lets you clean it up safely — the same `dotnet` commands the experts use, one
button instead of a memorized incantation. It runs on **Windows, macOS and Linux**.

## Features

- 📊 **Visual storage breakdown** — a clear, sortable, filterable view of what's
  eating your disk, from top-level folders (packs, SDK, runtimes…) down to
  individual packs and versions, each with a size bar.
- 🧮 **Total on disk at a glance** — the headline number for your whole .NET
  install, plus a combined figure that includes your developer caches.
- 🧩 **Workloads** — see every installed workload (MAUI, Android, iOS, WASM, …)
  with an estimate of how much disk each one is responsible for.
- 🧱 **SDKs** — see every installed SDK with its size and remove one you no longer
  need. On Windows/macOS DietNet drives Microsoft's official **.NET Uninstall
  Tool** (`dotnet-core-uninstall`); if it isn't installed — or on Linux — DietNet
  shows and copies the exact command to run instead.
- 🧹 **One-click cleanup** — reclaim space using the official tooling:
  *Clean orphaned packs*, *Deep clean*, or uninstall a single workload. Every
  action shows you the exact command first and defaults to **Cancel**.
- ♻️ **Reclaimed-space report** — DietNet re-scans automatically after a cleanup
  and tells you exactly how much it freed.
- 🗄️ **Developer caches** — sizes for the NuGet global-packages cache, Android
  SDK, Android emulator (AVD) images, and Xcode archives / DerivedData /
  simulators, with copyable cleanup commands. NuGet, Xamarin logs, the installers that
  Visual Studio and .NET setup leave in Temp, and Xcode DerivedData clear in-app,
  one at a time or all at once with **Clear all**.
- 🖥️ **Live output log** — watch the real `dotnet` output stream as it runs, with
  copy-to-clipboard.
- ⬆️ **In-app updates** — a manual **Check for updates** button compares your build
  against the latest GitHub release and, if there's a newer one, shows the release
  notes and downloads the right build for your platform.
- 🌗 **Light & dark themes** that follow your OS, and **no telemetry**. The *only*
  network request DietNet ever makes is the update check — and only when you click
  it. Scanning and cleanup are entirely offline.

### Safe by design

DietNet **never deletes files inside your dotnet folder itself**. Every
destructive action runs through official .NET tooling — the `dotnet` CLI for
workload cleanup, and Microsoft's `dotnet-core-uninstall` tool for removing an
SDK — shows you the exact command beforehand, and asks for confirmation. Scanning
is completely read-only.

## Download & run

Grab the build for your platform from the [**Releases**](../../releases) page —
each one is a **self-contained** executable, so you don't need to install .NET to
run it.

- **Windows** — unzip and run `DietNet.exe`.
- **macOS** — the build isn't code-signed/notarized yet, so macOS blocks it until
  you clear the quarantine flag and ad-hoc re-sign it. Use the **arm64** build on
  Apple Silicon and **x64** on Intel Macs, then:

  1. Unzip the download.
  2. Open **Terminal** and `cd` into the unzipped folder.
  3. Run these three commands:

     ```bash
     xattr -cr DietNet        # remove the download quarantine flag
     chmod +x DietNet         # restore the executable bit (zip often drops it)
     codesign --force --deep --sign - DietNet   # ad-hoc re-sign (required on Apple Silicon)
     ```

  4. Run it:

     ```bash
     ./DietNet
     ```
- **Linux** — unzip, then `chmod +x DietNet && ./DietNet`.

> You'll still need a .NET SDK installed on the machine — that's the thing DietNet
> is helping you manage.

## Requesting features & reporting bugs

Ideas and bug reports are welcome!

- 💡 **Want a feature?** If it fits DietNet's goal — understanding and safely
  reclaiming .NET disk space — [**open a feature request**](../../issues/new?template=feature_request.md)
  and describe the problem you're trying to solve.
- 🐛 **Hit a bug?** [**Open a bug report**](../../issues/new?template=bug_report.md).
  Including your OS, DietNet version, and the **Log** panel output makes it much
  faster to fix.

Please check the [existing issues](../../issues) first in case it's already been
raised.

## Roadmap

- Android AVD / Xcode simulator cleanup **in-app** (currently informational).
- Scheduled / startup scan with a notification when reclaimable space is high.
- Localization.

---

## For developers

DietNet is an [Avalonia UI](https://avaloniaui.net/) 11 app (MVVM,
CommunityToolkit.Mvvm) with a single cross-platform codebase; platform differences
live behind service interfaces (path detection, elevation, caches).

### Build & run from source

Requires the **.NET 8 SDK** (or later).

```bash
dotnet run --project src/DietNet/DietNet.csproj
```

### Publish a self-contained binary

```bash
# Swap the RID for your platform: win-x64, win-arm64, osx-x64, osx-arm64, linux-x64
dotnet publish src/DietNet/DietNet.csproj -c Release -r win-x64 \
  --self-contained true -p:PublishSingleFile=true
```

CI ([`.github/workflows/build.yml`](.github/workflows/build.yml)) builds all five
targets on every push and attaches zipped binaries to tagged releases.

### Project layout

| Path | What's there |
|---|---|
| `src/DietNet/Services` | Platform services — dotnet detection, storage scanner, CLI runner, elevation, external caches |
| `src/DietNet/ViewModels` | MVVM state & commands |
| `src/DietNet/Views` | Avalonia XAML (main window, dialogs) |
| `src/DietNet/Styles` | Design-system tokens, control styles and icons (light/dark) |

Contributions are welcome — see the pull-request template for the checklist.

## License

MIT.
