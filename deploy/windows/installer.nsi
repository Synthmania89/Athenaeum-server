; Athenaeum Server - Windows installer (.exe), built with NSIS 3:
;   makensis -INPUTCHARSET UTF8 -DVERSION=1.3.0 -DSRC=<publish win-x64 folder> -DOUTFILE=<exe> installer.nsi
;
; - Finds an existing install (this installer, the .msi, or the old INSTALL.ps1 service) and asks
;   whether to update it. An update keeps the port, Base URL, folders, data and plugins.
; - New install: folder, data folder, port, Base URL, Windows service, firewall, Start menu.
; - The program does the real work ("AthenaeumServer.exe setup"), so the .exe, the .msi and the Linux
;   installers all configure the server the same way.
; Silent: Setup.exe /S [/DATADIR=D:\Athenaeum] [/PORT=8100] [/BASEURL=/srv] [/NOSERVICE] [/NOFIREWALL] [/NOTRAY] [/D=C:\Program Files\Athenaeum Server]

Unicode true
ManifestDPIAware true
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetCompressorDictSize 64

!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!ifndef SRC
  !error "Pass -DSRC=<folder of the published win-x64 server>"
!endif
!ifndef OUTFILE
  !define OUTFILE "AthenaeumServer-${VERSION}-win-x64-setup.exe"
!endif
!define ASSETS "${__FILEDIR__}\assets"
!define PRODUCT "Athenaeum Server"
!define SERVICE "AthenaeumServer"
!define REGKEY "Software\Athenaeum Server"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\AthenaeumServer"

Name "${PRODUCT}"
OutFile "${OUTFILE}"
InstallDir "$PROGRAMFILES64\${PRODUCT}"
BrandingText "${PRODUCT} ${VERSION}"
ShowInstDetails show
ShowUninstDetails show

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=0 "ProductName" "${PRODUCT}"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "FileDescription" "${PRODUCT} ${VERSION} Setup"
VIAddVersionKey /LANG=0 "CompanyName" "Synthmania"
VIAddVersionKey /LANG=0 "LegalCopyright" "Synthmania"

!include "MUI2.nsh"
!include "nsDialogs.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "WordFunc.nsh"
!include "TextFunc.nsh"
!include "x64.nsh"

; ------------------------------------------------------------------ state

Var Update        ; 1 = update the existing install in place
Var OldDir        ; folder of the install found on this machine
Var OldVersion
Var OldKind       ; nsis | msi | legacy (INSTALL.ps1)
Var MsiCode
Var DataDir
Var Port
Var BaseUrl
Var OptService
Var OptFirewall
Var OptShortcut
Var OptTray       ; the owl next to the clock: AthenaeumTray.exe, for whoever signs in
Var HasData
Var Url
Var SetupCode
Var WelcomeText
Var FinishText
Var hData
Var hPort
Var hBase
Var hService
Var hFirewall
Var hShortcut
Var hDataNote
Var Purge

; ------------------------------------------------------------------ pages

!define MUI_ICON "${ASSETS}\athenaeum.ico"
!define MUI_UNICON "${ASSETS}\athenaeum.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${ASSETS}\welcome.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "${ASSETS}\welcome.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "${ASSETS}\header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "${ASSETS}\header.bmp"
!define MUI_ABORTWARNING
!define MUI_LANGDLL_REGISTRY_ROOT HKLM
!define MUI_LANGDLL_REGISTRY_KEY "${REGKEY}"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"
!define MUI_LANGDLL_ALLLANGUAGES

!define MUI_WELCOMEPAGE_TITLE "$(WelcomeTitle)"
!define MUI_WELCOMEPAGE_TEXT "$WelcomeText"
!insertmacro MUI_PAGE_WELCOME

!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipWhenUpdating
!insertmacro MUI_PAGE_DIRECTORY

Page custom ConfigPage ConfigLeave

