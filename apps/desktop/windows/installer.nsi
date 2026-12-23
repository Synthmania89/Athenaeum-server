; Athenaeum for Windows: installer for one person, no administrator rights.
;   makensis -DVERSION=1.0.0 -DSRC=<folder with athenaeum.exe> -DOUTFILE=<setup.exe> installer.nsi
; Quiet: /S. Uninstall quiet: Uninstall.exe /S (keeps the list of servers and the sign-in).
Unicode true
!include MUI2.nsh
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh

!define APP "Athenaeum"
!define ID "io.github.synthmania89.athenaeum"
!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${ID}"

Name "${APP}"
OutFile "${OUTFILE}"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\Athenaeum"
InstallDirRegKey HKCU "Software\${ID}" "InstallDir"
SetCompressor /SOLID lzma
ManifestDPIAware true
BrandingText "Athenaeum ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "${APP}"
VIAddVersionKey FileDescription "Athenaeum"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey ProductVersion "${VERSION}"
VIAddVersionKey LegalCopyright "Built by Synthmania and Nyx"

!define MUI_ICON "..\icons\icon.ico"
!define MUI_UNICON "..\icons\icon.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\athenaeum.exe"
!define MUI_FINISHPAGE_RUN_TEXT "$(RunNow)"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(DesktopIcon)"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION DesktopShortcut
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_LANGUAGE "Spanish"
!insertmacro MUI_LANGUAGE "Italian"
!insertmacro MUI_LANGUAGE "PortugueseBR"
!insertmacro MUI_LANGUAGE "German"
!insertmacro MUI_LANGUAGE "Russian"
!insertmacro MUI_LANGUAGE "Japanese"
!insertmacro MUI_LANGUAGE "Arabic"

