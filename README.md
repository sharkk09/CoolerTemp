![CoolerTemp](docs/images/banner.png)

# CoolerTemp

A small, open-source replacement for **"JL DGT software"**, the Windows app of the **Jungle Leopard KF420 DGT** CPU cooler and its temperature display.

CoolerTemp shows your CPU or GPU temperature on the cooler's display, without the vendor app.

> Not affiliated with Jungle Leopard or any seller. Use at your own risk.

## Supported coolers

| Cooler | Status |
|---|---|
| **Jungle Leopard KF420 DGT** | ✅ tested |
| TZMRIT KF420 DGT (same cooler, other brand name) | should work, untested |
| Other Jungle Leopard "DGT" coolers that use *JL DGT software*, e.g. KF420E-DGT, KF620-DGT | may work, untested |

The important part is the USB ID of the display: **`1A2C:4184`**. To check yours: Device Manager → the cooler's devices → Properties → Details → *Hardware IDs* shows `VID_1A2C&PID_4184`. If you try another model, please open an issue and say whether it worked.

## Why

The original software works, but:

- it needs administrator rights at every start,
- it checks an update server in China on its own,
- and the cooler itself pretends to be a **USB keyboard** ("Gaming Keyboard") that opens **Win+R** and types a download link a few seconds after every boot or reconnect. Product listings call this "a software installation will open automatically".

![The Run dialog the cooler opens at every boot](docs/images/winr-blocked.png)

CoolerTemp replaces the software, and [`scripts/Block-CoolerKeyboard.ps1`](scripts/Block-CoolerKeyboard.ps1) stops the typing.

![How it works](docs/images/how.png)

## Features

- Shows the **CPU**, the **GPU** or **the hotter of both** on the cooler display
- **Live temperature in the tray icon** (white, orange from 65 °C, red from 80 °C)
- **Smoothing** against flickering digits (sudden rises still show immediately)
- **Overheat warning** as a Windows notification (default 90 °C, at most every 5 minutes)
- Reconnects automatically after unplugging or sleep
- **One file, about 2 MB.** Sensors come from the bundled [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) library; no other monitoring program needed
- Starts with Windows **without a UAC prompt** (scheduled task with highest privileges, no 3-day run limit)
- **No internet access, no telemetry**

## Requirements

- Windows 10 or 11 (64-bit) with .NET Framework 4.7.2 or newer (built into current Windows)
- The **[PawnIO](https://pawnio.eu/)** driver, which LibreHardwareMonitor uses to read CPU sensors. If CPU temperatures work in a current LibreHardwareMonitor, it is already installed.
- A supported cooler (see above)

## Install

1. Download **`CoolerTemp-x.y.z-Setup.exe`** from the [Releases](../../releases) page and run it.
2. Choose what it should do (all on by default):
   - **Start menu entry**
   - **Start with Windows**: no UAC prompt at logon
   - **Stop the cooler's Win+R typing**: blocks the fake keyboard, the display keeps working
   - **Turn off the JL DGT software autostart**: the vendor app stays installed
3. Done. CoolerTemp starts and shows the temperature. Right-click the number in the tray for options.

Setup checks whether the [PawnIO](https://pawnio.eu/) driver is installed and offers its download page if not. Uninstall via *Settings → Apps → CoolerTemp*.

Windows SmartScreen may warn because the files are not signed: *More info → Run anyway*.

![Tray menu](docs/images/tray.png)

<details>
<summary>Without the installer</summary>

1. Download `CoolerTemp.exe` and put it in a permanent place, e.g. `C:\Program Files\CoolerTemp\`. The autostart remembers this path.
2. Turn off the vendor software's autostart:
   ```powershell
   schtasks /Change /TN "JL DGT software StartupTask" /DISABLE
   ```
3. Start `CoolerTemp.exe` and confirm the UAC prompt once. It sets up its autostart by itself.
</details>

### Stop the fake keyboard (Win+R typing)

The installer does this for you. To do it by hand, run in an **administrator** PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\Block-CoolerKeyboard.ps1
```

It blocks only the cooler's fake keyboard entries with a Windows device installation policy, so they stay off after reboots and reconnects. The display keeps working. Undo with `-Undo`. Details in [docs/FAKE-KEYBOARD.md](docs/FAKE-KEYBOARD.md).

## Build it yourself

No Visual Studio needed; the script uses the C# compiler that ships with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

It downloads LibreHardwareMonitor v0.9.6 from its GitHub releases (checked against a SHA-256 hash), packs the needed libraries into the exe, and writes `dist\CoolerTemp.exe`. If [NSIS](https://nsis.sourceforge.io/) is installed, it also builds `dist\CoolerTemp-x.y.z-Setup.exe` from [`installer/CoolerTemp.nsi`](installer/CoolerTemp.nsi).

## How it works

See [docs/PROTOCOL.md](docs/PROTOCOL.md). In short: one HID feature report per second, `07 FF FF 00 <tens> <ones> 00 …`, on the interface with usage page `0xFF01`.

## Licenses

CoolerTemp's own code: [MIT](LICENSE).
Bundled libraries keep their own licenses (MPL-2.0, Apache-2.0, MIT): see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