!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "$(FinishTitle)"
!define MUI_FINISHPAGE_TEXT "$FinishText"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "$(OpenBrowser)"
!define MUI_FINISHPAGE_RUN_FUNCTION OpenBrowser
!define MUI_FINISHPAGE_NOREBOOTSUPPORT
!define MUI_PAGE_CUSTOMFUNCTION_SHOW FinishShow
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

; English first: the fallback for every other Windows language.
!include "languages\English.nsh"
!include "languages\French.nsh"
!include "languages\Spanish.nsh"
!include "languages\Italian.nsh"
!include "languages\PortugueseBR.nsh"
!include "languages\German.nsh"
!include "languages\Russian.nsh"
!include "languages\Japanese.nsh"
!include "languages\Arabic.nsh"
!insertmacro MUI_RESERVEFILE_LANGDLL

; ------------------------------------------------------------------ helpers

; The program's own files, so that an update leaves no stale DLL or web bundle behind.
; Everything else in the folder (a data folder, tools\ffprobe.exe, logs) is left alone.
!macro CLEAN_PROGRAM un
Function ${un}CleanProgram
  ${IfNot} ${FileExists} "$INSTDIR\AthenaeumServer.exe"
    Return
  ${EndIf}
  Delete "$INSTDIR\*.dll"
  Delete "$INSTDIR\AthenaeumServer.exe"
  Delete "$INSTDIR\AthenaeumTray.exe"
  Delete "$INSTDIR\createdump.exe"
  Delete "$INSTDIR\*.pdb"
  Delete "$INSTDIR\AthenaeumServer.deps.json"
  Delete "$INSTDIR\AthenaeumServer.runtimeconfig.json"
  Delete "$INSTDIR\AthenaeumServer.staticwebassets.endpoints.json"
  Delete "$INSTDIR\AthenaeumServer.staticwebassets.runtime.json"
  Delete "$INSTDIR\web.config"
  Delete "$INSTDIR\LICENSE"
  RMDir /r "$INSTDIR\wwwroot"
  RMDir /r "$INSTDIR\runtimes"
FunctionEnd
!macroend
!insertmacro CLEAN_PROGRAM ""
!insertmacro CLEAN_PROGRAM "un."

; Folder of the service's program, from its ImagePath ("C:\x\AthenaeumServer.exe" or without quotes).
Function ServiceDir
  ReadRegStr $0 HKLM "SYSTEM\CurrentControlSet\Services\${SERVICE}" "ImagePath"
  ${If} $0 == ""
    Return
  ${EndIf}
  StrCpy $1 $0 1
  ${If} $1 == '"'
    StrCpy $0 $0 "" 1
    ${WordFind} "$0" '"' "+1" $0
  ${EndIf}
  ${GetParent} "$0" $0
FunctionEnd

; The icon of this session goes away by itself, those of other sessions are closed.
!macro CLOSE_TRAY
  ${If} ${FileExists} "$INSTDIR\AthenaeumTray.exe"
    ExecWait '"$INSTDIR\AthenaeumTray.exe" --quit' $0
  ${EndIf}
  nsExec::Exec 'taskkill /F /IM AthenaeumTray.exe'
  Pop $0
!macroend

Function StopServer
  DetailPrint "$(Stopping)"
  !insertmacro CLOSE_TRAY
  nsExec::Exec 'sc.exe query ${SERVICE}'
  Pop $0
  ${If} $0 == 0
    nsExec::ExecToLog 'net stop ${SERVICE}'
    Pop $0
  ${EndIf}
  nsExec::Exec 'taskkill /F /IM AthenaeumServer.exe'
  Pop $0
  Sleep 1500
FunctionEnd

Function SkipWhenUpdating
  ${If} $Update == 1
    Abort
  ${EndIf}
FunctionEnd

Function OpenBrowser
  ExecShell "open" "$Url"
FunctionEnd

