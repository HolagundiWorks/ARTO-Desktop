Unicode true
; The ARTO suite setup: runs the chosen apps' own installers, so each keeps its identity, upgrades the copy already
; installed and is removed on its own from Windows Settings. Build-Suite.ps1 compiles it.
Name "ARTO Suite"
BrandingText "Holagundi Works · office@hcworks.in · Made in Hosapete, IN"
VIProductVersion "${FILEVERSION}"
VIAddVersionKey "ProductName" "ARTO Suite"
VIAddVersionKey "CompanyName" "Holagundi Works"
VIAddVersionKey "FileDescription" "ARTO Suite Windows installer"
VIAddVersionKey "FileVersion" "${APPVERSION}"
VIAddVersionKey "LegalCopyright" "Copyright ARTO contributors. Licensed under the Apache License 2.0."
OutFile "${SETUP}"
RequestExecutionLevel user
Icon "..\assets\brand\icons\arto.ico"
; The payloads are already compressed installers.
SetCompress off

!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "Sections.nsh"
!include "x64.nsh"

Page components
Page instfiles

; /Smoke /D=<folder> installs everything under one test folder, with no shortcuts or registry entries.
!macro RunSetup FILE SUBFOLDER NAME
  SetOutPath "$PLUGINSDIR"
  File "/oname=${SUBFOLDER}.exe" "${FILE}"
  DetailPrint "Installing ${NAME}..."
  ${If} $SmokeRoot == ""
    ExecWait '"$PLUGINSDIR\${SUBFOLDER}.exe" /S' $0
  ${Else}
    ExecWait '"$PLUGINSDIR\${SUBFOLDER}.exe" /S /Smoke /D=$SmokeRoot\${SUBFOLDER}\app' $0
  ${EndIf}
  ${If} $0 != 0
    SetErrorLevel 3
    Abort "${NAME} could not be installed (code $0). Close it and run this setup again."
  ${EndIf}
!macroend

Var SmokeRoot

Section "ARTO (projects, drawings, estimates and quantities)" SecArto
  ; The other apps work on ARTO's projects.
  SectionIn RO
  !insertmacro RunSetup "${ARTOSETUP}" "Arto" "ARTO"
SectionEnd
; Unticked, this PC holds the company itself and can serve it to the others.
Section /o "This PC is a client of an ARTO server" SecClient
SectionEnd
; ARTO reads the mark from beside itself, wherever its own installer put it.
Section "-client mode"
  ${If} $SmokeRoot == ""
    ReadRegStr $2 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ESTI.WinUI.Beta" "InstallLocation"
  ${Else}
    StrCpy $2 "$SmokeRoot\Arto\app"
  ${EndIf}
  ${If} ${SectionIsSelected} ${SecClient}
    FileOpen $3 "$2\client.mode" w
    FileClose $3
  ${Else}
    Delete "$2\client.mode"
  ${EndIf}
SectionEnd
Section "ARTO Sheets (sheet sets and PDF issues)" SecSheets
  !insertmacro RunSetup "${SHEETSSETUP}" "Arto.Sheets" "ARTO Sheets"
SectionEnd
Section "ARTO Office (company, contracts and billing)" SecOffice
  !insertmacro RunSetup "${OFFICESETUP}" "Arto.Office" "ARTO Office"
SectionEnd
; /CLIENT sets up a client PC in a silent install. A PC already set up as one stays one.
Function .onInit
  ${IfNot} ${IsNativeAMD64}
    SetErrorLevel 2
    Abort "The ARTO suite requires a Windows x64 system."
  ${EndIf}
  InitPluginsDir
  StrCpy $SmokeRoot ""
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/Smoke" $1
  ${IfNot} ${Errors}
    StrCpy $SmokeRoot $INSTDIR
    ${If} $SmokeRoot == ""
      SetErrorLevel 2
      Abort "/Smoke needs /D=<folder>."
    ${EndIf}
  ${EndIf}
  ; ARTO replaces the launcher, which cannot be removed while it is still in the taskbar.
  StrCpy $4 "$LOCALAPPDATA\Programs\ARTO Suite\Arto.Launcher\app"
  ${If} $SmokeRoot == ""
  ${AndIf} ${FileExists} "$4\ArtoLauncher.exe"
    ClearErrors
    FileOpen $3 "$4\ArtoLauncher.exe" a
    ${If} ${Errors}
      SetErrorLevel 3
      MessageBox MB_OK|MB_ICONEXCLAMATION "Quit ARTO Launcher from the taskbar, then run this setup again." /SD IDOK
      Abort
    ${EndIf}
    FileClose $3
  ${EndIf}
  ClearErrors
  ${GetOptions} $0 "/CLIENT" $1
  ${IfNot} ${Errors}
    !insertmacro SelectSection ${SecClient}
  ${ElseIf} $SmokeRoot == ""
    ReadRegStr $5 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\ESTI.WinUI.Beta" "InstallLocation"
    ${If} ${FileExists} "$4\client.mode"
    ${OrIf} ${FileExists} "$5\client.mode"
      !insertmacro SelectSection ${SecClient}
    ${EndIf}
  ${EndIf}
FunctionEnd
