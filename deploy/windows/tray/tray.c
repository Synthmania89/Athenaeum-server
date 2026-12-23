/*
 * Athenaeum Server, the icon next to the clock (Windows).
 *
 * Opens Athenaeum in the browser; starts, stops and restarts the server; says when it stops. The server is the Windows service
 * "AthenaeumServer", or the program itself when it was installed without the service. The icon runs with the rights of the
 * person signed in: when Windows wants an administrator to touch the service, it asks (the usual blue window).
 *
 *   AthenaeumTray.exe                      the icon
 *   AthenaeumTray.exe --at-sign-in         the same, started by Windows: does nothing for who turned it off in the menu
 *   AthenaeumTray.exe --quit               closes the icon of this session (used by the installers)
 *   AthenaeumTray.exe --start|--stop|--restart   does it and leaves: 0 done, 5 not allowed, 1 failed
 *
 * Plain C and the Windows API, so that it weighs next to nothing: see build.sh.
 */
#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#define _WIN32_WINNT 0x0A00
#define WINVER 0x0A00
#include <windows.h>
#include <windowsx.h>
#include <shellapi.h>
#include <shlwapi.h>
#include <commctrl.h>
#include <tlhelp32.h>
#include <strsafe.h>
#include "resource.h"

#define SERVICE L"AthenaeumServer"
#define PROGRAM L"AthenaeumServer.exe"
#define CLASSNAME L"AthenaeumTrayWindow"
#define REGKEY L"Software\\Athenaeum Server"
#define WM_ICON (WM_APP + 1)
#define WM_HELLO (WM_APP + 2)
#define WM_DONE (WM_APP + 3)

enum { M_OPEN = 100, M_START, M_STOP, M_RESTART, M_DATA, M_LOGS, M_SIGNIN, M_QUIT };
typedef enum { UNKNOWN, STOPPED, BUSY, RUNNING, MISSING } State;
enum { DO_START = 1, DO_STOP, DO_RESTART };
enum { DONE = 0, FAILED = 1, DENIED = 5, CANCELLED = 6 };

enum { T_OPEN, T_START, T_STOP, T_RESTART, T_DATA, T_LOGS, T_SIGNIN, T_QUIT, T_RUNNING, T_STOPPED, T_BUSY, T_MISSING,
       T_NOW_RUNNING, T_NOW_STOPPED, T_HELLO, T_FAILED, T_CLICK, T_COUNT };
static const WCHAR *EN[T_COUNT] = {
    L"Open Athenaeum", L"Start the server", L"Stop the server", L"Restart the server", L"Open the data folder", L"Open the logs",
    L"Show this icon when Windows starts", L"Hide this icon (the server keeps running)", L"running", L"stopped", L"one moment...", L"not found on this computer",
    L"The server is running.", L"The server has stopped. Nobody can read or listen until it is started again.",
    L"I am here. Right-click the owl to start, stop or restart the server.", L"Windows could not do it. The logs may say why.", L"Double-click to open Athenaeum." };
static const WCHAR *FR[T_COUNT] = {
    L"Ouvrir Athenaeum", L"D\u00e9marrer le serveur", L"Arr\u00eater le serveur", L"Red\u00e9marrer le serveur", L"Ouvrir le dossier de donn\u00e9es", L"Ouvrir les journaux",
    L"Afficher cette ic\u00f4ne au d\u00e9marrage de Windows", L"Masquer cette ic\u00f4ne (le serveur continue)", L"en marche", L"arr\u00eat\u00e9", L"un instant...", L"introuvable sur cet ordinateur",
    L"Le serveur est en marche.", L"Le serveur est arr\u00eat\u00e9. Plus personne ne peut lire ni \u00e9couter jusqu\u2019\u00e0 ce qu\u2019il soit relanc\u00e9.",
    L"Je suis ici. Clic droit sur la chouette pour d\u00e9marrer, arr\u00eater ou red\u00e9marrer le serveur.", L"Windows n\u2019a pas pu le faire. Les journaux disent peut-\u00eatre pourquoi.", L"Double-clic pour ouvrir Athenaeum." };
