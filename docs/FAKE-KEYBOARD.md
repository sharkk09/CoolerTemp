# Stopping the fake keyboard

The cooler presents itself to Windows as several keyboards (Settings may show it as "Gaming Keyboard"). A few seconds after it connects, it presses Win+R and types a download link.

## Why not just disable it in Device Manager?

Windows refuses to disable keyboard devices with `Disable-PnpDevice` / Device Manager ("Allgemeiner Fehler" / "Generic failure"), and "Remove device" in Settings only lasts until the next reconnect.

## The fix

[`scripts/Block-CoolerKeyboard.ps1`](../scripts/Block-CoolerKeyboard.ps1), run as administrator:

1. finds the cooler's keyboard devices (`VID_1A2C&PID_4184`, class Keyboard),
2. adds their hardware IDs to the Windows device installation policy *"Prevent installation of devices that match any of these device IDs"* (`HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions\DenyDeviceIDs`),
3. removes them and rescans, so Windows is not allowed to load them again,
4. disables the fake media-key and system-control devices.

The display collection is not touched, so the temperature keeps working.

Afterwards `Get-PnpDevice | Where-Object InstanceId -like '*1A2C*'` shows the keyboard entries without a name and with status *Error*: blocked.

## Undo

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\Block-CoolerKeyboard.ps1 -Undo
```

Then unplug and replug the cooler, or restart.
