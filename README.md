# BatteryTray

Battery level of your wireless mouse, keyboard, headset and game controller as small icons on the Windows taskbar. One icon per device, with the percentage and a glyph that says which device it is.

![Tray icons](docs/icons.png)

- **One tiny exe** (about 100 KB): no installer, no drivers, no background services, nothing to configure.
- **Starts with Windows** (it can be switched off in the menu).
- Doesn't need vendor software. It reads the devices directly and can run next to apps like Logitech G HUB or SteelSeries GG.
- English and Polish UI (it follows the Windows display language).

## What the icons mean

| | |
|---|---|
| Glyph | mouse, keyboard, headset, controller, or a battery for any other device |
| Number | battery % |
| Green / amber / red | above 35% / 16–35% / 15% or less |
| Blue | charging |
| Faded | device asleep, switched off or disconnected; the last known value is shown, and the tooltip says when it was read |

A notification pops up when a device drops to 15%. Hover an icon for details. Right-click it for the menu, where you can refresh, hide individual devices, switch autostart and open the log folder.

## Supported devices

| Family | How | Status |
|---|---|---|
| **Logitech** mice, keyboards and headsets that speak HID++ 2.0: Lightspeed, Unifying and Bolt receivers, USB cable, Bluetooth. This covers G Pro / Superlight, G502 X, G305, MX Master, MX Keys, G915, G733, G535 and more | battery feature discovery (`0x1004`, `0x1000`, `0x1001`, `0x1F20`) | **tested**: PRO X SUPERLIGHT 2 (Lightspeed) |
| **Logitech** PRO X 2 / X 3 LIGHTSPEED, G522, ASTRO A20 X, ASTRO A50 | Centurion / Astro protocols | untested |
| **SteelSeries** Arctis Nova 7 / 7X / 7P (all revisions) | vendor HID | **tested**: Arctis Nova 7 |
| **SteelSeries** Arctis Nova 5 / 5X, Nova 3P / 3X Wireless, Nova Pro Wireless, Nova Pro Omni, Arctis 7+ / 7P+ / 7X+, Arctis 1 / 7 / 7X / 7P / 9 / Pro, Arctis GameBuds | vendor HID | untested |
| **HyperX** Cloud Flight, Cloud Alpha Wireless, Cloud Alpha 2 Wireless, Cloud II Wireless | vendor HID | untested |
| **Corsair** VOID family, VOID Wireless V2, HS80 MAX, Virtuoso XT / SE / MAX | vendor HID | untested |
| **Razer** wireless mice (Viper, DeathAdder, Basilisk, Naga, Cobra, Orochi, Pro Click, …) and keyboards (BlackWidow V3/V4 HyperSpeed, DeathStalker V2 Pro, Joro) | Razer feature reports | untested |
| **Sony** DualSense, DualSense Edge, DualShock 4 (USB and Bluetooth) | input report | untested |
| **Xbox** controllers (and anything else on XInput) | XInput, 4 steps only | untested |
| **Any Bluetooth device** that shows its battery in *Settings → Bluetooth & devices* (headphones, earbuds, mice, keyboards…) | Windows device property | untested |
| FIFINE HT6, MCHOSE X9, Lenovo Wireless VoIP headset | vendor HID | untested |

"Untested" means the protocol was implemented from the sources listed under [Credits](#credits) but nobody has tried it with this app yet. If your device works, please say so in an issue so the table can be updated. If it doesn't, see [Troubleshooting](#troubleshooting).

## Install

1. Download `BatteryTray.exe` from [Releases](https://github.com/mOnteySZEF/BatteryTray/releases).
2. Put it somewhere permanent (e.g. `C:\Tools\BatteryTray\`) and run it.

That's it. It adds itself to *Settings → Apps → Startup* under the name `BatteryTray`. The exe isn't code-signed, so SmartScreen may warn the first time; choose *More info → Run anyway*.

Requirements: Windows 10 or 11 (it uses the .NET Framework 4.8 that comes with Windows).

To uninstall, untick *Start with Windows* in the menu, choose *Exit*, and delete the exe. Settings live in `HKCU\Software\BatteryTray` and the log in `%LOCALAPPDATA%\BatteryTray`.

## Troubleshooting

- **A device doesn't show up.** Its icon appears only after the first successful reading, so wake the device up (move the mouse, switch the headset on).
- **Icons are hidden under "^".** Windows 11 hides new tray icons. BatteryTray pins its icons once at first start; if you hid them afterwards, drag them back or use *Settings → Personalization → Taskbar → Other system tray icons*.
- **Diagnostics.** Run `BatteryTray.exe --diag`. It writes a full trace of what was found and every request/response to `%LOCALAPPDATA%\BatteryTray\diag.txt`. Attach that file when opening an issue.

## Build from source

You need the [.NET SDK](https://dotnet.microsoft.com/download) (any version 6 or newer). The app itself targets .NET Framework 4.8, so the result runs without installing anything.

```powershell
dotnet build src\BatteryTray.csproj -c Release
# or: .\build.ps1  (builds, copies BatteryTray.exe next to the script, restarts it if it was running)
```

Other switches: `--preview out.png` renders a sheet of all icon variants.

### Adding a device

Each family lives in `src/Providers/`. A provider gets the list of HID collections and returns readings. For a simple request/response headset, adding one entry to the table in `Providers/Headsets.cs` is usually enough.

## Credits

The protocol details come from these open-source projects. BatteryTray reimplements them independently; no code was copied.

- [HeadsetControl](https://github.com/Sapd/HeadsetControl): headset protocols (SteelSeries, HyperX, Corsair, Logitech, Astro and others)
- [OpenRazer](https://github.com/openrazer/openrazer) and [razer-battery-report](https://github.com/xzeldon/razer-battery-report): Razer report format, transaction ids and product ids
- [Solaar](https://github.com/pwr-Solaar/Solaar): Logitech HID++
- Linux `hid-playstation` driver: DualSense / DualShock 4 report layout

## License

[MIT](LICENSE)

---

## Po polsku

BatteryTray pokazuje na pasku zadań poziom baterii bezprzewodowych myszy, klawiatur, słuchawek i kontrolerów. Każde urządzenie ma osobną ikonkę z % i obrazkiem (mysz, klawiatura, słuchawki, kontroler). Wystarczy pobrać `BatteryTray.exe` z [Releases](https://github.com/mOnteySZEF/BatteryTray/releases) i uruchomić. Program sam dodaje się do autostartu, a wyłączyć to można w menu pod prawym przyciskiem.

Lista obsługiwanych urządzeń jest w tabeli powyżej. Jeśli coś nie działa, uruchom `BatteryTray.exe --diag` i dołącz plik `%LOCALAPPDATA%\BatteryTray\diag.txt` do zgłoszenia (issue).
