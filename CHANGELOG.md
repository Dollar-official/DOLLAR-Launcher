# Changelog

All notable changes to **BIG DOLLAR Launcher** are documented in this file.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

## v5.9.3

- **Universal Game Optimizer:** Added a single unified optimization window inside the `SYSTEM` section (keeping the `Play` page uncluttered) with 6 sections: Hardware Analysis, Shader Analysis, Graphics & Rendering, Streaming & Loading, Stutter Analysis, and GPU Boost.
- **Hardware-Aware PC Detection:** Detects CPU model/cores/threads, GPU model and VRAM, RAM total/free, display resolution/refresh rate, storage type (`NVMe SSD`, `SATA SSD`, or `HDD` via native storage IOCTL with WMI fallback), GPU driver details, and utilization/temperatures where supported.
- **Smart Boost & Extreme Boost:** `SMART BOOST` applies safe hardware-aware optimizations; `EXTREME BOOST` performs deeper CPU/GPU/VRAM/RAM/storage/shader/frame-time diagnosis, requires explicit confirmation after displaying the power/heat/noise warning, and applies additional supported optimizations without forcing overclocking, voltage changes, or bypassing thermal/power limits.
- **Four Hardware-Aware Profiles + Auto Mode:** Added `SUPER SMOOTH`, `BALANCED`, `HIGH QUALITY`, `LOW-END PC`, and `AUTO MODE`, plus 4 GB VRAM safety guardrails (disabling `fg_even` when `frame_generator=xess`).
- **Performance Monitor & Fix Latency Separation:** Separated `Performance Monitor` into its own dedicated monitoring dashboard; upgraded `FIX LATENCY` with diff-only safe fixes, progress reporting, per-item `SUCCESS`/`PARTIAL`/`FAILED`/`MANUAL` outcomes, and the 8-stage `OPTIMIZE MY PC` system optimizer with standard UAC prompting.
- **Reliability & Branding:** Fixed timestamp-safe restore-point collisions, isolated registry backup/restore guards, added `0xC0000005` `larp-image-*.dll` crash diagnostics, fixed the `PERFORMANCE TIER` / auto-status UI overlap, updated all launcher/updater/setup/runtime labels to `BIG DOLLAR v5.9.3`, and re-enabled `AutoCheckUpdatesOnStart` for future updates.

## v5.9.2

- **Launcher Stability & Reliability:** Rebuilt on the Potato `5.0.10` launcher core with `SmartBoost`, `FaultRecorder`, calm driver-reset recovery, and NVIDIA `621.xx` driver warning.
- **Controls & Prompts:** Integrated the Potato `5.0.9` `larp.exe` runtime with exact Potato `5.0.10` `controls.ini` defaults, real-motion device switching, and in-vehicle `WheelKeys` prompts.
- **DOLLAR Radio & Branding:** Bundled clean offline `ViceHook.dll` + `spotify_radio.asi` DOLLAR Radio with automatic `MyMusic` folder resolution and updated branding to `v5.9.2`.

## v5.9.1

- **Smart PC Optimization:** Added hardware-aware first-launch and change-settings popup (`OptModal`) in the Obsidian Reserve black-and-gold design. Detects CPU model/cores/threads/clock, GPU model/VRAM/vendor/DXR/mesh shaders/driver, RAM total/free, display resolution/refresh rate, and Laptop vs Desktop form factor with weakest-link bottleneck analysis.
- **Four Dynamic Hardware-Aware Profiles:** Added **OPTIMIZED** (Recommended), **HIGH QUALITY**, **BALANCED PERFORMANCE**, and **SUPER SMOOTH** — dynamically calculated per PC using only verified `catalog.json` / `potato.ini` keys, enforcing GPU compatibility guards (`DLSS`/`Reflex`/`Ray Reconstruction`), preserving unrelated user settings, and creating automatic `config-backups\` restore points with one-click **Restore Previous Settings**.
- **Reliable First-Launch & Recovery Detection:** Triggers reliably via `ContentRendered` on genuinely new installs, first feature use on existing installs, corrupted/missing optimization keys, or meaningful hardware changes — never repeats once completed or dismissed.
- **DOLLAR Radio & Portable Distribution:** Bundled `ViceHook.dll`, `spotify_radio.asi` (**DOLLAR Radio**), `dollar_logo.png`, and full `engines\fast\` runtime (`larp.exe`, `SDL3.dll`, `D3D12Core.dll`, MSVC runtimes, shader packs, `dlss\`, `fsr\`, `xess\`) in the complete portable release package with `mods_folder = mods` enabled by default.
- **Preserved Compatibility:** All existing `v5.9.0` features, Discord integration, GitHub auto-updater, Obsidian Reserve UI, and `potato.ini` compatibility remain intact; `v5.9.0` release remains unchanged on GitHub.

## v5.9.0

- **BIG DOLLAR Branding & Obsidian Reserve UI:** Full Luxury Black & Gold top-bar command header, full-bleed hero showcase with custom Dollar medallion and marble banner, 5-column horizontal performance tier strip, 2-column bento control dashboard, and bottom live telemetry dock.
- **GitHub Releases In-App Auto-Updater:** Added central version management (`version.json`), semantic version comparison (`SemVer`), remote manifest & GitHub Releases API support (`Dollar-official/DOLLAR-Launcher`), live download progress bar with SHA-256 verification, inline changelog viewer, periodic 6-hour background checks, and standalone portable update helper (`BigDollarUpdater.exe`) that preserves `potato.ini`, `controls.ini`, saves, caches, and mods.
- **GitHub Actions CI & Release Pipeline:** Added `.github/workflows/build.yml` and `.github/workflows/release.yml` for automated Windows builds, portable/source packaging, checksum generation, `update-manifest.json` generation, and release publishing on `v*.*.*` tags.
- **Live Hardware Telemetry:** Added real-time CPU %, RAM usage, and NVIDIA NVML GPU %, temperature, clock, and VRAM monitoring in the bottom status dock and System Check page (pauses while gaming).
- **Performance Analytics & Comparison:** Upgraded session logs with 1% low FPS, 0.1% low FPS, average frame time (ms), min/max FPS, side-by-side session comparison, and plain-text diagnostic report generation (`logs\diagnostic-report.txt`).
- **One-Click Presets & Custom Launch Profiles:** Added **Max FPS**, **Card Default**, and **Sharp Visuals** presets plus save/load/delete custom profiles under `sets\profiles\`.
- **Mod Conflict Detection:** Detects duplicate mod files, `.asi` scripts enabled without `ViceHook.dll`, simultaneous `Kerosene.asi` + built-in F10 trainer, and 0-byte corrupted mod files.
- **Config Safety & Restore Points:** Added `potato.ini` validation and one-click snapshot/restore for `potato.ini`, `controls.ini`, `settings.ini`, and `menu_style.ini`.
- **Controller Check & Key Search:** Added live XInput controller status check, DualSense/aim settings shortcut, and instant key binding search.
- **Community & Reliability:** Added configurable Discord invite URL (`https://discord.gg/2erTQEGGS`) and safe `OpenUrl` browser launch fallback for Windows.
- **Upstream Base:** Built on open-source GPL-3.0 upstream compatibility launcher and engine code (v5.0.9 launcher base; see `NOTICE`, `CREDITS.md`, and `engine/POTATO-CHANGES.md`).
