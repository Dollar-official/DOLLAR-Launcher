<p align="center">
  <img src="assets/banners/banner.jpg" alt="BIG DOLLAR Banner" width="100%">
</p>

<p align="center">
  <img src="assets/images/bigdollar.png" alt="BIG DOLLAR Logo" width="104">
</p>

<h1 align="center">BIG DOLLAR Launcher</h1>

<p align="center">
  <b>Premium Windows compatibility launcher crafted in Luxury Black &amp; Gold.</b><br>
  Made by <b>Dollar</b> &nbsp;·&nbsp; Developer: <b>Ubaid Bilal</b>
</p>

<p align="center">
  <a href="https://github.com/Dollar-official/DOLLAR-Launcher/releases/latest">
    <img src="https://img.shields.io/github/v/release/Dollar-official/DOLLAR-Launcher?style=flat-square&color=DFB958&label=Latest%20Release" alt="Latest Release">
  </a>
  <img src="https://img.shields.io/badge/Version-5.9.3-DFB958?style=flat-square" alt="Version 5.9.3">
  <a href="https://github.com/Dollar-official/DOLLAR-Launcher/actions/workflows/build.yml">
    <img src="https://github.com/Dollar-official/DOLLAR-Launcher/actions/workflows/build.yml/badge.svg" alt="Build Status">
  </a>
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-111115?style=flat-square&logo=windows&logoColor=DFB958" alt="Platform Windows x64">
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-GPL--3.0-9E7621?style=flat-square" alt="License GPL-3.0">
  </a>
</p>

<p align="center">
  <a href="https://github.com/Dollar-official/DOLLAR-Launcher/releases/latest"><b>Download Latest Release</b></a>
  &nbsp;·&nbsp; <a href="https://discord.gg/2erTQEGGS"><b>Join Discord</b></a>
  &nbsp;·&nbsp; <a href="#features">Features</a>
  &nbsp;·&nbsp; <a href="#installation">Installation</a>
  &nbsp;·&nbsp; <a href="#automatic-updates">Updates</a>
  &nbsp;·&nbsp; <a href="CHANGELOG.md">Changelog</a>
</p>

---

> **Unofficial fan project.** No game files are included. You need your own copy of `game_scarlett_master.exe`. Not made, approved, or supported by Microsoft or any game publisher.

## Overview

**BIG DOLLAR Launcher** (`v5.9.3`) is a lightweight, high-performance Windows desktop launcher built with C# WPF (.NET Framework 4.8) in the custom **Obsidian Reserve** black-and-gold design system. It delivers the Universal Game Optimizer (`SMART BOOST` & `EXTREME BOOST`), hardware-aware tuning, latency diagnostics, live system telemetry, mod conflict checking, safe config restore points, and seamless in-app GitHub Releases auto-updates.

## Screenshots

<p align="center">
  <img src="assets/screenshots/play.png" alt="BIG DOLLAR Play Dashboard" width="96%">
</p>

<p align="center">
  <img src="assets/screenshots/system.png" alt="BIG DOLLAR System Check & Live Telemetry" width="48%">
  &nbsp;
  <img src="assets/screenshots/keys.png" alt="BIG DOLLAR Keyboard & Controller Check" width="48%">
</p>

## Features

