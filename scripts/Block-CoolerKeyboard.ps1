<#
.SYNOPSIS
  Stops the USB 1A2C:4184 cooler display from typing (Win+R + download link) by blocking its fake keyboards.

.DESCRIPTION
  Windows refuses to disable keyboard devices directly. This script adds the hardware IDs of the cooler's
  keyboard collections to the device installation policy "Prevent installation of devices that match any
  of these device IDs", removes them and rescans, so Windows cannot load them again.
  It also disables the cooler's fake media-key and system-control devices.
  The display (vendor-defined collection) is not touched.

  Run in an administrator PowerShell. Undo with -Undo.
#>
param([switch]$Undo)

$ErrorActionPreference = 'Stop'
$Id = 'VID_1A2C&PID_4184'
$Key = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions'
$Prefix = 'CoolerKbd'

# Fake media keys (Consumer Control, usage page 0x0C) and power/sleep keys (System Control, 0x01/0x80),
# found by their compatible IDs so it works in every Windows language.
function Get-CoolerControlDevices {
    Get-PnpDevice | Where-Object { $_.InstanceId -like "*$Id*" } | Where-Object {
        $ids = (Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName DEVPKEY_Device_CompatibleIds -ErrorAction SilentlyContinue).Data
        $ids -contains 'HID_DEVICE_UP:000C_U:0001' -or $ids -contains 'HID_DEVICE_UP:0001_U:0080' -or
        $ids -contains 'HID_DEVICE_SYSTEM_CONSUMER' -or $ids -contains 'HID_DEVICE_SYSTEM_CONTROL'
    }
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Please run this in an administrator PowerShell (right-click Start > Terminal (Admin)).' -ForegroundColor Red
    exit 1
}

if ($Undo) {
    if (Test-Path "$Key\DenyDeviceIDs") {
        $props = Get-ItemProperty "$Key\DenyDeviceIDs"
        foreach ($p in $props.PSObject.Properties | Where-Object { $_.Name -like "$Prefix*" }) {
            Remove-ItemProperty "$Key\DenyDeviceIDs" -Name $p.Name
        }
        $left = (Get-ItemProperty "$Key\DenyDeviceIDs").PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }
        if (-not $left) {
            Remove-Item "$Key\DenyDeviceIDs"
            Set-ItemProperty $Key -Name DenyDeviceIDs -Value 0 -Type DWord
        }
    }
    Get-CoolerControlDevices | Enable-PnpDevice -Confirm:$false -ErrorAction SilentlyContinue
    pnputil /scan-devices | Out-Null
    Write-Host 'Undone. Unplug and replug the cooler, or restart.' -ForegroundColor Green
    exit 0
}

# 1. Fake keyboards: block by hardware ID
$kbds = @(Get-PnpDevice -Class Keyboard | Where-Object InstanceId -like "*$Id*")
if ($kbds.Count -eq 0) {
    Write-Host 'No keyboard devices of the cooler found (already blocked, or the cooler is not connected).' -ForegroundColor Yellow
} else {
    $hw = foreach ($d in $kbds) {
        (Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName DEVPKEY_Device_HardwareIds).Data |
            Where-Object { $_ -like "HID\$Id*" -and $_ -notlike '*REV_*' } | Select-Object -First 1
    }
    $hw = @($hw | Where-Object { $_ })
    if ($hw.Count -ne $kbds.Count) { Write-Host 'Could not read every hardware ID; nothing was changed.' -ForegroundColor Red; exit 1 }

    Write-Host 'Blocking:'; $hw | ForEach-Object { Write-Host "  $_" }
    if (-not (Test-Path "$Key\DenyDeviceIDs")) { New-Item "$Key\DenyDeviceIDs" -Force | Out-Null }
    Set-ItemProperty $Key -Name DenyDeviceIDs -Value 1 -Type DWord

    $existing = @((Get-ItemProperty "$Key\DenyDeviceIDs").PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { $_.Value })
    $i = 1
    foreach ($h in $hw) {
        if ($existing -contains $h) { continue }
        while ((Get-ItemProperty "$Key\DenyDeviceIDs").PSObject.Properties.Name -contains "$Prefix$i") { $i++ }
        Set-ItemProperty "$Key\DenyDeviceIDs" -Name "$Prefix$i" -Value $h
        $i++
    }
    foreach ($d in $kbds) { pnputil /remove-device $d.InstanceId | Out-Null }
}

# 2. Fake media and power keys: these can be disabled normally
Get-CoolerControlDevices | Where-Object Status -eq 'OK' | Disable-PnpDevice -Confirm:$false

pnputil /scan-devices | Out-Null
Write-Host ''
Get-PnpDevice | Where-Object InstanceId -like "*1A2C*" | Format-Table Class, FriendlyName, Status -AutoSize
Write-Host 'Done. Keyboard entries should now show Status Error (blocked); the vendor-defined devices stay OK.' -ForegroundColor Green