static const WCHAR **T = EN;

static HINSTANCE app;
static HWND window;
static NOTIFYICONDATAW tray;
static UINT taskbarCreated;
static State state = UNKNOWN;
static volatile LONG working; /* a start, stop or restart is under way */
static ULONGLONG stoppedAt;   /* when it stopped without being asked here */
static BOOL shown;            /* the taskbar has the icon */
static HICON icons[3];        /* running, busy, stopped */
static WCHAR folder[MAX_PATH];

/* ------------------------------------------------------------------ the server */

static BOOL Setting(const WCHAR *name, WCHAR *value, DWORD count) {
    DWORD size = count * sizeof(WCHAR);
    value[0] = 0;
    return RegGetValueW(HKEY_LOCAL_MACHINE, REGKEY, name, RRF_RT_REG_SZ | RRF_SUBKEY_WOW6464KEY, NULL, value, &size) == ERROR_SUCCESS && value[0];
}

/* The server program next to this one, when it was installed without the service. */
static DWORD ServerProcess(void) {
    DWORD id = 0;
    PROCESSENTRY32W p = { sizeof p };
    HANDLE all = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (all == INVALID_HANDLE_VALUE) return 0;
    if (Process32FirstW(all, &p)) do { if (!lstrcmpiW(p.szExeFile, PROGRAM)) id = p.th32ProcessID; } while (!id && Process32NextW(all, &p));
    CloseHandle(all);
    return id;
}

static State Look(BOOL *service) {
    State s = MISSING;
    SC_HANDLE m = OpenSCManagerW(NULL, NULL, SC_MANAGER_CONNECT), h = m ? OpenServiceW(m, SERVICE, SERVICE_QUERY_STATUS) : NULL;
    SERVICE_STATUS st;
    if (service) *service = h != NULL;
    if (h) {
        if (QueryServiceStatus(h, &st)) s = st.dwCurrentState == SERVICE_RUNNING ? RUNNING : st.dwCurrentState == SERVICE_STOPPED ? STOPPED : BUSY;
        CloseServiceHandle(h);
    } else {
        WCHAR exe[MAX_PATH];
        PathCombineW(exe, folder, PROGRAM);
        s = ServerProcess() ? RUNNING : PathFileExistsW(exe) ? STOPPED : MISSING;
    }
    if (m) CloseServiceHandle(m);
    return s;
}

static BOOL WaitFor(SC_HANDLE h, DWORD wanted, DWORD seconds) {
    SERVICE_STATUS st;
    for (DWORD i = 0; i < seconds * 4; i++) {
        if (!QueryServiceStatus(h, &st)) return FALSE;
        if (st.dwCurrentState == wanted) return TRUE;
        if (wanted == SERVICE_RUNNING && i > 8 && st.dwCurrentState == SERVICE_STOPPED) return FALSE;
        Sleep(250);
    }
    return FALSE;
}

