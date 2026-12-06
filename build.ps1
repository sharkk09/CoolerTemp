<#
  Builds dist\CoolerTemp.exe (and, if NSIS is installed, the installer) with the C# compiler that ships with Windows.
  Downloads LibreHardwareMonitor v0.9.6 from GitHub (SHA-256 checked) and packs its libraries into CoolerTemp.exe.

  powershell -ExecutionPolicy Bypass -File .\build.ps1
#>
$ErrorActionPreference = 'Stop'
$root  = $PSScriptRoot
$build = Join-Path $root 'build'
$dist  = Join-Path $root 'dist'

$lhmUrl  = 'https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip'
$lhmHash = '086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001'
# Libraries of the LibreHardwareMonitor app that the sensor library does not need
$skip = @('Aga.Controls.dll', 'OxyPlot.dll', 'OxyPlot.WindowsForms.dll', 'Microsoft.Win32.TaskScheduler.dll')

# C# compiler of .NET Framework 4.x
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe of .NET Framework 4 not found.' }

New-Item -ItemType Directory -Force $build, $dist | Out-Null

# 1. LibreHardwareMonitor
$zip = Join-Path $build 'LibreHardwareMonitor-0.9.6.zip'
$lhm = Join-Path $build 'lhm'
if (-not (Test-Path $zip)) {
    Write-Host 'Downloading LibreHardwareMonitor v0.9.6...'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $lhmUrl -OutFile $zip -UseBasicParsing
}
$actual = (Get-FileHash $zip -Algorithm SHA256).Hash
if ($actual -ne $lhmHash) { Remove-Item $zip; throw "Wrong SHA-256 for the LibreHardwareMonitor download: $actual" }
if (Test-Path $lhm) { Remove-Item $lhm -Recurse -Force }
Expand-Archive -Path $zip -DestinationPath $lhm

# 2. Compress the libraries as resources: lib.<name>.dll.gz
$res = Join-Path $build 'res'
if (Test-Path $res) { Remove-Item $res -Recurse -Force }
New-Item -ItemType Directory $res | Out-Null
$resArgs = @()
foreach ($dll in Get-ChildItem $lhm -Filter *.dll) {
    if ($skip -contains $dll.Name) { continue }
    $gz = Join-Path $res ($dll.Name + '.gz')
    $in = [IO.File]::OpenRead($dll.FullName)
    $out = [IO.File]::Create($gz)
    $zipStream = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionMode]::Compress)
    $in.CopyTo($zipStream)
    $zipStream.Dispose(); $out.Dispose(); $in.Dispose()
    $resArgs += "/resource:$gz,lib.$($dll.Name).gz"
}

# 3. Compile
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu',
            '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll')
$icon = Join-Path $root 'src\CoolerTemp\app.ico'

Write-Host 'Compiling CoolerTemp.exe...'
& $csc @common "/win32icon:$icon" "/out:$(Join-Path $dist 'CoolerTemp.exe')" `
    "/r:$(Join-Path $lhm 'LibreHardwareMonitorLib.dll')" @resArgs (Join-Path $root 'src\CoolerTemp\CoolerTemp.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compiling CoolerTemp failed.' }


# 4. Installer (optional, needs NSIS: https://nsis.sourceforge.io/)
$makensis = @((Get-Command makensis.exe -ErrorAction SilentlyContinue).Source,
              (Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe'),
              (Join-Path $env:ProgramFiles 'NSIS\makensis.exe')) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if ($makensis) {
    $version = (Get-Item (Join-Path $dist 'CoolerTemp.exe')).VersionInfo.FileVersion -replace '\.0$', ''
    Write-Host "Building installer $version..."
    & $makensis /V2 "/DVERSION=$version" "/DEXE=$(Join-Path $dist 'CoolerTemp.exe')" "/DOUTDIR=$dist" (Join-Path $root 'installer\CoolerTemp.nsi')
    if ($LASTEXITCODE -ne 0) { throw 'Building the installer failed.' }
} else {
    Write-Host 'NSIS not found: skipping the installer.' -ForegroundColor Yellow
}

Get-ChildItem $dist -Filter *.exe | ForEach-Object { '{0}  {1:N0} bytes  SHA-256 {2}' -f $_.Name, $_.Length, (Get-FileHash $_.FullName).Hash }
Write-Host 'Done: dist\' -ForegroundColor Green