; ------------------------------------------------------------------ start

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "$(Need64)"
    Abort
  ${EndIf}
  SetRegView 64
  SetShellVarContext all
  !insertmacro MUI_LANGDLL_DISPLAY
  InitPluginsDir
  File "/oname=$PLUGINSDIR\detect.ps1" "${__FILEDIR__}\detect.ps1"
  File "/oname=$PLUGINSDIR\check-port.ps1" "${__FILEDIR__}\check-port.ps1"

  StrCpy $Update 0
  StrCpy $OptService 1
  StrCpy $OptFirewall 1
  StrCpy $OptShortcut 1
  StrCpy $OptTray 1

  ; 1. This installer or the .msi wrote where it is.
  ReadRegStr $OldDir HKLM "${REGKEY}" "InstallDir"
  ReadRegStr $OldKind HKLM "${REGKEY}" "Installer"
  ReadRegStr $MsiCode HKLM "${REGKEY}" "ProductCode"
  ; 2. Otherwise the service (the INSTALL.ps1 of 1.2 and earlier).
  ${If} $OldDir == ""
  ${OrIfNot} ${FileExists} "$OldDir\AthenaeumServer.exe"
    Call ServiceDir
    ${If} $0 != ""
    ${AndIf} ${FileExists} "$0\AthenaeumServer.exe"
      StrCpy $OldDir $0
      StrCpy $OldKind "legacy"
    ${Else}
      StrCpy $OldDir ""
    ${EndIf}
  ${EndIf}
  ${If} $OldKind == ""
    StrCpy $OldKind "nsis"
  ${EndIf}

  ; Current settings, to start the configuration page from them.
  nsExec::Exec 'powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PLUGINSDIR\detect.ps1" -InstallDir "$OldDir" -Out "$PLUGINSDIR\detect.ini"'
  Pop $0
  ReadINIStr $DataDir "$PLUGINSDIR\detect.ini" "config" "DataDir"
  ReadINIStr $Port "$PLUGINSDIR\detect.ini" "config" "Port"
  ReadINIStr $BaseUrl "$PLUGINSDIR\detect.ini" "config" "BaseUrl"
  ReadINIStr $HasData "$PLUGINSDIR\detect.ini" "config" "HasData"
  ${If} $DataDir == ""
    StrCpy $DataDir "$APPDATA\Athenaeum"
  ${EndIf}
  ${If} $Port == ""
    StrCpy $Port "8100"
  ${EndIf}

  ; Command line (silent installs).
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/DATADIR=" $R1
  ${IfNot} ${Errors}
    StrCpy $DataDir $R1
  ${EndIf}
  ClearErrors
  ${GetOptions} $R0 "/PORT=" $R1
  ${IfNot} ${Errors}
    StrCpy $Port $R1
  ${EndIf}
  ClearErrors
  ${GetOptions} $R0 "/BASEURL=" $R1
  ${IfNot} ${Errors}
    StrCpy $BaseUrl $R1
  ${EndIf}
  ClearErrors
  ${GetOptions} $R0 "/NOSERVICE" $R1
  ${IfNot} ${Errors}
    StrCpy $OptService 0
  ${EndIf}
  ClearErrors
  ${GetOptions} $R0 "/NOFIREWALL" $R1
  ${IfNot} ${Errors}
    StrCpy $OptFirewall 0
  ${EndIf}
  ClearErrors
  ${GetOptions} $R0 "/NOTRAY" $R1
  ${IfNot} ${Errors}
    StrCpy $OptTray 0
  ${EndIf}

  StrCpy $WelcomeText "$(WelcomeNew)"
  ${If} $OldDir != ""
    ${GetFileVersion} "$OldDir\AthenaeumServer.exe" $OldVersion
    ${If} $OldVersion == ""
      StrCpy $OldVersion "?"
    ${EndIf}
    ; "1.2.0.0" -> "1.2.0" for the messages.
    ${WordFind} "$OldVersion" "." "-1{" $R2
    ${If} $R2 != $OldVersion
      StrCpy $OldVersion $R2
    ${EndIf}
    ${VersionCompare} "$OldVersion" "${VERSION}" $R3
    StrCpy $INSTDIR $OldDir
    ${If} ${Silent}
      StrCpy $Update 1
    ${Else}
      ${If} $R3 == 1
        MessageBox MB_YESNO|MB_ICONEXCLAMATION|MB_DEFBUTTON2 "$(AskDowngrade)" IDYES downgrade
        Abort
        downgrade:
        StrCpy $Update 1
      ${ElseIf} $R3 == 0
        MessageBox MB_YESNOCANCEL|MB_ICONQUESTION "$(AskSame)" IDYES same IDNO again
        Abort
        same:
        StrCpy $Update 1
        Goto asked
        again:
        Goto asked
      ${Else}
        MessageBox MB_YESNOCANCEL|MB_ICONQUESTION "$(AskUpdate)" IDYES update IDNO fresh
        Abort
        update:
        StrCpy $Update 1
        Goto asked
        fresh:
      ${EndIf}
      asked:
      ${If} $OldKind == "msi"
        MessageBox MB_OKCANCEL|MB_ICONINFORMATION "$(FromMsi)" IDOK +2
        Abort
      ${EndIf}
    ${EndIf}
    ${If} $Update == 1
      StrCpy $WelcomeText "$(WelcomeUpdate)"
      ReadRegDWORD $R4 HKLM "${REGKEY}" "Service"
      ${If} $R4 == "0"
        StrCpy $OptService 0
      ${EndIf}
    ${EndIf}
  ${EndIf}
