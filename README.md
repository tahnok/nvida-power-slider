# NVIDIA Power Slider

A tiny Windows 11 tray app for setting the power limit of your NVIDIA GPU
(e.g. an RTX 3080) with a slider. No MSI Afterburner, no command line —
just drag the slider.

## Features

- **Slider** for the GPU power limit, bounded by the limits your card actually
  supports (read from the driver), with live power-draw readout.
- **Tray mode** — closing the window hides it to the system tray; right-click
  the tray icon to open, reset to default, or exit.
- **Start at boot** — one checkbox creates an elevated Task Scheduler logon
  task, so the app starts in the tray at logon without a UAC prompt.
- **Re-apply at startup** — the power limit resets when Windows reboots, so
  the app can re-apply your saved limit automatically when it starts.

## Download

Grab `NvidiaPowerSlider.exe` from the latest
[release](../../releases), or download the build artifact from the latest
[Actions run](../../actions). It's a self-contained single file — no .NET
install required.

## Requirements

- Windows 10/11, 64-bit
- An NVIDIA GPU with a current driver (the app uses `nvml.dll`, which ships
  with the driver — the same mechanism `nvidia-smi -pl` uses)
- Administrator rights (the driver requires elevation to change the power
  limit; the app requests it via UAC on launch)

## Usage

1. Run `NvidiaPowerSlider.exe` and accept the UAC prompt.
2. Drag the slider — the limit is applied automatically a moment after you
   release it, and saved.
3. Check **Start with Windows** to create the logon task. The app will start
   hidden in the tray and (if **Re-apply saved limit at startup** is checked)
   restore your limit after every reboot.

Note: the power limit set this way is not persistent across reboots by
itself — that's why the start-at-boot + re-apply combination exists.

## Building from source

```powershell
dotnet publish NvidiaPowerSlider/NvidiaPowerSlider.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

The GitHub Actions workflow in `.github/workflows/build.yml` does the same on
every push and uploads the binary as an artifact. Pushing a tag like `v1.0.0`
creates a GitHub release with the binary attached.

## How it works

The app P/Invokes the NVIDIA Management Library (NVML) directly:
`nvmlDeviceGetPowerManagementLimitConstraints` for the slider range and
`nvmlDeviceSetPowerManagementLimit` to apply your chosen limit (in watts).
Settings are stored in `%APPDATA%\NvidiaPowerSlider\settings.json`.
