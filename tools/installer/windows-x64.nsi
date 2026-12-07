Unicode true

!include "LogicLib.nsh"
!include "MUI2.nsh"
!include "x64.nsh"

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\vCMATS"
!define APP_DIRECTORY "$LOCALAPPDATA\Programs\vCMATS"

Name "vCMATS Launcher"
OutFile "${OUT_FILE}"
InstallDir "${APP_DIRECTORY}"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "vCMATS Launcher"
VIAddVersionKey "CompanyName" "vCMATS"
VIAddVersionKey "FileDescription" "vCMATS Launcher Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "vCMATS contributors"

!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\vCMATS.Launcher.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open vCMATS Launcher"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
    SetShellVarContext current
    ${IfNot} ${RunningX64}
        MessageBox MB_OK|MB_ICONSTOP "This installer requires 64-bit Windows." /SD IDOK
        SetErrorLevel 1
        Abort
    ${EndIf}
    SetRegView 64
    StrCpy $INSTDIR "${APP_DIRECTORY}"
FunctionEnd

Section "Install vCMATS"
    SetOutPath "$INSTDIR"
    File /r "${PAYLOAD_DIR}/*"
    WriteUninstaller "$INSTDIR\Uninstall.exe"

    CreateDirectory "$SMPROGRAMS\vCMATS"
    CreateShortCut "$SMPROGRAMS\vCMATS\vCMATS Launcher.lnk" "$INSTDIR\vCMATS.Launcher.exe"
    CreateShortCut "$DESKTOP\vCMATS Launcher.lnk" "$INSTDIR\vCMATS.Launcher.exe"

    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "vCMATS Launcher"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\vCMATS.Launcher.exe"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "vCMATS"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "URLInfoAbout" "https://github.com/maxbelbin/vCMATS-Client"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Function un.onInit
    SetShellVarContext current
    SetRegView 64
    ${If} $INSTDIR != "${APP_DIRECTORY}"
        MessageBox MB_OK|MB_ICONSTOP "Run the vCMATS uninstaller from its original installation folder." /SD IDOK
        SetErrorLevel 1
        Abort
    ${EndIf}
FunctionEnd

Section "Uninstall"
    Delete "$DESKTOP\vCMATS Launcher.lnk"
    Delete "$SMPROGRAMS\vCMATS\vCMATS Launcher.lnk"
    RMDir "$SMPROGRAMS\vCMATS"
    DeleteRegKey HKCU "${UNINSTALL_KEY}"

    # Profiles, settings and downloaded client versions are outside the install folder.
    SetOutPath "$TEMP"
    RMDir /r /REBOOTOK "$INSTDIR"
SectionEnd
