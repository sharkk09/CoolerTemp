# Third-party notices

`CoolerTemp.exe` contains the following libraries, unchanged, as compressed resources. They are **not** part of this repository's source; `build.ps1` downloads them from the official LibreHardwareMonitor v0.9.6 release. Each keeps its own license; full texts are in [`licenses/`](licenses/).

| Library | License | Source code |
|---|---|---|
| LibreHardwareMonitorLib 0.9.6 | MPL-2.0 | https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| BlackSharp.Core | MPL-2.0 | https://github.com/Blacktempel/BlackSharp |
| DiskInfoToolkit | MPL-2.0 | https://github.com/Blacktempel/DiskInfoToolkit |
| RAMSPDToolkit-NDD | MPL-2.0 | https://github.com/Blacktempel/RAMSPDToolkit |
| HidSharp | Apache-2.0 | https://www.nuget.org/packages/HidSharp |
| Microsoft.Bcl.AsyncInterfaces, Microsoft.Bcl.HashCode, System.Buffers, System.CodeDom, System.Collections.Immutable, System.Formats.Nrbf, System.IO.Pipelines, System.Memory, System.Numerics.Vectors, System.Reflection.Metadata, System.Resources.Extensions, System.Runtime.CompilerServices.Unsafe, System.Security.AccessControl, System.Security.Principal.Windows, System.Text.Encodings.Web, System.Text.Json, System.Threading.AccessControl, System.Threading.Tasks.Extensions | MIT (© .NET Foundation and Contributors) | https://github.com/dotnet/runtime, https://github.com/dotnet/maintenance-packages |

CoolerTemp uses the [PawnIO](https://pawnio.eu/) driver through LibreHardwareMonitor. PawnIO is installed separately and is not distributed with CoolerTemp.
