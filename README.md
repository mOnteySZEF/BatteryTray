<div align="center">

<img src="docs/logo.png" width="96" alt="BatteryTray logo">

# BatteryTray

**Battery levels of your wireless mouse, keyboard, headset and controller, right on the Windows taskbar.**

[![Latest release](https://img.shields.io/github/v/release/mOnteySZEF/BatteryTray?style=flat-square&color=2ea44f)](https://github.com/mOnteySZEF/BatteryTray/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/mOnteySZEF/BatteryTray/total?style=flat-square)](https://github.com/mOnteySZEF/BatteryTray/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/mOnteySZEF/BatteryTray/build.yml?branch=main&style=flat-square)](https://github.com/mOnteySZEF/BatteryTray/actions)
[![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=flat-square&logo=windows&logoColor=white)](#installation)
[![License: MIT](https://img.shields.io/github/license/mOnteySZEF/BatteryTray?style=flat-square)](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/widget-dark.png">
  <img src="docs/widget-light.png" width="440" alt="BatteryTray widget on the Windows 11 taskbar: headset 64%, mouse 47%, keyboard 21% charging, controller 12%">
</picture>

[**Download**](https://github.com/mOnteySZEF/BatteryTray/releases/latest) · [Supported devices](#supported-devices) · [FAQ](#faq) · [Report a device](https://github.com/mOnteySZEF/BatteryTray/issues/new/choose)

</div>

---

## Why BatteryTray?

Vendor apps hide battery levels a few clicks deep, and every brand has its own app. BatteryTray puts all of them in one place you already look at: the taskbar.

- **Native look.** A compact widget next to the clock, with line icons that match Windows 11. Light and dark taskbars are both supported.
- **All brands together.** Logitech, SteelSeries, Razer, HyperX, Corsair, Sony, Xbox and any Bluetooth device Windows knows the battery of.
- **No vendor software needed.** It talks to the devices directly, and G HUB, GG or Synapse can keep running if you use them.
- **Tiny and quiet.** A single ~125 KB exe with no installer, no drivers and no services. It uses about 35 MB of RAM and polls every 30 seconds.
- **Helpful when it matters.** A lightning bolt shows charging, the number turns red at 15%, and a notification pops up before the battery runs out.
- **English and Polish UI** that follows the Windows display language.

## Installation

1. Download **`BatteryTray.exe`** from the [latest release](https://github.com/mOnteySZEF/BatteryTray/releases/latest).
2. Move it to a permanent folder, for example `C:\Tools\BatteryTray\`.
3. Run it.

The widget appears to the left of the system tray, and BatteryTray adds itself to *Settings → Apps → Startup*.

> [!NOTE]
> The exe is not code-signed, so Microsoft Defender SmartScreen may warn on the first run. Click **More info → Run anyway**. The source is in this repository and every release is built by [GitHub Actions](https://github.com/mOnteySZEF/BatteryTray/actions).

**Requirements:** Windows 10 or 11. It uses .NET Framework 4.8, which ships with Windows, so there is nothing else to install.

## Using it

| You see | Meaning |
|---|---|
| 🎧 &nbsp;🖱️ &nbsp;⌨️ &nbsp;🎮 | headset, mouse, keyboard, controller; a battery outline means any other device |
| `64` | battery level in % |
| ⚡ after the number | charging |
| red number | 15% or less |
| dimmed item | the device is asleep, switched off or disconnected; the last known level stays visible |

- **Hover** an item to see the device name, its exact state and when it was last read.
- **Click** the widget to open the menu.

| Menu item | What it does |
|---|---|
| Refresh now | reads all devices immediately |
| Show on taskbar | hides or shows individual devices |
| Display | switches between the **taskbar widget** and **separate tray icons** (one 16 px icon per device) |
| Start with Windows | turns autostart on or off |
| Open log folder | opens `%LOCALAPPDATA%\BatteryTray` |

<details>
<summary>Tray icons mode</summary>

<br>

In *Display → Separate tray icons*, every device gets its own icon in the notification area. The glyph is coloured by level: green, amber at 35% and below, red at 15% and below, blue while charging.

<img src="docs/icons.png" width="540" alt="Tray icon variants">

</details>

## Supported devices

✅ tested on real hardware · 🧪 implemented from protocol documentation, waiting for a user report

| Brand | Devices | Connection | Status |
|---|---|---|:---:|
| **Logitech** | Any HID++ 2.0 mouse, keyboard or headset: G PRO / PRO X SUPERLIGHT, G502 X, G305, G703, G903, MX Master, MX Anywhere, MX Keys, G915, POP, G733, G535 … | Lightspeed, Unifying and Bolt receivers, USB cable, Bluetooth | ✅ PRO X SUPERLIGHT 2<br>🧪 others |
| **Logitech / Astro** | PRO X 2 LIGHTSPEED, PRO X 3 LIGHTSPEED, G522, ASTRO A20 X, ASTRO A50 (Gen 4 and 5) | dongle / base station | 🧪 |
| **SteelSeries** | Arctis Nova 7 / 7X / 7P (all revisions) | 2.4 GHz dongle | ✅ Arctis Nova 7 |
| **SteelSeries** | Arctis Nova 5 / 5X, Nova 3P / 3X Wireless, Nova Pro Wireless, Nova Pro Omni, Arctis 7+ / 7P+ / 7X+, Arctis 1 / 7 / 7X / 7P / 9 / Pro, Arctis GameBuds | dongle / base station | 🧪 |
| **Razer** | Wireless mice: Viper, DeathAdder, Basilisk, Naga, Cobra, Orochi, Lancehead, Mamba, Atheris, Pro Click … (~50 models)<br>Wireless keyboards: BlackWidow V3/V4 HyperSpeed, DeathStalker V2 Pro, Joro | HyperSpeed dongle, USB cable | 🧪 |
| **HyperX** | Cloud Flight, Cloud Alpha Wireless, Cloud Alpha 2 Wireless, Cloud II Wireless | dongle | 🧪 |
| **Corsair** | VOID family, VOID Wireless V2, HS80 MAX, Virtuoso XT / SE / MAX | dongle | 🧪 |
| **Sony** | DualSense, DualSense Edge, DualShock 4 | USB, Bluetooth | 🧪 |
| **Microsoft** | Xbox controllers (and anything else on XInput; reports 4 steps only) | Xbox Wireless, Bluetooth | 🧪 |
| **Any brand** | Bluetooth headphones, earbuds, mice and keyboards whose battery appears in *Settings → Bluetooth & devices* | Bluetooth | 🧪 |
| **Others** | FIFINE HT6, MCHOSE X9, Lenovo Wireless VoIP headset | dongle | 🧪 |

**Your device works, or it's missing?** Please [open a device report](https://github.com/mOnteySZEF/BatteryTray/issues/new/choose). It takes a minute and is the fastest way to move a device from 🧪 to ✅.

## FAQ

<details>
<summary><b>My device does not show up.</b></summary>

<br>

A device appears after its battery has been read successfully once, so wake it up first: move the mouse or switch the headset on. If it still doesn't appear, run

```powershell
BatteryTray.exe --diag
```

and attach `%LOCALAPPDATA%\BatteryTray\diag.txt` to a [device report](https://github.com/mOnteySZEF/BatteryTray/issues/new/choose). The file lists the HID devices that were found and every request and response sent to them.
</details>

<details>
<summary><b>The widget covers my taskbar buttons.</b></summary>

<br>

The widget sits just left of the notification area. On Windows 10, BatteryTray shrinks the task-button area to make room. On Windows 11 with left-aligned, very full taskbars there may not be enough space. In that case hide a device in *Show on taskbar*, or switch to *Display → Separate tray icons*.
</details>

<details>
<summary><b>Does it conflict with G HUB, SteelSeries GG, Synapse or iCUE?</b></summary>

<br>

It shouldn't. BatteryTray only sends read-only battery queries (the same ones those apps send) and opens devices in shared mode; on Logitech HID++ it uses its own software id so replies don't get mixed up. If you do notice a conflict, please [report it](https://github.com/mOnteySZEF/BatteryTray/issues/new/choose).
</details>

<details>
<summary><b>Where are the settings? How do I uninstall?</b></summary>

<br>

Settings are in `HKCU\Software\BatteryTray` and the log is in `%LOCALAPPDATA%\BatteryTray`. To uninstall, untick *Start with Windows*, choose *Exit*, and delete the exe.
</details>

## Building from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) 6 or newer. The app targets .NET Framework 4.8, so the output runs on any Windows 10/11 machine without extra runtimes.

```powershell
git clone https://github.com/mOnteySZEF/BatteryTray.git
cd BatteryTray
dotnet build src\BatteryTray.csproj -c Release   # -> src\bin\Release\BatteryTray.exe
```

`build.ps1` builds the exe, copies it next to the script and restarts the running copy.

| Switch | Purpose |
|---|---|
| `--diag` | writes a full protocol trace to `%LOCALAPPDATA%\BatteryTray\diag.txt` |
| `--preview-widget out.png [scale] [light]` | renders the widget on a mock taskbar |
| `--preview out.png` | renders every tray-icon variant |

### Project layout

```
src/
├── Providers/        one file per device family (Logitech, Headsets, Razer, Gamepads, Bluetooth)
├── Hid.cs            raw HID access (SetupAPI + hid.dll, overlapped I/O)
├── Poller.cs         runs all providers, merges duplicates
├── TaskbarWidget.cs  the widget embedded in the taskbar
├── IconRenderer.cs   tray-icon mode
└── TrayApp.cs        app shell: menu, settings, notifications
```

To add a device with a simple request/response protocol, add an entry to the table in `src/Providers/Headsets.cs`. Pull requests are welcome; please include a `--diag` trace from the real device.

## Credits

BatteryTray is an independent implementation. Its protocol details were learned from these open-source projects:

- [HeadsetControl](https://github.com/Sapd/HeadsetControl): headset protocols (SteelSeries, HyperX, Corsair, Logitech, Astro and more)
- [OpenRazer](https://github.com/openrazer/openrazer) and [razer-battery-report](https://github.com/xzeldon/razer-battery-report): Razer report format and device tables
- [Solaar](https://github.com/pwr-Solaar/Solaar): Logitech HID++
- Linux `hid-playstation` driver: DualSense / DualShock 4 report layout

## License

[MIT](LICENSE) © mOntey

---

<details>
<summary>🇵🇱 <b>Po polsku</b></summary>

<br>

**BatteryTray** pokazuje na pasku zadań Windows poziom baterii bezprzewodowej myszy, klawiatury, słuchawek i kontrolera. Wygląda jak natywny widżet obok zegara: ikonka urządzenia i liczba %.

1. Pobierz **`BatteryTray.exe`** z [najnowszego wydania](https://github.com/mOnteySZEF/BatteryTray/releases/latest).
2. Przenieś plik do stałego folderu i uruchom go.

Program sam dodaje się do autostartu. Kliknięcie widżetu otwiera menu, w którym można:
- odświeżyć odczyt,
- ukryć wybrane urządzenia,
- przełączyć wygląd na osobne ikony w zasobniku,
- wyłączyć autostart.

Błyskawica przy liczbie oznacza ładowanie. Czerwona liczba oznacza 15% lub mniej, a wyszarzona, że urządzenie śpi albo jest wyłączone.

Jeśli Twoje urządzenie nie działa, uruchom `BatteryTray.exe --diag` i dołącz plik `%LOCALAPPDATA%\BatteryTray\diag.txt` do [zgłoszenia](https://github.com/mOnteySZEF/BatteryTray/issues/new/choose).
</details>
