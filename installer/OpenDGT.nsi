; OpenDGT installer (NSIS 3)
; Build: makensis -DVERSION=1.1.0 -DEXE=path\to\OpenDGT.exe installer\OpenDGT.nsi
; SPDX-License-Identifier: MIT

Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "Sections.nsh"

!ifndef VERSION
  !define VERSION "1.1.0"
!endif
!ifndef EXE
  !define EXE "..\dist\OpenDGT.exe"
!endif
!ifndef OUTDIR
  !define OUTDIR "..\dist"
!endif

!define APP       "OpenDGT"
!define PUBLISHER "sharkk09"
!define URL       "https://github.com/sharkk09/OpenDGT"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenDGT"
!define OLDKEY    "Software\Microsoft\Windows\CurrentVersion\Uninstall\CoolerTemp"
!define VENDORTASK "JL DGT software StartupTask"

Name "${APP} ${VERSION}"
OutFile "${OUTDIR}\OpenDGT-${VERSION}-Setup.exe"
InstallDir "$PROGRAMFILES64\${APP}"
InstallDirRegKey HKLM "${UNINSTKEY}" "InstallLocation"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "${APP} ${VERSION}"
ShowInstDetails show
ShowUninstDetails show

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "${APP} Setup"
VIAddVersionKey "CompanyName" "${PUBLISHER}"
VIAddVersionKey "LegalCopyright" "MIT License"

!define MUI_ICON   "..\src\OpenDGT\app.ico"
!define MUI_UNICON "..\src\OpenDGT\app.ico"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC

!define MUI_WELCOMEPAGE_TITLE "Welcome to ${APP} ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "${APP} shows your CPU or GPU temperature on the display of the Jungle Leopard KF420 DGT cooler, without the JL DGT software.$\r$\n$\r$\nIt needs the PawnIO driver to read the CPU temperature. Setup checks for it at the end.$\r$\n$\r$\nClick Next to continue."
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Start ${APP} now"
!define MUI_FINISHPAGE_RUN_FUNCTION StartApp
!define MUI_FINISHPAGE_LINK "Project page on GitHub"
!define MUI_FINISHPAGE_LINK_LOCATION "${URL}"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

; ------------------------------------------------------------------ install

Section "OpenDGT (required)" SecMain
  SectionIn RO
  ${DisableX64FSRedirection}
  ; Close a running OpenDGT (or CoolerTemp, its old name) so files can be replaced
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM OpenDGT.exe'
  Pop $0
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM CoolerTemp.exe'
  Pop $0
  Sleep 800

  ; Remove an installed CoolerTemp (the old name) silently; the keyboard block stays
  SetRegView 64
  ReadRegStr $1 HKLM "${OLDKEY}" "InstallLocation"
  ${If} $1 != ""
  ${AndIf} ${FileExists} "$1\Uninstall.exe"
    DetailPrint "Removing CoolerTemp (old name of this app)..."
    ExecWait '"$1\Uninstall.exe" /S _?=$1'
    Delete "$1\Uninstall.exe"
    RMDir "$1"
  ${EndIf}

  SetOutPath "$INSTDIR"
  File "${EXE}"
  File "..\LICENSE"
  File "..\THIRD-PARTY-NOTICES.md"
  SetOutPath "$INSTDIR\licenses"
  File "..\licenses\*.txt"
  SetOutPath "$INSTDIR\scripts"
  File "..\scripts\Block-CoolerKeyboard.ps1"
  SetOutPath "$INSTDIR"

  WriteUninstaller "$INSTDIR\Uninstall.exe"

  SetRegView 64
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayName"     "${APP}"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayVersion"  "${VERSION}"
  WriteRegStr   HKLM "${UNINSTKEY}" "Publisher"       "${PUBLISHER}"
  WriteRegStr   HKLM "${UNINSTKEY}" "URLInfoAbout"    "${URL}"
  WriteRegStr   HKLM "${UNINSTKEY}" "DisplayIcon"     "$INSTDIR\OpenDGT.exe"
  WriteRegStr   HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr   HKLM "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr   HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" 2400
SectionEnd

Section "Start menu entry" SecMenu
  SetShellVarContext all
  CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\OpenDGT.exe" "" "$INSTDIR\OpenDGT.exe" 0
SectionEnd

Section "Start with Windows" SecAuto
  ; handled in the hidden section below, so it also runs when unticked
SectionEnd

