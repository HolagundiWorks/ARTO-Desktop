Unicode true
; Installer for one app of the ARTO suite: ARTO Draft, ARTO Sheets with /DSHEETS, ARTO Launcher with /DLAUNCHER, or
; ARTO Office with /DOFFICE.
; ARTO Draft and ARTO Sheets open each other. Their Sibling lookup accepts <root>\Arto.Cad\<x> beside
; <root>\Arto.Sheets\<x>, so both are installed under one root in folders of those names. They are kept apart because
; the two publishes hold different files of the same name.
; Build-Suite.ps1 compiles it.
!ifdef LAUNCHER
  !define APPNAME "ARTO Launcher"
  !define APPKEY "HolagundiWorks.ArtoLauncher"
  !define APPEXE "ArtoLauncher.exe"
  !define APPFOLDER "Arto.Launcher"
  !define APPICON "arto-launcher.ico"
!else ifdef OFFICE
  !define APPNAME "ARTO Office"
  !define APPKEY "HolagundiWorks.ArtoOffice"
  !define APPEXE "ArtoOffice.exe"
  !define APPFOLDER "Arto.Office"
  !define APPICON "arto-launcher.ico"
!else ifdef SHEETS
  !define APPNAME "ARTO Sheets"
  !define APPKEY "HolagundiWorks.ArtoSheets"
  !define APPEXE "ArtoSheets.exe"
  !define APPFOLDER "Arto.Sheets"
  ; Sheets carries the blue of the drawing apps, as its window does.
  !define APPICON "arto-draft.ico"
!else
  !define APPNAME "ARTO Draft"
  !define APPKEY "HolagundiWorks.ArtoDraft"
  !define APPEXE "ArtoDraft.exe"
  !define APPFOLDER "Arto.Cad"
  !define APPICON "arto-draft.ico"
!endif
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APPKEY}"
Name "${APPNAME}"
VIProductVersion "${FILEVERSION}"
VIAddVersionKey "ProductName" "${APPNAME}"
VIAddVersionKey "CompanyName" "Holagundi Works"
VIAddVersionKey "FileDescription" "${APPNAME} Windows installer"
VIAddVersionKey "FileVersion" "${APPVERSION}"
VIAddVersionKey "LegalCopyright" "Copyright ARTO contributors. Licensed under the Apache License 2.0."
OutFile "${SETUP}"
InstallDir "$LOCALAPPDATA\Programs\ARTO Suite\${APPFOLDER}\app"
InstallDirRegKey HKCU "${UNINSTKEY}" "InstallLocation"
RequestExecutionLevel user
Icon "..\assets\brand\icons\${APPICON}"
UninstallIcon "..\assets\brand\icons\${APPICON}"

!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "x64.nsh"

Page instfiles
UninstPage instfiles

Function .onInit
  ${IfNot} ${IsNativeAMD64}
    SetErrorLevel 2
    Abort "${APPNAME} requires a Windows x64 system."
  ${EndIf}
FunctionEnd

Section "Install"
  SetOutPath "$INSTDIR"
  SetOverwrite on
  ClearErrors
  File /r "${PAYLOAD}\*.*"
  ${If} ${Errors}
    SetErrorLevel 3
    Abort "Release files could not be installed. Close ${APPNAME} and run the installer again."
  ${EndIf}
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/Smoke" $1
  ${If} ${Errors}
    CreateShortCut "$SMPROGRAMS\${APPNAME}.lnk" "$INSTDIR\${APPEXE}"
    WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME}"
    WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "Holagundi Works"
    WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${APPVERSION}"
    WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${APPEXE},0"
    WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  ${Else}
    FileOpen $2 "$INSTDIR\suite-smoke.flag" w
    FileClose $2
  ${EndIf}
SectionEnd

Section "Uninstall"
  IfFileExists "$INSTDIR\suite-smoke.flag" files
  Delete "$SMPROGRAMS\${APPNAME}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
!ifdef OFFICE
  ; Billing's own "start at sign-in" tick box.
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "ARTO Billing"
!endif
 files:
  Delete "$INSTDIR\suite-smoke.flag"
  Delete "$INSTDIR\client.mode"
  !include "${FILES}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  ; The folders above go only when empty, so the other apps stay.
  RMDir "$INSTDIR\.."
  RMDir "$INSTDIR\..\.."
SectionEnd