static int DoService(int what) {
    int result = FAILED;
    SERVICE_STATUS st;
    SC_HANDLE m = OpenSCManagerW(NULL, NULL, SC_MANAGER_CONNECT);
    SC_HANDLE h = m ? OpenServiceW(m, SERVICE, SERVICE_QUERY_STATUS | SERVICE_START | SERVICE_STOP) : NULL;
    if (!h) result = GetLastError() == ERROR_ACCESS_DENIED ? DENIED : FAILED;
    else {
        BOOL ok = TRUE;
        /* A service that is just starting takes no orders. */
        if (QueryServiceStatus(h, &st) && st.dwCurrentState == SERVICE_START_PENDING) WaitFor(h, SERVICE_RUNNING, 60);
        if (what != DO_START && QueryServiceStatus(h, &st) && st.dwCurrentState != SERVICE_STOPPED) {
            ok = ControlService(h, SERVICE_CONTROL_STOP, &st) || GetLastError() == ERROR_SERVICE_NOT_ACTIVE || GetLastError() == ERROR_SERVICE_CANNOT_ACCEPT_CTRL;
            ok = ok && WaitFor(h, SERVICE_STOPPED, 90);
        }
        if (ok && what != DO_STOP) {
            ok = StartServiceW(h, 0, NULL) || GetLastError() == ERROR_SERVICE_ALREADY_RUNNING;
            ok = ok && WaitFor(h, SERVICE_RUNNING, 90);
        }
        result = ok ? DONE : FAILED;
        CloseServiceHandle(h);
    }
    if (m) CloseServiceHandle(m);
    return result;
}

static BOOL Launch(const WCHAR *arguments) {
    WCHAR exe[MAX_PATH], line[MAX_PATH + 64];
    STARTUPINFOW si = { sizeof si };
    PROCESS_INFORMATION pi;
    PathCombineW(exe, folder, PROGRAM);
    StringCchPrintfW(line, ARRAYSIZE(line), L"\"%s\" %s", exe, arguments);
    if (!CreateProcessW(exe, line, NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, folder, &si, &pi)) return FALSE;
    CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
    return TRUE;
}

static int DoProgram(int what) {
    DWORD id = ServerProcess();
    if (what != DO_START && id) {
        HANDLE p = OpenProcess(PROCESS_TERMINATE | SYNCHRONIZE, FALSE, id);
        if (!p) return GetLastError() == ERROR_ACCESS_DENIED ? DENIED : FAILED;
        TerminateProcess(p, 0);
        WaitForSingleObject(p, 15000);
        CloseHandle(p);
        id = 0;
    }
    if (what == DO_STOP || id) return DONE;
    return Launch(L"") ? DONE : FAILED;
}

static int Do(int what) {
    BOOL service;
    Look(&service);
    return service ? DoService(what) : DoProgram(what);
}

/* Away from the window, which stays alive. Asks Windows for an administrator only when it has to. */
static DWORD WINAPI Work(void *arg) {
    int what = (int)(INT_PTR)arg, result = Do(what);
    if (result == DENIED) {
        WCHAR self[MAX_PATH];
        SHELLEXECUTEINFOW x = { sizeof x };
        DWORD code = FAILED;
        GetModuleFileNameW(NULL, self, MAX_PATH);
        x.fMask = SEE_MASK_NOCLOSEPROCESS | SEE_MASK_NOASYNC;
        x.lpVerb = L"runas"; x.lpFile = self; x.nShow = SW_HIDE;
        x.lpParameters = what == DO_START ? L"--start" : what == DO_STOP ? L"--stop" : L"--restart";
        CoInitializeEx(NULL, COINIT_APARTMENTTHREADED | COINIT_DISABLE_OLE1DDE);
        if (ShellExecuteExW(&x) && x.hProcess) { WaitForSingleObject(x.hProcess, INFINITE); GetExitCodeProcess(x.hProcess, &code); CloseHandle(x.hProcess); }
        else if (GetLastError() == ERROR_CANCELLED) code = CANCELLED;
        CoUninitialize();
        result = (int)code;
    }
    PostMessageW(window, WM_DONE, (WPARAM)what, result);
    return 0;
}

/* ------------------------------------------------------------------ the icon */

static HICON SmallIcon(int id) {
    HICON h = NULL;
    if (FAILED(LoadIconMetric(app, MAKEINTRESOURCEW(id), LIM_SMALL, &h)))
        h = LoadImageW(app, MAKEINTRESOURCEW(id), IMAGE_ICON, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), 0);
    return h;
}
static const WCHAR *Word(State s) { return T[s == RUNNING ? T_RUNNING : s == STOPPED ? T_STOPPED : s == MISSING ? T_MISSING : T_BUSY]; }