FunctionEnd

; The last page leaves five lines for its text; ours has up to ten in some languages: a higher text, the box under it.
!macro PLACE control left top right bottom
  System::Call '*(i ${left}, i ${top}, i ${right}, i ${bottom}) p.r1'
  System::Call 'user32::MapDialogRect(p $HWNDPARENT, p r1)'
  System::Call '*$1(i.r2, i.r3, i.r4, i.r5)'
  System::Free $1
  IntOp $4 $4 - $2
  IntOp $5 $5 - $3
  System::Call 'user32::SetWindowPos(p ${control}, p 0, i r2, i r3, i r4, i r5, i 0x14)'
!macroend

Function FinishShow
  !insertmacro PLACE $mui.FinishPage.Text 120 40 315 136
  !insertmacro PLACE $mui.FinishPage.Run 120 142 315 153
FunctionEnd

; ------------------------------------------------------------------ configuration page

Function ConfigPage
  ${If} $Update == 1
    Abort
  ${EndIf}
  !insertmacro MUI_HEADER_TEXT "$(ConfigTitle)" "$(ConfigSub)"
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}
  nsDialogs::SetRTL $(^RTL) ; Arabic

  ${NSD_CreateLabel} 0 0 100% 10u "$(DataLabel)"
  Pop $0
  ${NSD_CreateText} 0 12u 78% 13u "$DataDir"
  Pop $hData
  ${NSD_OnChange} $hData OnDataChange
  ${NSD_CreateBrowseButton} 80% 11u 20% 15u "$(Browse)"
  Pop $0
  ${NSD_OnClick} $0 OnBrowse
  ${NSD_CreateLabel} 0 28u 100% 18u "$(DataHelp)"
  Pop $0
  ${NSD_CreateLabel} 0 45u 100% 10u ""
  Pop $hDataNote
  SetCtlColors $hDataNote 0x2E7D32 transparent

  ${NSD_CreateLabel} 0 57u 30% 10u "$(PortLabel)"
  Pop $0
  ${NSD_CreateNumber} 0 68u 22% 13u "$Port"
  Pop $hPort
  ${NSD_CreateLabel} 34% 57u 66% 10u "$(BaseLabel)"
  Pop $0
  ${NSD_CreateText} 34% 68u 40% 13u "$BaseUrl"
  Pop $hBase
  ${NSD_CreateLabel} 34% 82u 66% 10u "$(BaseHelp)"
  Pop $0

  ${NSD_CreateCheckbox} 0 97u 100% 11u "$(OptService)"
  Pop $hService
  ${If} $OptService == 1
    ${NSD_Check} $hService
  ${EndIf}
  ${NSD_CreateCheckbox} 0 111u 100% 11u "$(OptFirewall)"
  Pop $hFirewall
  ${If} $OptFirewall == 1
    ${NSD_Check} $hFirewall
  ${EndIf}
  ${NSD_CreateCheckbox} 0 125u 100% 11u "$(OptShortcut)"
  Pop $hShortcut
  ${If} $OptShortcut == 1
    ${NSD_Check} $hShortcut
  ${EndIf}

  Call OnDataChange
  nsDialogs::Show
