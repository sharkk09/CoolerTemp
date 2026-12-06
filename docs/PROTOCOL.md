# Display protocol

Worked out from the vendor software ("JL DGT software", `DeviceDriver.exe`, V1.0.1.1) and confirmed on a Jungle Leopard KF420 DGT.

## USB device

USB ID `1A2C:4184`, a composite device. Windows shows:

| Interface / collection | Windows name | What it is |
|---|---|---|
| `MI_00` | HID-Tastatur / HID Keyboard Device | fake keyboard (types Win+R + URL) |
| `MI_01&COL01` | HID-konformes Benutzersteuergerät / Consumer Control | fake media keys |
| `MI_01&COL02` | HID-konformer Systemcontroller / System Controller | fake power/sleep keys |
| `MI_01&COL03`, `MI_01&COL07` | vendor-defined HID devices | one of them (usage page `0xFF01`, usage 1) is the **display** |
| `MI_01&COL04`–`COL06` | HID-Tastatur / HID Keyboard Device | fake keyboards |

The display is driven only through the vendor-defined collection with usage page `0xFF01`, usage `1`.

## Show a number

HID **feature report**, report ID `0x07`, 65 bytes including the report ID (`HidD_SetFeature`):

```
07 FF FF 00 T  O  00 00 ... (zero-padded to 65 bytes)
│  │  │  │  └──┴─ tens and ones digit (0-9 each)
│  │  │  └─ hundreds digit: not used, the display has only two digits
│  │  └─ unknown, always FF in the vendor software
│  └─ command: FF = show number
└─ report ID
```

The display has two digits, so it shows 0-99. The vendor software sends the CPU temperature, clamped to 0-99, once per second.

## Firmware version

Send feature report `07 FD 00 …`, wait ~16 ms, then read feature report `07` (`HidD_GetFeature`).
Version = `reply[1] << 8 | reply[2]`.

## Unknown

- Whether the display blanks for `FF`, or shows letters for values 10-15.
- What byte 2 and bytes 6+ do.
- Other command values. **Do not experiment with the command byte**: other commands may start a firmware update. The vendor software also downloads firmware files from its update server.

## The fake keyboard

A few seconds after the device connects (every boot, or replugging), the firmware presses **Win+R** and types a download URL for the vendor software (on Tencent Cloud). It types with a US layout, so on other layouts the text comes out garbled, e.g. on German: `httpsö--upgrade...`.

The vendor software has no command to turn this off. See [FAKE-KEYBOARD.md](FAKE-KEYBOARD.md).