static void Fill(State s) {
    tray.hIcon = icons[s == RUNNING ? 0 : s == STOPPED || s == MISSING ? 2 : 1];
    StringCchPrintfW(tray.szTip, ARRAYSIZE(tray.szTip), L"Athenaeum Server: %s\n%s", Word(s), T[T_CLICK]);
}
static void Say(const WCHAR *text, DWORD flags) {
    tray.uFlags = NIF_INFO | NIF_SHOWTIP;
    StringCchCopyW(tray.szInfoTitle, ARRAYSIZE(tray.szInfoTitle), L"Athenaeum Server");
    StringCchCopyW(tray.szInfo, ARRAYSIZE(tray.szInfo), text);
    tray.dwInfoFlags = flags;
    Shell_NotifyIconW(NIM_MODIFY, &tray);
    tray.szInfo[0] = 0;
}
static void Add(void) {
    Fill(state);
    tray.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
    shown = Shell_NotifyIconW(NIM_ADD, &tray);
    if (!shown) return; /* no taskbar yet, just after signing in: tried again with the next look */
    tray.uVersion = NOTIFYICON_VERSION_4;
    Shell_NotifyIconW(NIM_SETVERSION, &tray);
}
static void Refresh(void) {
    State now = working ? BUSY : Look(NULL), before = state;
    /* Said after a while only: a restart from the dashboard, or an update, also stops the service for a moment. */
    if (now != STOPPED) { if (now == RUNNING || working) stoppedAt = 0; }
    else if (before == RUNNING) stoppedAt = GetTickCount64();
    else if (stoppedAt && GetTickCount64() - stoppedAt > 20000) { stoppedAt = 0; Say(T[T_NOW_STOPPED], NIIF_WARNING | NIIF_RESPECT_QUIET_TIME); }
    if (now == before) { if (!shown) Add(); return; }
    state = now;
    Fill(now);
    tray.uFlags = NIF_ICON | NIF_TIP | NIF_SHOWTIP;
    if (!Shell_NotifyIconW(NIM_MODIFY, &tray)) Add();
}

/* ------------------------------------------------------------------ the menu */

static BOOL AtSignIn(void) {
    DWORD v = 1, size = sizeof v;
    RegGetValueW(HKEY_CURRENT_USER, REGKEY, L"TrayAtSignIn", RRF_RT_REG_DWORD, NULL, &v, &size);
    return v != 0;
}
static BOOL Elevated(void) {
    HANDLE t; TOKEN_ELEVATION e = { 0 }; DWORD n;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &t)) return FALSE;
    GetTokenInformation(t, TokenElevation, &e, sizeof e, &n);
    CloseHandle(t);
    return e.TokenIsElevated;
}
/* The shield of Windows, in front of what will ask for an administrator. */
static HBITMAP Shield(void) {
    static HBITMAP b;
    SHSTOCKICONINFO info = { sizeof info };
    int w = GetSystemMetrics(SM_CXSMICON), h = GetSystemMetrics(SM_CYSMICON);
    BITMAPINFO bi = { { sizeof(BITMAPINFOHEADER), w, h, 1, 32, BI_RGB, 0, 0, 0, 0, 0 } };
    void *bits;
    HDC dc;
    if (b || FAILED(SHGetStockIconInfo(SIID_SHIELD, SHGSI_ICON | SHGSI_SMALLICON, &info))) return b;
    dc = CreateCompatibleDC(NULL);
    b = CreateDIBSection(dc, &bi, DIB_RGB_COLORS, &bits, NULL, 0);
    if (b) { HGDIOBJ old = SelectObject(dc, b); DrawIconEx(dc, 0, 0, info.hIcon, w, h, 0, NULL, DI_NORMAL); SelectObject(dc, old); }
    DeleteDC(dc);
    DestroyIcon(info.hIcon);
    return b;
}
static void Item(HMENU m, UINT id, int text, BOOL on) { AppendMenuW(m, MF_STRING | (on ? 0 : MF_GRAYED), id, T[text]); }

