# MusicChanger — music replacement for Nine Sols

[Русский](README.md) · **English** · [繁體中文](README.zh-TW.md)

An unofficial mod for [Nine Sols](https://store.steampowered.com/app/1809540/Nine_Sols/) (BepInEx 5) that replaces boss themes and other BGM events with tracks from music packs. Includes the **MusicChanger** plugin, the **PackTool** pack editor and the example pack `ExamplePack`. Actual version: **1.0.3**.

> Built with [DeepSeek V4.1](https://deepseek.com/) and reviewed/fixed by hand.

The mod installs as a regular BepInEx plugin through Gale (or r2modman) and does not modify game files. Music is loaded from packs — folders with `pack.json` and audio files found under `BepInEx\plugins`. The plugin discovers every pack automatically, so third-party packs can simply be dropped into the plugins folder. Packs are installed separately from the plugin; one example is [MGR: Revengeance Boss Music Pack](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MGRBossMusicPack/) (Thunderstore).

The repository contains the source code of the plugin (`MusicReplacer\`) and of the pack editor (`PackTool\`). Ready builds are available in [Releases](https://github.com/GrihaDash78/NineSols-MusicChanger/releases) (the plugin, the self-contained PackTool and the example pack) and on Thunderstore: [MusicChanger](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MusicChanger/) — the plugin and `ExamplePack` (Thunderstore does not include PackTool).

## 📊 At a glance

| Item | Value |
|---|---:|
| Version | **1.0.3** |
| Tracks in `ExamplePack` | **1** |
| BGM events in the `events.txt` reference | **109** |
| Configuration Manager settings | **9** + an Enabled switch and Priority per pack |
| UI languages (settings and PackTool) | **3** (Russian, English, Traditional Chinese) |
| PackTool UI strings | **127** × 3 languages |
| Plugin source files | **11** `.cs` files (~3,540 lines) |
| PackTool source files | **10** `.cs` files (~4,615 lines) |
| Pack format | `format: 1` |
| GitHub archive size v1.0.3 | **≈ 10.1 MB** |
| MusicChanger package size (Thunderstore) | **≈ 2.0 MB** |

## 📑 Features

- **Replace any BGM event** — the plugin intercepts a Wwise event if it is mapped in any enabled pack: boss themes, ending credits, area music, or custom events added by other mods (for example `TPoV_Replacement1`). Event names are case-sensitive.
- **Streaming playback** (`Streaming`, enabled by default) — MP3 is decoded ahead on a background thread, so music starts almost instantly without frame spikes. Disable it to decode the whole track into memory before playback.
- **Smooth fades** (0-5 s) on start, scene exit, death and restart.
- **Per-track tuning in a pack**: `gainDb`, `start` / `end` boundaries, loop mode `whole` / `region` / `once`, `loopStart` / `loopEnd` points and an optional separate vocal layer.
- **Several packs at once** — each pack has an **Enabled** switch and a **Priority** in the "Music Packs" section. If packs map the same event, the higher priority wins; changes apply on the next BGM event without restarting the game.
- **Game volume & pause** — replacement music follows the game's Master and BGM volume sliders and ducks by 10 dB when the pause menu opens, like the game's own music.
- **Localized settings** — Russian, English and Traditional Chinese (detected from the game/system language).
- Supported audio formats: `.mp3` and `.wav`.

## 📥 Installation

### Requirements

- A licensed **Nine Sols** (Windows, Steam).
- **BepInEx 5** — installed as the `BepInEx-BepInExPack` package in Gale / r2modman (the Nine Sols community uses `5.4.2100`).
- **Gale** or **r2modman** (recommended), or a manual BepInEx install.
- **BepInEx Configuration Manager** (optional) — edit settings and packs in game with F1.
- PackTool does **not** need .NET installed: it is distributed in the GitHub release as a single self-contained `PackTool.exe` (single-file, no runtime). The Thunderstore package does not include PackTool; the mod itself does not need .NET.

The mod contains no game executables and does not modify game files.

### Installing via Gale (Thunderstore)

1. Open [MusicChanger](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MusicChanger/) and install the package through Gale / r2modman.
2. Launch the game through Gale.
3. Optionally install any music pack from Thunderstore — for example, [MGR: Revengeance Boss Music Pack](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MGRBossMusicPack/) (it depends on MusicChanger and will pull it in automatically).

### Manual installation (GitHub Releases)

1. Download `GrihaDash78-MusicChanger-1.0.3.zip` from [Releases](https://github.com/GrihaDash78/NineSols-MusicChanger/releases).
2. Close the game and extract the `GrihaDash78-MusicChanger` folder from the archive into `BepInEx\plugins\`. In a Gale profile this is `%APPDATA%\com.kesomannen.gale\nine-sols\profiles\<profile>\BepInEx\plugins\`. You should end up with `BepInEx\plugins\GrihaDash78-MusicChanger\NineSolsMusicReplacer.dll`.
3. Launch the game.

Separate music packs are not included in the GitHub release — install them from Thunderstore or build your own (see below).

### Custom packs and PackTool

A pack is a folder with `pack.json` and `.mp3` / `.wav` audio files placed in any subfolder of `BepInEx\plugins` (the plugin finds `pack.json` recursively). Keep the audio files **next to `pack.json`** (no `audio\` subfolder): Gale and r2modman flatten unknown folders inside the plugins folder, so a pack whose audio lives in a subfolder may not find its files after installation through a mod manager. `ExamplePack` is already included as a minimal working example.

1. Run `PackTool\PackTool.exe` from the mod folder of the GitHub release (or the standalone `PackTool-1.0.3-win-x64.exe`), or pass a pack folder/file as the first argument.
2. Click **Open folder...** and pick `BepInEx\plugins` (or any folder with packs) — the editor finds every `pack.json`.
3. Select a pack and an entry, then edit the event, title, audio file, gain, boundaries and loop. Insert buttons take the current preview position; the waveform can be zoomed with the mouse wheel and dragged to seek.
4. Check how it sounds with **Play**, **Stop** and **Loop test**, then press **Save** — `pack.json` is written next to the audio files. When you add an entry or choose another audio file, PackTool copies the file into the pack folder next to `pack.json` and writes just its file name.

The event reference is `ExamplePack\events.txt`: 12 main events (bosses and credits) with descriptions plus 97 other BGM events of the game. PackTool also accepts any other event name typed manually.

Minimal `pack.json`:

```json
{
  "format": 1,
  "id": "MyPack",
  "name": "My Music Pack",
  "version": "1.0.0",
  "tracks": [
    {
      "event": "BGM_A2_S5_SpearHorse",
      "title": "My Track",
      "instrumental": "track.mp3",
      "vocals": "",
      "gainDb": -6.0,
      "start": 0.0,
      "end": 0.0,
      "loop": "region",
      "loopStart": 12.5,
      "loopEnd": 95.0
    }
  ]
}
```

- `event` — Wwise event name;
- `instrumental` / `vocals` — file names (or paths relative to the folder containing `pack.json`) of `.mp3` / `.wav` files; keep the files next to `pack.json`;
- `gainDb` — volume offset in dB;
- `start` / `end` — segment boundaries in seconds (`end = 0` means the end of the file);
- `loop` — `whole` (loop `start`..`end`), `region` (loop `loopStart`..`loopEnd`) or `once` (play the segment once);
- `vocals` — optional separate vocal track (toggled by the "Vocal Layer" setting).

## ⚙️ Settings

Settings are stored in `BepInEx\config\NineSolsMusicReplacer.cfg` and can be edited in game with **BepInEx Configuration Manager** (F1). Categories and options are localized; advanced options are visible when advanced settings are enabled in Configuration Manager.

| Category | Setting | Default | Description |
|---|---|---|---|
| General | Enabled | Enabled | Master switch for music replacement. When disabled, the original game music plays. |
| General | Streaming | Enabled | Decode MP3 on demand on a background thread (music starts almost immediately, less memory). Disabled — the whole track is decoded into memory first. |
| General | Volume | 0.8 | Volume of replacement tracks (0..1). |
| General | Fade In Seconds | 0.4 | Fade-in duration when a replacement starts. |
| General | Fade Out Seconds | 1.5 | Fade-out duration when a replacement stops. |
| General (advanced) | Vocal Layer | Enabled | Play the separate vocal track if the pack provides one; applies immediately. |
| Music Packs | Enable music pack '<name>' | Enabled | Per-pack switch; applies from the next BGM event. |
| Music Packs | Priority of pack '<name>' | 0 for `ExamplePack`, 1 for other packs | Higher wins when packs map the same event; on equal priority the pack listed lower wins. |
| Debug (advanced) | Follow Game Volume | Enabled | Scale replacement music by the game's Master and BGM sliders. |
| Debug (advanced) | Pause With Game | Enabled | Lower replacement music by 10 dB while the pause menu is open. |
| Debug (advanced) | Observer Log | Enabled | Log BGM-related audio events to the BepInEx log (useful to find event names). |

Mod lines in `BepInEx\LogOutput.log` come from the `MusicChanger` source (`[Info   :MusicChanger]`); observer diagnostics are marked with `[Obs]`. PackTool settings are stored separately in `%APPDATA%\NineSolsPackTool\settings.json`.

## 🗑 Uninstallation

1. Close the game.
2. Remove the MusicChanger package in Gale / r2modman (and any packs you installed). For a manual install, delete the `BepInEx\plugins\GrihaDash78-MusicChanger` folder (and the pack folders if you installed them separately).
3. Optionally delete `BepInEx\config\NineSolsMusicReplacer.cfg` and the `%APPDATA%\NineSolsPackTool` folder.

Saves and game settings are not affected.

## ⚠️ Important

- Close the game before installing, removing or editing packs.
- The mod does not modify game files; game updates will not break it.
- New, changed or deleted `pack.json` and audio files are picked up on the next game launch. The Enabled and Priority switches apply on the fly from the next BGM event.
- Keep pack audio files next to `pack.json`: Gale / r2modman flatten unknown folders under `BepInEx\plugins`, so subfolders such as `audio\` are not preserved after a mod manager install.
- A track that is already playing is not interrupted by pack setting changes and finishes until the next event.
- Track loudness varies a lot: tune `gainDb` for your own packs with PackTool.
- Game audio is Wwise; events from third-party banks (for example custom events of other mods) are intercepted only if the event name is explicitly listed in a pack.
- The MIT license covers only the plugin and PackTool code and does not extend to music or third-party materials.

## 📝 Changes in 1.0.3

- music packs now keep audio files next to `pack.json` (flat layout, no `audio\` subfolder): Gale / r2modman flatten unknown folders inside plugins, so packs installed through a mod manager find their files;
- PackTool copies added or replaced audio files into the pack folder next to `pack.json` and writes just the file name; hints and replace dialogs updated;
- the plugin also finds a track by file name in the pack folder when an older pack still references `audio\track.mp3`, and treats a flattened bundled `ExamplePack` in the plugin folder as bundled (priority 0);
- the Thunderstore package no longer includes PackTool or `LICENSE`: the pack editor ships with the GitHub release (`PackTool-1.0.3-win-x64.exe` and `PackTool\PackTool.exe` in the release archive, self-contained single file, no .NET runtime needed);
- `ExamplePack`, READMEs and changelogs updated for the flat layout.

## 📝 Changes in 1.0.0

- first public release: MusicChanger 1.0.0 plugin and PackTool 1.0.0;
- replacing any BGM event mapped in packs; streaming mode with background MP3 decoding and classic full-decode mode;
- smooth fade-in/out on start, scene exit, death and restart; pause ducking; following game volume; vocal layer;
- packs with Enabled switch and Priority in the "Music Packs" section, applied on the fly;
- localized settings (Russian, English, Traditional Chinese); boolean settings use Enabled / Disabled buttons;
- PackTool: pack editor with waveform, zoom, preview, loop test, gain slider and loudness hint (LUFS); UI in three languages;
- `ExamplePack`: royalty-free track "Storm over the Sky" (loop `region` 14.118..74.714 s, `gainDb -4.0`), `events.txt` reference expanded to 109 events;
- MIT-licensed code and a music rights disclaimer;
- README in Russian, English and Traditional Chinese.

## 🐛 Known issues

- Only `.mp3` and `.wav` are supported; other formats are skipped with a warning in the log.
- Adding, editing or removing packs and audio files requires a game restart.
- The vocal layer is a groundwork feature: `ExamplePack` has no separate vocal track, the full mix plays.
- PackTool is a Windows (WinForms) app; in the GitHub release it is a self-contained single file and needs no installed .NET.

## 📦 Archive contents

GitHub Releases, `GrihaDash78-MusicChanger-1.0.3.zip`:

```text
GrihaDash78-MusicChanger\           mod folder (extract into BepInEx\plugins\)
  NineSolsMusicReplacer.dll         MusicChanger 1.0.3 plugin
  NAudio.dll                        NAudio 1.9.0 audio library
  NLayer.dll                        NLayer 3.1.1 MP3 decoder
  ExamplePack\                      bundled example pack (priority 0)
    pack.json
    events.txt                      reference of 109 BGM events
    shtorm-nad-podnebesnoy-4-cd4c02_trimmed.mp3
  PackTool\PackTool.exe             pack editor, self-contained single-file (no .NET, 23.6 MB)
  manifest.json, icon.png, README.md, README.en.md, README.zh-TW.md, CHANGELOG.md, LICENSE
```

`PackTool-1.0.3-win-x64.exe` is attached to the release separately — the same pack editor for those who only need PackTool.

Thunderstore package:

```text
GrihaDash78-MusicChanger-1.0.3.zip        ≈ 2.1 MB
  manifest.json, icon.png, README.md, CHANGELOG.md
  NineSolsMusicReplacer.dll, NAudio.dll, NLayer.dll
  ExamplePack\                            pack.json, events.txt, *.mp3 (flat, next to pack.json)
```

The Thunderstore package does not include PackTool or `LICENSE`; mod managers flatten `ExamplePack` into the plugin folder, and the plugin still finds its `pack.json` and audio files there.

### Repository layout

```text
MusicReplacer\                      plugin source (C#, netstandard2.1, BepInEx 5)
PackTool\                           pack editor source (C#, WinForms, .NET 9)
LICENSE                             MIT license (code only)
README.md                           documentation (Russian)
README.en.md                        documentation (English)
README.zh-TW.md                     documentation (Traditional Chinese)
```

Building from source (requires .NET SDK 9 and the game folder for `Assembly-CSharp.dll` and `Newtonsoft.Json.dll`):

```powershell
dotnet build MusicReplacer\NineSolsMusicReplacer.csproj -c Release -p:NineSolsPath="G:\SteamLibrary\steamapps\common\Nine Sols"
dotnet build PackTool\PackTool.csproj -c Release
```

Audio files (`*.mp3`, `*.ogg`, `*.wav`) are not committed to the repository — they are shipped only in release archives and on Thunderstore.

## 🙏 Credits

- **Red Candle Games** — Nine Sols.
- **BepInEx** and **Harmony** — plugin loader and patching.
- **NAudio** and **NLayer** — MP3 and WAV decoding.
- **BepInEx Configuration Manager** — in-game settings.
- **Zvukogram.com / Suno** — royalty-free track "Storm over the Sky" for `ExamplePack`.
- **Gale** and **r2modman** — mod managers.
- [DeepSeek V4.1](https://deepseek.com/) — development assistance for the plugin and PackTool.

## 📄 Disclaimer

This is an unofficial fan-made mod. It is not affiliated with or endorsed by Red Candle Games. Nine Sols and all related assets are © Red Candle Games; all rights to music and other third-party materials distributed in separate packs belong to their respective owners. The source code of the plugin and PackTool is licensed under the MIT License (see `LICENSE`); the license does not extend to music or other third-party materials. The mod contains no Nine Sols executables and does not modify them. Use at your own risk.