- **5 Performance Modes:** Ultra Performance, Performance, Balanced, Quality, and Ultra Quality — each tuned to your GPU and VRAM.
- **One-Click Presets & Custom Profiles:** Switch between **Max FPS**, **Card Default**, and **Sharp Visuals** or save/load named profiles under `sets\profiles\`.
- **Live Hardware Monitoring:** Real-time CPU %, RAM usage, and NVIDIA NVML GPU %, temperature, clock, and VRAM readout (pauses while gaming).
- **FPS & Frame-Time Analytics:** Session history with average FPS, 1% low, 0.1% low, average frame time (ms), side-by-side comparison, and one-click diagnostic reports.
- **Mod Manager & Conflict Detection:** Checks mods for updates from their GitHub pages and flags duplicates, missing `ViceHook.dll`, conflicting trainers, and 0-byte files.
- **Safe Configuration & Saves:** Automatic save backups, manual restore points (`potato.ini`, `controls.ini`, `settings.ini`, `menu_style.ini`), and validation before launch.
- **In-App GitHub Auto-Updater:** Checks `Dollar-official/DOLLAR-Launcher` Releases automatically, shows inline changelogs, tracks download progress with SHA-256 verification, and updates safely via `BigDollarUpdater.exe` without touching user data.
- **Upscaling & Frame Generation:** Built-in support for XeSS, FSR, DLSS, MVFG, OptiScaler, and ANR.

## Installation

1. Download **`BIG-DOLLAR-Portable.zip`** from **[GitHub Releases](https://github.com/Dollar-official/DOLLAR-Launcher/releases/latest)**.
2. Extract the entire ZIP to a folder on a drive with at least 20 GB free.
3. Ensure your runtime engine files (`engines\fast\larp.exe`, `D3D12\D3D12Core.dll`, `SDL3.dll`, MSVC runtimes, and `shader-replace*`) are present in `engines\fast\`.
4. Open **`BIG DOLLAR.exe`** (keep `potato.ini`, `controls.ini`, `defaults\`, and `BigDollarUpdater.exe` in the same folder).
5. Select your game folder (containing `game_scarlett_master.exe`) under **Setup → Game folder**, prepare shaders, and click **Play**.

## Automatic Updates

BIG DOLLAR checks **GitHub Releases** automatically at startup and every 6 hours while open (toggleable under **Setup → Check for updates automatically**).

- Click **`Check for updates`** in the bottom dock or **Setup** page anytime.
- When a newer release is found (for example `5.9.0` → `5.9.1`), the launcher displays **`NEW UPDATE AVAILABLE`** with **`[ VIEW CHANGELOG ]`** and **`[ UPDATE NOW ]`**.
- `BigDollarUpdater.exe` verifies the SHA-256 hash, creates a config backup in `config-backups\`, replaces launcher binaries, preserves `potato.ini`, `controls.ini`, saves, caches, and mods, and restarts automatically.

## Version History

| Version | Channel | Highlights |
| --- | --- | --- |
| **v5.9.1** | `stable` | Smart PC Optimization (4 dynamic hardware-aware profiles, Laptop/Desktop & weakest-link detection, backup/restore), reliable first-launch popup, DOLLAR Radio (`ViceHook` + `spotify_radio.asi`), and complete portable package. |
| **v5.9.0** | `stable` | Initial BIG DOLLAR release with Obsidian Reserve UI, GitHub auto-updater, live telemetry, presets, profiles, mod conflict checker, and config restore points. |

See the full **[CHANGELOG.md](CHANGELOG.md)** for details.

## Building From Source

Requirements on Windows: **.NET 8 SDK** and **Git Bash** (Rust `1.98.1` + VS C++ Build Tools + Windows SDK `dxc.exe` only if rebuilding `engine/`).

```bash
bash build.sh launcher    # builds out/BIG DOLLAR.exe + out/BigDollarUpdater.exe + companion files
bash build.sh engine      # optional: builds engine/target/final/release/larp.exe
```

See **[docs/UPDATING.md](docs/UPDATING.md)** for publishing new versions (`v5.9.1`, `v5.10.0`, `v6.0.0`) through GitHub Actions.

## Repository Structure

```text
DOLLAR-Launcher/
  launcher/           # C# WPF launcher source code & XAML UI
  updater/            # Portable update helper (BigDollarUpdater.exe)
  engine/             # Rust compatibility engine source
  assets/             # Logos, icons, banners, and screenshots
  licences/           # Third-party licences
  redist/             # Redistributable DLL placement guide
  docs/               # Release & update guides
  .github/workflows/  # CI build & automated GitHub Release workflows
  version.json        # Central version metadata
  update-manifest.json
  CHANGELOG.md
  README.md
  LICENSE
```

## Support & Community

- **Discord:** [Join BIG DOLLAR Discord](https://discord.gg/2erTQEGGS)
- **Releases & Downloads:** [GitHub Releases](https://github.com/Dollar-official/DOLLAR-Launcher/releases/latest)
- **Issues & Bug Reports:** [GitHub Issues](https://github.com/Dollar-official/DOLLAR-Launcher/issues)

## Credits & License

Licensed under **GPL-3.0-or-later** — see [LICENSE](LICENSE), [NOTICE](NOTICE), and [CREDITS.md](CREDITS.md).
Made by **Dollar** · Developer: **Ubaid Bilal**.