static void Menu(int x, int y) {
    WCHAR line[160], version[32];
    BOOL service;
    HMENU m = CreatePopupMenu();
    Refresh();
    Look(&service);
    Setting(L"Version", version, ARRAYSIZE(version));
    StringCchPrintfW(line, ARRAYSIZE(line), L"Athenaeum Server %s: %s", version, Word(state));
    AppendMenuW(m, MF_STRING | MF_GRAYED, 0, line);
    Item(m, M_OPEN, T_OPEN, state == RUNNING);
    AppendMenuW(m, MF_SEPARATOR, 0, NULL);
    Item(m, M_START, T_START, state == STOPPED);
    Item(m, M_STOP, T_STOP, state == RUNNING);
    Item(m, M_RESTART, T_RESTART, state == RUNNING);
    AppendMenuW(m, MF_SEPARATOR, 0, NULL);
    Item(m, M_DATA, T_DATA, TRUE);
    Item(m, M_LOGS, T_LOGS, TRUE);
    AppendMenuW(m, MF_SEPARATOR, 0, NULL);
    AppendMenuW(m, MF_STRING | (AtSignIn() ? MF_CHECKED : 0), M_SIGNIN, T[T_SIGNIN]);
    Item(m, M_QUIT, T_QUIT, TRUE);
    SetMenuDefaultItem(m, M_OPEN, FALSE);
    if (service && !Elevated()) for (UINT id = M_START; id <= M_RESTART; id++) {
        MENUITEMINFOW i = { sizeof i };
        i.fMask = MIIM_BITMAP; i.hbmpItem = Shield();
        if (i.hbmpItem) SetMenuItemInfoW(m, id, FALSE, &i);
    }
    SetForegroundWindow(window); /* else the menu stays open when one clicks elsewhere */
    TrackPopupMenuEx(m, TPM_RIGHTBUTTON | (GetSystemMetrics(SM_MENUDROPALIGNMENT) ? TPM_RIGHTALIGN : TPM_LEFTALIGN), x, y, window, NULL);
    PostMessageW(window, WM_NULL, 0, 0);
    DestroyMenu(m);
}

static void OpenFolder(const WCHAR *sub) {
    WCHAR data[MAX_PATH], path[MAX_PATH];
    if (!Setting(L"DataDir", data, MAX_PATH)) return;
    PathCombineW(path, data, sub);
    if (!PathFileExistsW(path)) StringCchCopyW(path, MAX_PATH, data);
    ShellExecuteW(window, L"open", path, NULL, NULL, SW_SHOWNORMAL);
}

static void Ask(int what) {
    HANDLE t;
    if (InterlockedCompareExchange(&working, 1, 0)) return;
    Refresh();
    t = CreateThread(NULL, 0, Work, (void *)(INT_PTR)what, 0, NULL);
    if (t) CloseHandle(t); else working = 0;
}

