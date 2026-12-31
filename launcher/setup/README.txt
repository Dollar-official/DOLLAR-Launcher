BIG DOLLAR 5.9.3 - Xbox Series compatibility launcher and engine, tuned for graphics cards with 4 GB
Built on Potato 5.0.10 core (by Alyong) | Rebranded & extended by Dollar / Ubaid Bilal

START
  Open BIG DOLLAR.exe, choose a mode and press "Play".
  To go straight into the game, make a shortcut to:  "BIG DOLLAR.exe" --play

MODES
  Ultra Performance   No ray tracing, most fps. GTX series, any VRAM; RX 400 to 5000 series, any VRAM
  Performance         More fps, keeps ray tracing. RTX 2050, or any RTX for more speed; RX 6400 to 6600 series
  Balanced            Good picture and steady fps, ray tracing. RTX 20 to 50 series, 4 to 6 GB; RX 6700 to 9060 series, 8 to 12 GB; Arc series, 6 to 16 GB
  Quality             Better picture, ray tracing. RTX 20 to 50 series, 8 to 10 GB; RX 6000 to 7000 series, 16 GB
  Ultra Quality       Best picture, ray tracing. RTX 30 to 50 series, 12 to 32 GB; RX 7900 to 9070 series, 16 to 24 GB
  "Set everything for me" on the Play page picks the mode for your card and sets everything in it. Undo brings your own settings back.
  Every mode starts from the game's own settings and changes only what the card needs.
  All modes use one engine and the same saves. Each mode remembers its own graphics settings.

SMART BOOST (NEW IN POTATO 5.0.10 CORE)
  Off by default. Turn it on from Play > In your game or System Check.
  While you play, Discord, Spotify, game stores and browsers get lower CPU priority and give idle memory back.
  Windows runs at Best performance while plugged in, and returns to its previous power mode afterwards.
  Open browsers are asked politely to close (never forced).

DRIVER RESET PROTECTION (NEW IN POTATO 5.0.10 CORE)
  - Warns once when an NVIDIA 621.xx driver is detected (players report 617.42 as much more stable).
  - After a 0x887A0005-0x887A0007 driver reset, offers a one-time calmer start without extra frames.
  - Turns on the DRED fault recorder for the next 3 sessions to pinpoint where the card stopped.

CONTROLS & ENGINE (POTATO 5.0.9 / 5.0.10 RUNTIME)
  - Bundles the prebuilt Potato 5.0.9 engine (larp.exe 5.0.9, same engine as 5.0.10) with mouse-arrow prompts,
    in-vehicle WheelKeys, real-motion device switching, and 1.5s minigame delay fixes.
  - controls.ini uses the exact unmodified Potato 5.0.10 defaults.
  - Automatic keyboard/mouse & controller detection is preserved with no forced LARP_CONTROLS / LARP_PROMPTS / LARP_MOUSE_CAMERA overrides.

DOLLAR RADIO
  - Bundled under mods\ (ViceHook.dll + spotify_radio.asi, offline local music mode).
  - BIG DOLLAR automatically resolves my_music_folder to your Windows Music folder if blank.
  - You can toggle Mods ON/OFF at any time from Play > In your game or the Mods tab.

SMART PC OPTIMIZATION
  Detects CPU, GPU/VRAM, RAM, display and Laptop vs Desktop form factor to compute four dynamic
  profiles: OPTIMIZED (Recommended), HIGH QUALITY, BALANCED PERFORMANCE, and SUPER SMOOTH.
  Previous settings are backed up automatically under config-backups\.
  Never modifies controls.ini, menu_style.ini, smart_boost, mods_folder, or audio settings.

IN THE GAME
  F9              Performance panel: off, small, full
  F10             Menu: Resume, Restart game, Quit game, and the graphics settings
  Share+Options   The same menu on a controller

FIRST PERSON
  F7 or V switches it. How wide you see on foot and driving: Settings > Effects > First person, or F10.
  The width is based on Native First Person by 0xAuro (GPL-3.0).

UPDATES & DISCORD
  BIG DOLLAR checks GitHub Releases (Dollar-official/DOLLAR-Launcher) automatically and updates
  in-app via BigDollarUpdater.exe while preserving your settings, saves, caches and mods.
  You can also join the BIG DOLLAR Discord community and change "discord_invite" in potato.ini.

SHADERS
  The game freezes for a moment whenever a shader is missing. On the Shaders page:
  "Prepare shaders"      makes the ones the game really uses, with and without ray tracing.
  "Compile everything"   makes every shader in the game. This takes hours and heats the laptop.
  "BIG DOLLAR.exe" --prepare   does "Prepare shaders" without opening the launcher.

SAVES
  Copied to save-backups at every start (the newest 5 are kept).
  Copies you make with "Back up now" are never removed.

FILES
  potato.ini            BIG DOLLAR's own options (including discord_invite)
  controls.ini          exact Potato 5.0.10 keys
  data                  saves and graphics settings
  sets                  settings you saved, and automatic backups of them
  cache                 shaders and textures (can be made again)
  engines, licences     the engine and its GPL-3.0 licence; keep both if you share BIG DOLLAR
                        what was changed in the engine: POTATO-CHANGES.md in licences