Section "Stop the cooler's Win+R typing" SecKbd
  ${DisableX64FSRedirection}
  DetailPrint "Blocking the cooler's fake keyboard..."
  nsExec::ExecToLog '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\scripts\Block-CoolerKeyboard.ps1"'
  Pop $0
SectionEnd

Section "Turn off the JL DGT software autostart" SecVendor
  ${DisableX64FSRedirection}
  DetailPrint "Turning off the autostart of JL DGT software (the app stays installed)..."
  nsExec::ExecToLog '"$SYSDIR\schtasks.exe" /Change /TN "${VENDORTASK}" /DISABLE'
  Pop $0
  ; Stop it if it is running, so it does not fight with OpenDGT over the display
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM DeviceDriver.exe'
  Pop $0
SectionEnd

Section "-Finish"
  ; Autostart on or off, and mark first-run setup as done
  ${If} ${SectionIsSelected} ${SecAuto}
    ExecWait '"$INSTDIR\OpenDGT.exe" /autostart on' $0
  ${Else}
    ExecWait '"$INSTDIR\OpenDGT.exe" /autostart off' $0
  ${EndIf}
  ${If} $0 != 0
    DetailPrint "Could not change the autostart (code $0)."
  ${EndIf}

  ; PawnIO driver
  SetRegView 64
  ReadRegStr $1 HKLM "SYSTEM\CurrentControlSet\Services\PawnIO" "ImagePath"
  ${If} $1 == ""
  ${AndIfNot} ${FileExists} "$PROGRAMFILES64\PawnIO\*.*"
    DetailPrint "PawnIO driver not found."
    MessageBox MB_YESNO|MB_ICONINFORMATION "The PawnIO driver was not found. ${APP} needs it to read the CPU temperature.$\r$\n$\r$\nOpen the PawnIO download page now?" /SD IDNO IDNO +2
      ExecShell "open" "https://pawnio.eu/"
  ${Else}
    DetailPrint "PawnIO driver found."
  ${EndIf}
SectionEnd

LangString DESC_Main   ${LANG_ENGLISH} "The OpenDGT app."
LangString DESC_Menu   ${LANG_ENGLISH} "Adds OpenDGT to the Start menu."
LangString DESC_Auto   ${LANG_ENGLISH} "Starts OpenDGT at logon, without a UAC prompt."
LangString DESC_Kbd    ${LANG_ENGLISH} "Blocks the cooler's fake USB keyboard that opens Win+R and types a download link at every boot. The display keeps working."
LangString DESC_Vendor ${LANG_ENGLISH} "Stops JL DGT software from starting with Windows. It stays installed."
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain}   $(DESC_Main)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMenu}   $(DESC_Menu)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAuto}   $(DESC_Auto)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecKbd}    $(DESC_Kbd)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecVendor} $(DESC_Vendor)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "${APP} needs 64-bit Windows 10 or 11."
    Abort
  ${EndIf}
  SetRegView 64
FunctionEnd

Function StartApp
  Exec '"$INSTDIR\OpenDGT.exe"'
FunctionEnd

; ------------------------------------------------------------------ uninstall

Section "Uninstall"
  ${DisableX64FSRedirection}
  SetRegView 64

  ; Remove the autostart while the exe is still there, then close the app
  ExecWait '"$INSTDIR\OpenDGT.exe" /autostart off'
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /IM OpenDGT.exe'
  Pop $0
  Sleep 800

  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Also undo the block of the cooler's fake keyboard?$\r$\n$\r$\nOnly choose Yes if you go back to JL DGT software. Otherwise the cooler will type into Win+R at every boot again." /SD IDNO IDNO skipUndo
    nsExec::ExecToLog '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\scripts\Block-CoolerKeyboard.ps1" -Undo'
    Pop $0
  skipUndo:

  Delete "$INSTDIR\OpenDGT.exe"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\THIRD-PARTY-NOTICES.md"
  Delete "$INSTDIR\licenses\*.txt"
  RMDir  "$INSTDIR\licenses"
  Delete "$INSTDIR\scripts\Block-CoolerKeyboard.ps1"
  RMDir  "$INSTDIR\scripts"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir  "$INSTDIR"

  SetShellVarContext all
  Delete "$SMPROGRAMS\${APP}.lnk"
  SetShellVarContext current
  Delete "$APPDATA\OpenDGT\settings.ini"
  RMDir  "$APPDATA\OpenDGT"

  DeleteRegKey HKLM "${UNINSTKEY}"
SectionEnd