static LRESULT CALLBACK Proc(HWND w, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg == taskbarCreated && msg) { Add(); return 0; } /* Explorer started again */
    switch (msg) {
    case WM_ICON:
        switch (LOWORD(lp)) {
        case WM_LBUTTONDBLCLK: if (Look(NULL) == RUNNING) Launch(L"open"); else Menu(GET_X_LPARAM(wp), GET_Y_LPARAM(wp)); break;
        case NIN_KEYSELECT: case WM_CONTEXTMENU: Menu(GET_X_LPARAM(wp), GET_Y_LPARAM(wp)); break;
        }
        return 0;
    case WM_COMMAND:
        switch (LOWORD(wp)) {
        case M_OPEN: Launch(L"open"); break; /* the server knows its own port and address */
        case M_START: Ask(DO_START); break;
        case M_STOP: Ask(DO_STOP); break;
        case M_RESTART: Ask(DO_RESTART); break;
        case M_DATA: OpenFolder(L""); break;
        case M_LOGS: OpenFolder(L"logs"); break;
        case M_SIGNIN: { DWORD v = !AtSignIn(); RegSetKeyValueW(HKEY_CURRENT_USER, REGKEY, L"TrayAtSignIn", REG_DWORD, &v, sizeof v); break; }
        case M_QUIT: DestroyWindow(w); break;
        }
        return 0;
    case WM_DONE:
        working = 0;
        state = BUSY; /* what was asked is said once, below */
        Refresh();
        if (lp == DONE) Say(T[wp == DO_STOP ? T_NOW_STOPPED : T_NOW_RUNNING], NIIF_USER | NIIF_RESPECT_QUIET_TIME);
        else if (lp != CANCELLED) Say(T[T_FAILED], NIIF_ERROR);
        return 0;
    case WM_HELLO: Say(T[T_HELLO], NIIF_USER); return 0;
    case WM_TIMER: Refresh(); return 0;
    case WM_CLOSE: DestroyWindow(w); return 0;
    case WM_DPICHANGED: case WM_DISPLAYCHANGE:
        for (int i = 0; i < 3; i++) { HICON old = icons[i]; icons[i] = SmallIcon(IDI_RUNNING + i); if (old) DestroyIcon(old); }
        Fill(state); tray.uFlags = NIF_ICON; Shell_NotifyIconW(NIM_MODIFY, &tray);
        return 0;
    case WM_DESTROY: Shell_NotifyIconW(NIM_DELETE, &tray); PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(w, msg, wp, lp);
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE none, PWSTR line, int show) {
    WNDCLASSW c = { 0 };
    MSG msg;
    HWND other;
    (void)none; (void)show;
    app = instance;
    GetModuleFileNameW(NULL, folder, MAX_PATH);
    PathRemoveFileSpecW(folder);
    if (PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_FRENCH) T = FR;

    if (StrStrIW(line, L"--start")) return Do(DO_START);
    if (StrStrIW(line, L"--stop")) return Do(DO_STOP);
    if (StrStrIW(line, L"--restart")) return Do(DO_RESTART);

    other = FindWindowW(CLASSNAME, NULL);
    if (StrStrIW(line, L"--quit")) {
        if (!other) return 0;
        PostMessageW(other, WM_CLOSE, 0, 0);
        for (int i = 0; i < 40 && IsWindow(other); i++) Sleep(100);
        return IsWindow(other) ? 1 : 0;
    }
    if (StrStrIW(line, L"--at-sign-in") && !AtSignIn()) return 0;
    CreateMutexW(NULL, FALSE, L"Local\\AthenaeumTray");
    if (GetLastError() == ERROR_ALREADY_EXISTS) { if (other) PostMessageW(other, WM_HELLO, 0, 0); return 0; }

    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    for (int i = 0; i < 3; i++) icons[i] = SmallIcon(IDI_RUNNING + i);
    c.lpfnWndProc = Proc; c.hInstance = app; c.lpszClassName = CLASSNAME; c.hIcon = icons[0];
    RegisterClassW(&c);
    taskbarCreated = RegisterWindowMessageW(L"TaskbarCreated");
    /* A real window, never shown: only those are told that Explorer started again. */
    window = CreateWindowExW(WS_EX_TOOLWINDOW, CLASSNAME, L"Athenaeum Server", WS_POPUP, 0, 0, 0, 0, NULL, NULL, app, NULL);
    if (!window) return 1;
    tray.cbSize = sizeof tray; tray.hWnd = window; tray.uID = 1; tray.uCallbackMessage = WM_ICON;
    state = Look(NULL);
    Add();
    SetTimer(window, 1, 2000, NULL);
    while (GetMessageW(&msg, NULL, 0, 0) > 0) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    return 0;
}