FunctionEnd

Function OnBrowse
  ${NSD_GetText} $hData $0
  nsDialogs::SelectFolderDialog "$(DataLabel)" "$0"
  Pop $0
  ${If} $0 != error
  ${AndIf} $0 != ""
    ${NSD_SetText} $hData $0
    Call OnDataChange
  ${EndIf}
FunctionEnd

; A data folder of an earlier install: say it will be reused.
Function OnDataChange
  ${NSD_GetText} $hData $0
  ${If} ${FileExists} "$0\athenaeum.db"
    ${NSD_SetText} $hDataNote "$(DataFound)"
  ${Else}
    ${NSD_SetText} $hDataNote ""
  ${EndIf}
FunctionEnd

Function ConfigLeave
  ${NSD_GetText} $hData $DataDir
  ${NSD_GetText} $hPort $Port
  ${NSD_GetText} $hBase $BaseUrl
  ${NSD_GetState} $hService $OptService
  ${NSD_GetState} $hFirewall $OptFirewall
  ${NSD_GetState} $hShortcut $OptShortcut
  ${If} $OptService == ${BST_CHECKED}
    StrCpy $OptService 1
  ${Else}
    StrCpy $OptService 0
  ${EndIf}
  ${If} $OptFirewall == ${BST_CHECKED}
    StrCpy $OptFirewall 1
  ${Else}
    StrCpy $OptFirewall 0
  ${EndIf}
  ${If} $OptShortcut == ${BST_CHECKED}
    StrCpy $OptShortcut 1
  ${Else}
    StrCpy $OptShortcut 0
  ${EndIf}

  ; Full path: "X:\..." or "\\server\share\...".
  StrCpy $0 $DataDir 1 1
  StrCpy $1 $DataDir 2
  ${If} $0 != ":"
  ${AndIf} $1 != "\\"
    MessageBox MB_ICONEXCLAMATION "$(BadData)"
    Abort
  ${EndIf}

  ${If} $Port == ""
  ${OrIf} $Port < 1
  ${OrIf} $Port > 65535
    MessageBox MB_ICONEXCLAMATION "$(BadPort)"
    Abort
  ${EndIf}

  nsExec::ExecToStack 'powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$PLUGINSDIR\check-port.ps1" -Port $Port'
  Pop $0
  Pop $1
  ${TrimNewLines} "$1" $1
  ${If} $0 == 3
    MessageBox MB_ICONSTOP "$(PortReserved)"
    Abort
  ${ElseIf} $0 == 4
    MessageBox MB_YESNO|MB_ICONEXCLAMATION|MB_DEFBUTTON2 "$(PortUsed)" IDYES +2
    Abort
  ${EndIf}
FunctionEnd

; ------------------------------------------------------------------ install