LangString RunNow ${LANG_ENGLISH} "Open Athenaeum"
LangString RunNow ${LANG_FRENCH} "Ouvrir Athenaeum"
LangString RunNow ${LANG_SPANISH} "Abrir Athenaeum"
LangString RunNow ${LANG_ITALIAN} "Apri Athenaeum"
LangString RunNow ${LANG_PORTUGUESEBR} "Abrir o Athenaeum"
LangString RunNow ${LANG_GERMAN} "Athenaeum öffnen"
LangString RunNow ${LANG_RUSSIAN} "Открыть Athenaeum"
LangString RunNow ${LANG_JAPANESE} "Athenaeumを開く"
LangString RunNow ${LANG_ARABIC} "فتح Athenaeum"
LangString DesktopIcon ${LANG_ENGLISH} "Put an icon on the desktop"
LangString DesktopIcon ${LANG_FRENCH} "Mettre une icône sur le bureau"
LangString DesktopIcon ${LANG_SPANISH} "Poner un icono en el escritorio"
LangString DesktopIcon ${LANG_ITALIAN} "Metti un'icona sul desktop"
LangString DesktopIcon ${LANG_PORTUGUESEBR} "Colocar um ícone na área de trabalho"
LangString DesktopIcon ${LANG_GERMAN} "Symbol auf den Desktop legen"
LangString DesktopIcon ${LANG_RUSSIAN} "Поместить значок на рабочий стол"
LangString DesktopIcon ${LANG_JAPANESE} "デスクトップにアイコンを置く"
LangString DesktopIcon ${LANG_ARABIC} "وضع أيقونة على سطح المكتب"
LangString Need64 ${LANG_ENGLISH} "Athenaeum needs 64-bit Windows 10 or later."
LangString Need64 ${LANG_FRENCH} "Athenaeum demande Windows 10 ou plus récent, en 64 bits."
LangString Need64 ${LANG_SPANISH} "Athenaeum necesita Windows 10 o posterior de 64 bits."
LangString Need64 ${LANG_ITALIAN} "Athenaeum richiede Windows 10 o successivo a 64 bit."
LangString Need64 ${LANG_PORTUGUESEBR} "O Athenaeum precisa do Windows 10 ou mais novo, de 64 bits."
LangString Need64 ${LANG_GERMAN} "Athenaeum braucht Windows 10 oder neuer in 64 Bit."
LangString Need64 ${LANG_RUSSIAN} "Athenaeum нужна 64-разрядная Windows 10 или новее."
LangString Need64 ${LANG_JAPANESE} "Athenaeumには64ビットのWindows 10以降が必要です。"
LangString Need64 ${LANG_ARABIC} "يحتاج Athenaeum إلى Windows 10 أو أحدث بنظام 64 بت."
LangString GetWebView ${LANG_ENGLISH} "Installing Microsoft Edge WebView2 (needed to show the pages)..."
LangString GetWebView ${LANG_FRENCH} "Installation de Microsoft Edge WebView2 (nécessaire pour afficher les pages)..."
LangString GetWebView ${LANG_SPANISH} "Instalando Microsoft Edge WebView2 (necesario para mostrar las páginas)..."
LangString GetWebView ${LANG_ITALIAN} "Installazione di Microsoft Edge WebView2 (serve per mostrare le pagine)..."
LangString GetWebView ${LANG_PORTUGUESEBR} "Instalando o Microsoft Edge WebView2 (necessário para mostrar as páginas)..."
LangString GetWebView ${LANG_GERMAN} "Microsoft Edge WebView2 wird installiert (nötig, um die Seiten anzuzeigen)..."
LangString GetWebView ${LANG_RUSSIAN} "Устанавливается Microsoft Edge WebView2 (нужен для показа страниц)..."
LangString GetWebView ${LANG_JAPANESE} "Microsoft Edge WebView2をインストールしています（ページの表示に必要です）..."
LangString GetWebView ${LANG_ARABIC} "جارٍ تثبيت Microsoft Edge WebView2 (لازم لعرض الصفحات)..."
LangString NoWebView ${LANG_ENGLISH} "Microsoft Edge WebView2 could not be installed. Athenaeum needs it: get it from microsoft.com/edge/webview2, then open Athenaeum."
LangString NoWebView ${LANG_FRENCH} "Microsoft Edge WebView2 n'a pas pu être installé. Athenaeum en a besoin : prenez-le sur microsoft.com/edge/webview2, puis ouvrez Athenaeum."
LangString NoWebView ${LANG_SPANISH} "No se ha podido instalar Microsoft Edge WebView2. Athenaeum lo necesita: descárgalo de microsoft.com/edge/webview2 y abre Athenaeum después."
LangString NoWebView ${LANG_ITALIAN} "Non è stato possibile installare Microsoft Edge WebView2. Athenaeum ne ha bisogno: scaricalo da microsoft.com/edge/webview2, poi apri Athenaeum."
LangString NoWebView ${LANG_PORTUGUESEBR} "Não foi possível instalar o Microsoft Edge WebView2. O Athenaeum precisa dele: baixe em microsoft.com/edge/webview2 e depois abra o Athenaeum."
LangString NoWebView ${LANG_GERMAN} "Microsoft Edge WebView2 konnte nicht installiert werden. Athenaeum braucht es: Hole es von microsoft.com/edge/webview2 und öffne dann Athenaeum."
LangString NoWebView ${LANG_RUSSIAN} "Не удалось установить Microsoft Edge WebView2. Он нужен Athenaeum: скачайте его с microsoft.com/edge/webview2 и затем откройте Athenaeum."
LangString NoWebView ${LANG_JAPANESE} "Microsoft Edge WebView2をインストールできませんでした。Athenaeumに必要なものです。microsoft.com/edge/webview2 から入手してからAthenaeumを開いてください。"
LangString NoWebView ${LANG_ARABIC} "تعذّر تثبيت Microsoft Edge WebView2. يحتاج إليه Athenaeum: احصل عليه من microsoft.com/edge/webview2 ثم افتح Athenaeum."
LangString RemoveData ${LANG_ENGLISH} "Also remove your list of servers and your sign-in on this computer?"
LangString RemoveData ${LANG_FRENCH} "Effacer aussi votre liste de serveurs et votre connexion sur cet ordinateur ?"
LangString RemoveData ${LANG_SPANISH} "¿Quitar también tu lista de servidores y tu inicio de sesión de este equipo?"
LangString RemoveData ${LANG_ITALIAN} "Eliminare anche l'elenco dei server e il tuo accesso da questo computer?"
LangString RemoveData ${LANG_PORTUGUESEBR} "Remover também a sua lista de servidores e o seu acesso neste computador?"
LangString RemoveData ${LANG_GERMAN} "Auch deine Serverliste und deine Anmeldung auf diesem Computer entfernen?"
LangString RemoveData ${LANG_RUSSIAN} "Удалить с этого компьютера и список серверов, и данные входа?"
LangString RemoveData ${LANG_JAPANESE} "このコンピューターのサーバー一覧とサインイン情報も削除しますか？"
LangString RemoveData ${LANG_ARABIC} "هل تريد أيضًا إزالة قائمة خوادمك وتسجيل دخولك من هذا الحاسوب؟"

