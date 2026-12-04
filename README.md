<p align="center">
  <img src="Assets/logo.png" alt="Soundpad Logo" width="110" />
</p>

<h1 align="center">Soundpad</h1>

<p align="center">
  A lightweight, low-RAM, native Windows soundboard for playing sound effects and voice clips over Discord — built with <strong>.NET 10 WPF</strong> and <strong>NAudio (WASAPI)</strong>.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-5865F2?style=flat-square" alt="Windows 10/11" />
  <img src="https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square" alt=".NET 10 WPF" />
  <img src="https://img.shields.io/badge/License-MIT-23A55A?style=flat-square" alt="MIT License" />
  <img src="https://img.shields.io/badge/Languages-EN%20%7C%20TR-383A40?style=flat-square" alt="English and Turkish" />
</p>

---

## Features

- **Ultra-Lightweight & Low RAM:** Native Windows WPF app (~30–45 MB active, trimmed further in the system tray). Audio clips stream from disk and are disposed immediately after playback — never hoarded in RAM.
- **Dual WASAPI Output:** Sends clips simultaneously to your virtual Discord cable **and** your local headphones (Monitor), including full multi-channel (`7.1` / `96 kHz` `WaveFormatExtensible`) headset support (e.g., SteelSeries Sonar).
- **Built-In Microphone Mixer:** Mixes your real microphone with sound effects directly into the virtual output — your friends hear both clearly, while your local monitor plays **only** sound effects (zero self-echo). Includes a live mic level meter.
- **In-Game Global Hotkeys:** Trigger clips or hit **Stop All** (`Ctrl + Shift + Space` by default) from any game or app, even when minimized to the system tray.
- **Drag & Drop + Folder Import:** Drop `.mp3`, `.wav`, `.ogg`, `.flac`, `.m4a`, `.aac`, `.wma`, or `.aiff` files — or entire folders (folder names automatically become categories).
- **Per-Clip Controls:** Individual volume sliders (0–200%), categories, search, overlap mode, and instant rename/edit.
- **Bilingual UI:** Defaults to **English (`EN`)** with one-click live switching to **Turkish (`TR`)**.

---

## Quick Start (Discord Setup)

### 1. Install VB-Audio Virtual Cable (Free)
Download and install [VB-Audio Virtual Cable](https://vb-audio.com/Cable/) (extract the zip, right-click `VBCABLE_Setup_x64.exe` → **Run as administrator** → **Install Driver**).

> **Note:** After installing VB-Cable, Windows may switch your default playback device to `CABLE Input`. If your PC goes quiet, switch your Windows speaker output back to your headphones from the taskbar volume menu.

### 2. Run Soundpad
- **From source:**
  ```powershell
  git clone https://github.com/yemreekinci/soundpad.git
  cd soundpad
  dotnet run -c Release
  ```
- **Build a single `.exe` (~1.7 MB):**
  ```powershell
  dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\publish
  ```
  *(Requires [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) on Windows. To bundle the runtime so it runs on any PC without .NET installed, change `--self-contained false` to `--self-contained true`.)*

### 3. Configure Audio Routing
In **Soundpad**:
1. **Discord / Virtual Output:** Select `CABLE Input (VB-Audio Virtual Cable)` *(on localized Windows this may appear as `Speakers / Hoparlör (VB-Audio Virtual Cable)` — avoid the `16 Ch` endpoint)*.
2. **Headphones (Monitor):** Check the box and select your headset/speakers.
3. **Mix Mic to Discord:** Check the box, select your real microphone, and speak — verify the green **Mic Level** bar moves.

In **Discord**:
1. Go to **Settings → Voice & Video → Input Device** and choose **`CABLE Output (VB-Audio Virtual Cable)`**.
2. Keep **Output Device** set to your normal headphones.
3. Disable **Noise Suppression (Krisp)** (or set it to **Standard**) so Discord doesn't suppress music or sound effects.

---

## Requirements

- Windows 10 / 11 (64-bit)
- [.NET 10.0 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) (to build from source) or .NET 10 Desktop Runtime (for framework-dependent `.exe`)
- [VB-Audio Virtual Cable](https://vb-audio.com/Cable/) (or another virtual audio loopback device)

## Tech Stack

- **C# / .NET 10 WPF** (native Windows UI + System Tray via `NotifyIcon`)
- **NAudio 3.3.0** (`WASAPI` low-latency audio engine, `MixingSampleProvider`, `WdlResamplingSampleProvider`)
- **NAudio.Vorbis 3.0.0** (`.ogg` decoding)
- **Win32 API (`user32.dll` / `kernel32.dll`)** for global hotkeys and working-set memory trimming

## Configuration Location

Settings and sound lists are automatically saved to:
```text
%AppData%\Soundpad\config.json
```

## License

This project is licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.