Section "Athenaeum Server" SecMain
  SectionIn RO
  SetShellVarContext all
  SetRegView 64
  CreateDirectory "$APPDATA\Athenaeum Server"

  Call StopServer

  ; The .msi copy goes first (its uninstall keeps the settings and the data).
  ${If} $OldKind == "msi"
  ${AndIf} $MsiCode != ""
    DetailPrint "$(RemovingMsi)"
    ExecWait 'msiexec.exe /x $MsiCode /qn /norestart' $0
    DetailPrint "msiexec: $0"
  ${EndIf}
  ; Another copy of this installer in another folder: remove it quietly (data kept).
  ${If} $OldKind == "nsis"
  ${AndIf} $OldDir != ""
  ${AndIf} $OldDir != $INSTDIR
  ${AndIf} ${FileExists} "$OldDir\Uninstall.exe"
    ExecWait '"$OldDir\Uninstall.exe" /S _?=$OldDir' $0
    Delete "$OldDir\Uninstall.exe"
    RMDir "$OldDir"
  ${EndIf}

  SetOutPath "$INSTDIR"
  ; Settings of 1.2 and earlier were in appsettings.json next to the program: kept for "setup" to take them.
  ${If} ${FileExists} "$INSTDIR\appsettings.json"
    Delete "$INSTDIR\appsettings.previous.json"
    Rename "$INSTDIR\appsettings.json" "$INSTDIR\appsettings.previous.json"
  ${EndIf}
  Delete "$INSTDIR\startup-error.txt"
  Call CleanProgram

  File /r "${SRC}\*.*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  ; Configuration, service, firewall and start: done by the program itself.
  DetailPrint "$(Configuring)"
  StrCpy $0 'setup --log "$APPDATA\Athenaeum Server\setup.log"'
  ${If} $OldDir != ""
  ${AndIf} $OldDir != $INSTDIR
    StrCpy $0 '$0 --migrate "$OldDir\appsettings.json"'
  ${EndIf}
  ${If} $Update == 0
    ; No trailing backslash: it would escape the closing quote ("D:\Data\" -> D:\Data").
    StrCpy $1 $DataDir 1 -1
    StrLen $2 $DataDir
    ${If} $1 == "\"
    ${AndIf} $2 > 3
      StrCpy $DataDir $DataDir -1
    ${EndIf}
    StrCpy $0 '$0 --data-dir "$DataDir" --port $Port --base-url "$BaseUrl"'
    ${If} $OptFirewall == 1
      StrCpy $0 '$0 --firewall localsubnet'
    ${Else}
      StrCpy $0 '$0 --firewall off'
    ${EndIf}
  ${Else}
    StrCpy $0 '$0 --firewall keep'
  ${EndIf}
  ${If} $OptService == 1
    StrCpy $0 '$0 --service install --start'
  ${Else}
    StrCpy $0 '$0 --service skip'
  ${EndIf}
  nsExec::ExecToLog '"$INSTDIR\AthenaeumServer.exe" $0'
  Pop $SetupCode

  nsExec::ExecToStack '"$INSTDIR\AthenaeumServer.exe" config get url'
  Pop $1
  Pop $Url
  ${TrimNewLines} "$Url" $Url
  StrCpy $Url "$Url/"

  ${If} $OptService == 0
    StrCpy $FinishText "$(FinishNoService)"
  ${ElseIf} $SetupCode == 0
  ${OrIf} $SetupCode == 4
    StrCpy $FinishText "$(FinishOk)"
  ${Else}
    StrCpy $FinishText "$(FinishWarn)"
    ${If} $SetupCode == 3
      MessageBox MB_ICONEXCLAMATION "$(ErrReserved)" /SD IDOK
    ${ElseIf} $SetupCode == 5
      MessageBox MB_ICONEXCLAMATION "$(ErrStart)" /SD IDOK
    ${Else}
      MessageBox MB_ICONEXCLAMATION "$(ErrSetup)" /SD IDOK
    ${EndIf}
  ${EndIf}
  ${If} $OldKind == "legacy"
  ${AndIf} $OldDir != ""
  ${AndIf} $OldDir != $INSTDIR
    DetailPrint "$(OldFolder)"
  ${EndIf}

  ; Shortcuts. Those of an earlier version go first: their names follow the language of Windows.
  Delete "$SMPROGRAMS\Athenaeum Server\*.lnk"
  ${If} $OptShortcut == 1
  ${OrIf} $Update == 1
    CreateDirectory "$SMPROGRAMS\Athenaeum Server"
    WriteINIStr "$SMPROGRAMS\Athenaeum Server\Athenaeum.url" "InternetShortcut" "URL" "$Url"
    WriteINIStr "$SMPROGRAMS\Athenaeum Server\Athenaeum.url" "InternetShortcut" "IconFile" "$INSTDIR\AthenaeumServer.exe"
    WriteINIStr "$SMPROGRAMS\Athenaeum Server\Athenaeum.url" "InternetShortcut" "IconIndex" "0"
    CreateShortcut "$SMPROGRAMS\Athenaeum Server\$(ShortcutUninstall).lnk" "$INSTDIR\Uninstall.exe"
    ${If} $OptService == 0
      CreateShortcut "$SMPROGRAMS\Athenaeum Server\$(ShortcutStart).lnk" "$INSTDIR\AthenaeumServer.exe" "" "$INSTDIR\AthenaeumServer.exe" 0
    ${EndIf}
  ${EndIf}

  ; The owl next to the clock, for everyone who signs in on this computer (each can turn it off in its menu).
  ${If} $OptTray == 1
    WriteRegStr HKLM "${RUNKEY}" "AthenaeumTray" '"$INSTDIR\AthenaeumTray.exe" --at-sign-in'
    CreateDirectory "$SMPROGRAMS\Athenaeum Server"
    CreateShortcut "$SMPROGRAMS\Athenaeum Server\$(ShortcutTray).lnk" "$INSTDIR\AthenaeumTray.exe"
    ${IfNot} ${Silent}
      ; Through Explorer: with the rights of the person signed in, not those of this installer.
      Exec '"$WINDIR\explorer.exe" "$INSTDIR\AthenaeumTray.exe"'
    ${EndIf}
  ${Else}
    DeleteRegValue HKLM "${RUNKEY}" "AthenaeumTray"
  ${EndIf}

  ; Where it is, for the next update, and Add/Remove Programs.
  WriteRegStr HKLM "${REGKEY}" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "${REGKEY}" "Version" "${VERSION}"
  WriteRegStr HKLM "${REGKEY}" "Installer" "nsis"
  DeleteRegValue HKLM "${REGKEY}" "ProductCode"
  WriteRegDWORD HKLM "${REGKEY}" "Service" $OptService
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayName" "${PRODUCT}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNINSTKEY}" "Publisher" "Synthmania"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\AthenaeumServer.exe"
  WriteRegStr HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr HKLM "${UNINSTKEY}" "URLInfoAbout" "$Url"
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $1 $2 $3
  IntFmt $1 "0x%08X" $1
  WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" $1