Function DesktopShortcut
  CreateShortcut "$DESKTOP\Athenaeum.lnk" "$INSTDIR\athenaeum.exe"
FunctionEnd

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "$(Need64)" /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

; $0 = version of WebView2, empty when it is missing.
!macro FindWebView
  StrCpy $0 ""
  ReadRegStr $0 HKLM "SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  ${If} $0 == ""
  ${OrIf} $0 == "0.0.0.0"
    ReadRegStr $0 HKCU "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  ${EndIf}
  ${If} $0 == "0.0.0.0"
    StrCpy $0 ""
  ${EndIf}
!macroend

Section
  ; An update while it is open: close it, the settings are on disk already.
  ReadEnvStr $2 "USERNAME"
  nsExec::Exec 'taskkill /IM athenaeum.exe /F /FI "USERNAME eq $2"'
  Pop $1
  Sleep 400
  SetOutPath "$INSTDIR"
  File "${SRC}\athenaeum.exe"
  File /nonfatal "${SRC}\WebView2Loader.dll"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Athenaeum.lnk" "$INSTDIR\athenaeum.exe"
  WriteRegStr HKCU "Software\${ID}" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNKEY}" "DisplayIcon" "$INSTDIR\athenaeum.exe"
  WriteRegStr HKCU "${UNKEY}" "Publisher" "Synthmania"
  WriteRegStr HKCU "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNKEY}" "NoRepair" 1

  ; Part of Windows 11, and of nearly every Windows 10: only downloaded when it is really missing.
  !insertmacro FindWebView
  ${If} $0 == ""
    DetailPrint "$(GetWebView)"
    nsExec::ExecToLog `powershell -NoProfile -ExecutionPolicy Bypass -Command "[Net.ServicePointManager]::SecurityProtocol='Tls12'; $$ProgressPreference='SilentlyContinue'; $$f=Join-Path $$env:TEMP 'MicrosoftEdgeWebview2Setup.exe'; Invoke-WebRequest -UseBasicParsing 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $$f; if((Get-AuthenticodeSignature $$f).Status -ne 'Valid'){exit 1}; Start-Process $$f '/silent /install' -Wait"`
    Pop $1
    !insertmacro FindWebView
    ${If} $0 == ""
      MessageBox MB_ICONEXCLAMATION "$(NoWebView)" /SD IDOK
    ${EndIf}
  ${EndIf}
SectionEnd

Section Uninstall
  ReadEnvStr $2 "USERNAME"
  nsExec::Exec 'taskkill /IM athenaeum.exe /F /FI "USERNAME eq $2"'
  Pop $1
  Sleep 400
  Delete "$INSTDIR\athenaeum.exe"
  Delete "$INSTDIR\WebView2Loader.dll"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Athenaeum.lnk"
  Delete "$DESKTOP\Athenaeum.lnk"
  DeleteRegKey HKCU "${UNKEY}"
  DeleteRegKey HKCU "Software\${ID}"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Athenaeum"
  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "$(RemoveData)" /SD IDNO IDNO keep
    RMDir /r "$APPDATA\${ID}"
    RMDir /r "$LOCALAPPDATA\${ID}"
  keep:
SectionEnd
