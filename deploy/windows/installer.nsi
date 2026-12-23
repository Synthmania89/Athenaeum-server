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
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

; English first: the fallback for every other Windows language.
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_RESERVEFILE_LANGDLL

; ------------------------------------------------------------------ texts

LangString WelcomeTitle ${LANG_ENGLISH} "Athenaeum Server ${VERSION}"
LangString WelcomeTitle ${LANG_FRENCH} "Athenaeum Server ${VERSION}"
LangString WelcomeNew ${LANG_ENGLISH} "This installs Athenaeum Server: comics, manga, books, audiobooks and podcasts, with its web interface.$\r$\n$\r$\nThe server runs as a Windows service and starts with Windows. Once installed, open it in a browser: a new server shows a wizard to create the administrator account and the libraries.$\r$\n$\r$\nClick Next to continue."
LangString WelcomeNew ${LANG_FRENCH} "Ce programme installe Athenaeum Server : BD, mangas, livres, livres audio et podcasts, avec son interface web.$\r$\n$\r$\nLe serveur tourne comme service Windows et démarre avec Windows. Une fois installé, ouvrez-le dans un navigateur : un nouveau serveur affiche un assistant pour créer le compte administrateur et les bibliothèques.$\r$\n$\r$\nCliquez sur Suivant pour continuer."
LangString WelcomeUpdate ${LANG_ENGLISH} "Athenaeum Server $OldVersion will be updated to ${VERSION} in:$\r$\n$OldDir$\r$\n$\r$\nThe port, the Base URL, the folders, the libraries, the accounts, the settings and the plugins are kept. The server is stopped for a moment and started again.$\r$\n$\r$\nClick Next to update."
LangString WelcomeUpdate ${LANG_FRENCH} "Athenaeum Server $OldVersion sera mis à jour vers la version ${VERSION} dans :$\r$\n$OldDir$\r$\n$\r$\nLe port, la Base URL, les dossiers, les bibliothèques, les comptes, les réglages et les plugins sont conservés. Le serveur est arrêté un instant puis relancé.$\r$\n$\r$\nCliquez sur Suivant pour mettre à jour."
LangString AskUpdate ${LANG_ENGLISH} "Athenaeum Server $OldVersion is already installed in:$\r$\n$OldDir$\r$\n$\r$\nUpdate it to version ${VERSION}?$\r$\n$\r$\nYes: update (settings, libraries and data are kept).$\r$\nNo: install again and choose the folder, the port and the other settings.$\r$\nCancel: quit."
LangString AskUpdate ${LANG_FRENCH} "Athenaeum Server $OldVersion est déjà installé dans :$\r$\n$OldDir$\r$\n$\r$\nLe mettre à jour vers la version ${VERSION} ?$\r$\n$\r$\nOui : mettre à jour (réglages, bibliothèques et données conservés).$\r$\nNon : réinstaller en choisissant le dossier, le port et les autres réglages.$\r$\nAnnuler : quitter."
LangString AskSame ${LANG_ENGLISH} "Athenaeum Server ${VERSION} is already installed in:$\r$\n$OldDir$\r$\n$\r$\nRepair it (copy the program files again, settings and data kept)?$\r$\n$\r$\nYes: repair.$\r$\nNo: install again with other settings.$\r$\nCancel: quit."
LangString AskSame ${LANG_FRENCH} "Athenaeum Server ${VERSION} est déjà installé dans :$\r$\n$OldDir$\r$\n$\r$\nLe réparer (recopier les fichiers du programme, réglages et données conservés) ?$\r$\n$\r$\nOui : réparer.$\r$\nNon : réinstaller avec d'autres réglages.$\r$\nAnnuler : quitter."
LangString AskDowngrade ${LANG_ENGLISH} "A newer version of Athenaeum Server ($OldVersion) is installed in:$\r$\n$OldDir$\r$\n$\r$\nInstall the older version ${VERSION} over it anyway? The database of a newer version may not open with an older one."
LangString AskDowngrade ${LANG_FRENCH} "Une version plus récente d'Athenaeum Server ($OldVersion) est installée dans :$\r$\n$OldDir$\r$\n$\r$\nInstaller quand même l'ancienne version ${VERSION} par-dessus ? La base d'une version plus récente peut ne pas s'ouvrir avec une plus ancienne."
LangString FromMsi ${LANG_ENGLISH} "This copy was installed with the .msi package. It will be removed first (settings and data are kept), then installed again by this installer."
LangString FromMsi ${LANG_FRENCH} "Cette copie a été installée avec le paquet .msi. Elle sera d'abord désinstallée (réglages et données conservés), puis réinstallée par ce programme."
LangString Need64 ${LANG_ENGLISH} "Athenaeum Server needs a 64-bit Windows (Windows 10, 11 or Server 2016 and later)."
LangString Need64 ${LANG_FRENCH} "Athenaeum Server demande un Windows 64 bits (Windows 10, 11 ou Server 2016 et plus récent)."
LangString ConfigTitle ${LANG_ENGLISH} "Server settings"
LangString ConfigTitle ${LANG_FRENCH} "Réglages du serveur"
LangString ConfigSub ${LANG_ENGLISH} "Where the server keeps its data, and how to reach it."
LangString ConfigSub ${LANG_FRENCH} "Où le serveur garde ses données, et comment le joindre."
LangString DataLabel ${LANG_ENGLISH} "Data folder (database, settings, plugins, covers, logs):"
LangString DataLabel ${LANG_FRENCH} "Dossier de données (base, réglages, plugins, couvertures, journaux) :"
LangString Browse ${LANG_ENGLISH} "Browse..."
LangString Browse ${LANG_FRENCH} "Parcourir..."
LangString DataHelp ${LANG_ENGLISH} "A fast local disk is best. A folder of an earlier install is reused as it is: its libraries, accounts and plugins come back."
LangString DataHelp ${LANG_FRENCH} "Un disque local rapide de préférence. Le dossier d'une installation précédente est réutilisé tel quel : ses bibliothèques, comptes et plugins reviennent."
LangString DataFound ${LANG_ENGLISH} "Data of an earlier Athenaeum Server found in this folder: it will be used."
LangString DataFound ${LANG_FRENCH} "Données d'un Athenaeum Server précédent trouvées dans ce dossier : elles seront utilisées."
LangString PortLabel ${LANG_ENGLISH} "HTTP port:"
LangString PortLabel ${LANG_FRENCH} "Port HTTP :"
LangString BaseLabel ${LANG_ENGLISH} "Base URL (optional, behind a reverse proxy):"
LangString BaseLabel ${LANG_FRENCH} "Base URL (facultatif, derrière un proxy) :"
LangString BaseHelp ${LANG_ENGLISH} "e.g. /srv: the server also answers under http://host:port/srv"
LangString BaseHelp ${LANG_FRENCH} "ex. /srv : le serveur répond aussi sous http://hôte:port/srv"
LangString OptService ${LANG_ENGLISH} "Run as a Windows service (starts with Windows, restarts after a crash)"
LangString OptService ${LANG_FRENCH} "Installer comme service Windows (démarre avec Windows, redémarre après un plantage)"
LangString OptFirewall ${LANG_ENGLISH} "Open the port in the Windows firewall for the local network"
LangString OptFirewall ${LANG_FRENCH} "Ouvrir le port dans le pare-feu Windows pour le réseau local"
LangString OptShortcut ${LANG_ENGLISH} "Start menu shortcuts"
LangString OptShortcut ${LANG_FRENCH} "Raccourcis dans le menu Démarrer"
LangString BadData ${LANG_ENGLISH} "Choose a full path for the data folder, e.g. C:\ProgramData\Athenaeum or D:\Athenaeum."
LangString BadData ${LANG_FRENCH} "Choisissez un chemin complet pour le dossier de données, par exemple C:\ProgramData\Athenaeum ou D:\Athenaeum."
LangString BadPort ${LANG_ENGLISH} "The port must be a number between 1 and 65535."
LangString BadPort ${LANG_FRENCH} "Le port doit être un nombre entre 1 et 65535."
LangString PortReserved ${LANG_ENGLISH} "Windows reserves ports $1 (Hyper-V, Docker Desktop or WSL), so port $Port cannot be used. Choose another one, e.g. 8200."
LangString PortReserved ${LANG_FRENCH} "Windows réserve les ports $1 (Hyper-V, Docker Desktop ou WSL) : le port $Port est inutilisable. Choisissez-en un autre, par exemple 8200."
LangString PortUsed ${LANG_ENGLISH} "Port $Port is already used by $1. Use it anyway?"
LangString PortUsed ${LANG_FRENCH} "Le port $Port est déjà utilisé par $1. L'utiliser quand même ?"
LangString Stopping ${LANG_ENGLISH} "Stopping Athenaeum Server..."
LangString Stopping ${LANG_FRENCH} "Arrêt d'Athenaeum Server..."
LangString RemovingMsi ${LANG_ENGLISH} "Removing the .msi copy (settings and data kept)..."
LangString RemovingMsi ${LANG_FRENCH} "Désinstallation de la copie .msi (réglages et données conservés)..."
LangString Configuring ${LANG_ENGLISH} "Configuring and starting the server..."
LangString Configuring ${LANG_FRENCH} "Configuration et démarrage du serveur..."
LangString OldFolder ${LANG_ENGLISH} "The former program folder $OldDir is no longer used; it can be deleted."
LangString OldFolder ${LANG_FRENCH} "L'ancien dossier du programme $OldDir n'est plus utilisé ; il peut être supprimé."
LangString ErrReserved ${LANG_ENGLISH} "The server is installed but cannot start: Windows reserves its port. Run this installer again, choose No to the update question and pick another port."
LangString ErrReserved ${LANG_FRENCH} "Le serveur est installé mais ne peut pas démarrer : Windows réserve son port. Relancez cet installateur, répondez Non à la mise à jour et choisissez un autre port."
LangString ErrStart ${LANG_ENGLISH} "The server is installed but did not answer after starting. What it reported is in:$\r$\n$APPDATA\Athenaeum Server\setup.log$\r$\n$APPDATA\Athenaeum Server\startup-error.txt"
LangString ErrStart ${LANG_FRENCH} "Le serveur est installé mais ne répond pas après le démarrage. Ce qu'il a signalé se trouve dans :$\r$\n$APPDATA\Athenaeum Server\setup.log$\r$\n$APPDATA\Athenaeum Server\startup-error.txt"
LangString ErrSetup ${LANG_ENGLISH} "The configuration step failed (code $SetupCode). Details: $APPDATA\Athenaeum Server\setup.log"
LangString ErrSetup ${LANG_FRENCH} "L'étape de configuration a échoué (code $SetupCode). Détails : $APPDATA\Athenaeum Server\setup.log"
LangString FinishTitle ${LANG_ENGLISH} "Athenaeum Server is ready"
LangString FinishTitle ${LANG_FRENCH} "Athenaeum Server est prêt"
LangString FinishOk ${LANG_ENGLISH} "Athenaeum Server ${VERSION} is installed and running.$\r$\n$\r$\nOn this computer: $Url$\r$\nFrom the network: replace localhost with this computer's name or IP address.$\r$\n$\r$\nThe owl next to the clock starts, stops and restarts the server. If you do not see it, click the ^ arrow."
LangString FinishOk ${LANG_FRENCH} "Athenaeum Server ${VERSION} est installé et en marche.$\r$\n$\r$\nSur cet ordinateur : $Url$\r$\nDepuis le réseau : remplacez localhost par le nom ou l'adresse IP de cet ordinateur.$\r$\n$\r$\nLa chouette près de l'horloge démarre, arrête et redémarre le serveur. Si vous ne la voyez pas, cliquez sur la flèche ^."
LangString FinishWarn ${LANG_ENGLISH} "Athenaeum Server ${VERSION} is installed, but the server is not answering yet. See $APPDATA\Athenaeum Server\setup.log."
LangString FinishWarn ${LANG_FRENCH} "Athenaeum Server ${VERSION} est installé, mais le serveur ne répond pas encore. Voir $APPDATA\Athenaeum Server\setup.log."
LangString FinishNoService ${LANG_ENGLISH} "Athenaeum Server ${VERSION} is installed. Start it with the Start menu shortcut, then open $Url"
LangString FinishNoService ${LANG_FRENCH} "Athenaeum Server ${VERSION} est installé. Démarrez-le avec le raccourci du menu Démarrer, puis ouvrez $Url"
LangString OpenBrowser ${LANG_ENGLISH} "Open Athenaeum in the browser"
LangString OpenBrowser ${LANG_FRENCH} "Ouvrir Athenaeum dans le navigateur"
LangString ShortcutStart ${LANG_ENGLISH} "Start Athenaeum Server"
LangString ShortcutStart ${LANG_FRENCH} "Démarrer Athenaeum Server"
LangString ShortcutTray ${LANG_ENGLISH} "Start, stop, restart (icon next to the clock)"
LangString ShortcutTray ${LANG_FRENCH} "Démarrer, arrêter, redémarrer (icône près de l'horloge)"
LangString ShortcutUninstall ${LANG_ENGLISH} "Uninstall Athenaeum Server"
LangString ShortcutUninstall ${LANG_FRENCH} "Désinstaller Athenaeum Server"
LangString AskPurge ${LANG_ENGLISH} "Also delete the server's data (libraries, accounts, settings, plugins, covers)?$\r$\n$\r$\nYes: delete everything.$\r$\nNo: remove the program only (recommended: installing again brings everything back).$\r$\nCancel: do nothing."
LangString AskPurge ${LANG_FRENCH} "Supprimer aussi les données du serveur (bibliothèques, comptes, réglages, plugins, couvertures) ?$\r$\n$\r$\nOui : tout supprimer.$\r$\nNon : désinstaller le programme seulement (recommandé : une réinstallation retrouve tout).$\r$\nAnnuler : ne rien faire."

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
  ${NSD_CreateLabel} 0 46u 100% 10u ""
  Pop $hDataNote
  SetCtlColors $hDataNote 0x2E7D32 transparent

  ${NSD_CreateLabel} 0 62u 30% 10u "$(PortLabel)"
  Pop $0
  ${NSD_CreateNumber} 0 74u 22% 13u "$Port"
  Pop $hPort
  ${NSD_CreateLabel} 34% 62u 66% 10u "$(BaseLabel)"
  Pop $0
  ${NSD_CreateText} 34% 74u 40% 13u "$BaseUrl"
  Pop $hBase
  ${NSD_CreateLabel} 34% 89u 66% 10u "$(BaseHelp)"
  Pop $0

  ${NSD_CreateCheckbox} 0 106u 100% 11u "$(OptService)"
  Pop $hService
  ${If} $OptService == 1
    ${NSD_Check} $hService
  ${EndIf}
  ${NSD_CreateCheckbox} 0 119u 100% 11u "$(OptFirewall)"
  Pop $hFirewall
  ${If} $OptFirewall == 1
    ${NSD_Check} $hFirewall
  ${EndIf}
  ${NSD_CreateCheckbox} 0 132u 100% 11u "$(OptShortcut)"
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

  ; Shortcuts.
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