SectionEnd

; ------------------------------------------------------------------ uninstall

Function un.onInit
  SetRegView 64
  SetShellVarContext all
  !insertmacro MUI_UNGETLANGUAGE
  StrCpy $Purge 0
  ${IfNot} ${Silent}
    MessageBox MB_YESNOCANCEL|MB_ICONQUESTION|MB_DEFBUTTON2 "$(AskPurge)" IDYES purge IDNO keep
    Abort
    purge:
    StrCpy $Purge 1
    keep:
  ${EndIf}
FunctionEnd

Section "Uninstall"
  SetShellVarContext all
  SetRegView 64
  !insertmacro CLOSE_TRAY
  DeleteRegValue HKLM "${RUNKEY}" "AthenaeumTray"
  ${If} ${FileExists} "$INSTDIR\AthenaeumServer.exe"
    ${If} $Purge == 1
      nsExec::ExecToLog '"$INSTDIR\AthenaeumServer.exe" uninstall --purge'
    ${Else}
      nsExec::ExecToLog '"$INSTDIR\AthenaeumServer.exe" uninstall'
    ${EndIf}
    Pop $0
  ${EndIf}
  nsExec::Exec 'taskkill /F /IM AthenaeumServer.exe'
  Pop $0
  Sleep 1000
  Call un.CleanProgram
  Delete "$INSTDIR\appsettings.json"
  Delete "$INSTDIR\appsettings.previous.json"
  Delete "$INSTDIR\appsettings.migrated-*.json"
  Delete "$INSTDIR\startup-error.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"

  Delete "$SMPROGRAMS\Athenaeum Server\*.*"
  RMDir "$SMPROGRAMS\Athenaeum Server"
  DeleteRegKey HKLM "${UNINSTKEY}"
  DeleteRegKey HKLM "${REGKEY}"
SectionEnd
