//! Athenaeum for Windows and Linux: the web interface of an Athenaeum Server in its own window, with what a browser
//! tab does not do: an icon next to the clock, listening with the window closed, starting with the computer.
//! The sound, the media keys and the reading are the page's; `../shared/page.js` tells the app what plays.
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod finder;

use finder::Server;
use serde::{Deserialize, Serialize};
use serde_json::{json, Value};
use std::path::PathBuf;
use std::sync::Mutex;
use tauri::image::Image;
use tauri::ipc::CapabilityBuilder;
use tauri::menu::{CheckMenuItem, Menu, MenuItem, PredefinedMenuItem};
use tauri::tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent};
use tauri::webview::NewWindowResponse;
use tauri::{AppHandle, Manager, RunEvent, State, Theme, Url, WebviewUrl, WebviewWindow, WebviewWindowBuilder, WindowEvent, Wry};
use tauri_plugin_autostart::ManagerExt;
use tauri_plugin_opener::OpenerExt;

/// Kept in the user's own folder (config.json).
#[derive(Serialize, Deserialize, Clone)]
#[serde(default)]
struct Config {
    servers: Vec<Server>,
    current: Option<String>,
    portal: Option<String>,
    /// Closing the window while something plays keeps it playing.
    keep_playing: bool,
}

impl Default for Config {
    fn default() -> Self {
        Self { servers: vec![], current: None, portal: None, keep_playing: true }
    }
}

struct App {
    file: PathBuf,
    config: Mutex<Config>,
    /// The server shown; None on the "which server?" page.
    server: Mutex<Option<Url>>,
    /// The first page opens the server of last time by itself, once.
    opening: Mutex<bool>,
    playing: Mutex<bool>,
    title: Mutex<String>,
}

impl App {
    fn change(&self, f: impl FnOnce(&mut Config)) {
        let mut c = self.config.lock().unwrap();
        f(&mut c);
        if let Some(dir) = self.file.parent() {
            let _ = std::fs::create_dir_all(dir);
        }
        let part = self.file.with_extension("part");
        if std::fs::write(&part, serde_json::to_vec_pretty(&*c).unwrap_or_default()).is_ok() {
            let _ = std::fs::rename(&part, &self.file);
        }
    }
}

fn french() -> bool {
    sys_locale().to_lowercase().starts_with("fr")
}

#[cfg(windows)]
fn sys_locale() -> String {
    #[link(name = "kernel32")]
    extern "system" {
        fn GetUserDefaultLocaleName(name: *mut u16, len: i32) -> i32;
    }
    let mut buffer = [0u16; 85];
    let n = unsafe { GetUserDefaultLocaleName(buffer.as_mut_ptr(), buffer.len() as i32) };
    String::from_utf16_lossy(&buffer[..(n.max(1) - 1) as usize])
}

#[cfg(not(windows))]
fn sys_locale() -> String {
    ["LC_ALL", "LC_MESSAGES", "LANG"].iter().find_map(|v| std::env::var(v).ok().filter(|s| !s.is_empty())).unwrap_or_default()
}

fn t(fr: &'static str, en: &'static str) -> &'static str {
    if french() { fr } else { en }
}

fn is_ours(url: &Url) -> bool {
    url.scheme() == "tauri" || url.host_str() == Some("tauri.localhost")
}

fn window(app: &AppHandle) -> Option<WebviewWindow> {
    app.get_webview_window("main")
}

/// Runs a command of page.js.
fn page_do(app: &AppHandle, name: &str, value: f64) {
    if let Some(w) = window(app) {
        let _ = w.eval(format!("window.__athApp&&__athApp({name:?},{value})"));
    }
}

fn show(app: &AppHandle) {
    if let Some(w) = window(app) {
        let _ = w.show();
        let _ = w.unminimize();
        let _ = w.set_focus();
    }
}

// ---------------------------------------------------------------------- the "which server?" page

/// Questions of ../shared/connect/connect.js. Only the page shipped in the app may call it.
#[tauri::command(async)]
fn host(app: AppHandle, view: WebviewWindow, state: State<App>, method: String, args: Value) -> Result<Value, String> {
    if !view.url().is_ok_and(|u| is_ours(&u)) {
        return Err("invalid".into());
    }
    let text = |k: &str| args[k].as_str().unwrap_or_default().to_string();
    match method.as_str() {
        "state" => {
            let c = state.config.lock().unwrap().clone();
            let first = std::mem::take(&mut *state.opening.lock().unwrap());
            Ok(json!({ "servers": c.servers, "version": env!("CARGO_PKG_VERSION"), "lang": if french() { "fr" } else { "en" }, "problem": null, "opening": if first { c.current } else { None } }))
        }
        "check" => finder::check(&text("address")).map(|s| json!(s)).map_err(Into::into),
        "scan" => Ok(json!(finder::scan())),
        "open" => {
            let server = Server { url: text("url"), name: text("name") };
            let url = Url::parse(&server.url).map_err(|_| "invalid")?;
            let same = state.config.lock().unwrap().current.as_deref() == Some(&server.url);
            state.change(|c| {
                c.servers.retain(|s| s.url != server.url);
                c.servers.insert(0, server.clone());
                c.servers.truncate(12);
                c.current = Some(server.url.clone());
                if !same { c.portal = None }
            });
            let portal = finder::portal_host(&server.url);
            state.change(|c| c.portal = portal);
            open(&app, &view, url)?;
            Ok(Value::Null)
        }
        "forget" => {
            state.change(|c| {
                let url = text("url");
                c.servers.retain(|s| s.url != url);
                if c.current.as_deref() == Some(&url) { c.current = None }
            });
            Ok(Value::Null)
        }
        _ => Err("invalid".into()),
    }
}

/// Goes to the server, and lets that one address (nothing else) call `page`.
fn open(app: &AppHandle, view: &WebviewWindow, url: Url) -> Result<(), String> {
    let origin = url.origin().ascii_serialization();
    let id = format!("server-{}", origin.chars().map(|c| if c.is_ascii_alphanumeric() { c } else { '-' }).collect::<String>());
    // Asked twice for the same server: the permission is there already.
    let _ = app.add_capability(CapabilityBuilder::new(id).window("main").local(false).remote(format!("{origin}/*")).permission("allow-page"));
    *app.state::<App>().server.lock().unwrap() = Some(url.clone());
    view.navigate(url).map_err(|e| e.to_string())
}

fn choose_server(app: &AppHandle) {
    let state = app.state::<App>();
    *state.server.lock().unwrap() = None;
    now_playing(app, &Value::Null);
    if let Some(w) = window(app) {
        let home = if cfg!(windows) { "http://tauri.localhost/index.html" } else { "tauri://localhost/index.html" };
        let _ = w.navigate(home.parse().unwrap());
        show(app);
    }
}

// ---------------------------------------------------------------------- Athenaeum's own pages

/// What ../shared/page.js tells the app. Only the server's address may call it.
#[tauri::command]
fn page(app: AppHandle, view: WebviewWindow, state: State<App>, kind: String, data: Value) {
    let here = state.server.lock().unwrap().as_ref().map(|u| u.origin());
    if here.is_none() || view.url().ok().map(|u| u.origin()) != here {
        return;
    }
    match kind.as_str() {
        "player" => now_playing(&app, &data["now"]),
        "server" => choose_server(&app),
        "fullscreen" => {
            let on = if data["toggle"] == true { !view.is_fullscreen().unwrap_or(false) } else { data["on"] == true };
            let _ = view.set_fullscreen(on);
        }
        "theme" => {
            // The title bar follows a light or dark theme.
            if let Some(light) = data["background"].as_str().and_then(is_light) {
                let _ = view.set_theme(Some(if light { Theme::Light } else { Theme::Dark }));
            }
        }
        _ => {}
    }
}

fn is_light(css: &str) -> Option<bool> {
    let rgb: Vec<f64> = if let Some(hex) = css.strip_prefix('#') {
        let hex = if hex.len() == 3 { hex.chars().flat_map(|c| [c, c]).collect() } else { hex.to_string() };
        (0..3).map(|i| hex.get(i * 2..i * 2 + 2).and_then(|h| u8::from_str_radix(h, 16).ok()).map(f64::from)).collect::<Option<_>>()?
    } else {
        css.split(|c: char| !c.is_ascii_digit() && c != '.').filter_map(|n| n.parse().ok()).take(3).collect()
    };
    (rgb.len() == 3).then(|| rgb[0] * 0.299 + rgb[1] * 0.587 + rgb[2] * 0.114 > 140.0)
}

/// Window title and the icon next to the clock.
fn now_playing(app: &AppHandle, now: &Value) {
    let state = app.state::<App>();
    let playing = now["playing"] == true;
    *state.playing.lock().unwrap() = playing;
    let title = match now["title"].as_str() {
        Some(book) if playing => format!("{book} - Athenaeum"),
        _ => "Athenaeum".to_string(),
    };
    let mut last = state.title.lock().unwrap();
    if *last != title {
        if let Some(w) = window(app) {
            let _ = w.set_title(&title);
        }
        if let Some(tray) = app.tray_by_id("main") {
            let _ = tray.set_tooltip(Some(&title));
        }
        *last = title;
    }
}

const PAGE: &str = include_str!("../../shared/page.js");

fn page_script() -> String {
    // Tauri puts this in front of every page: page.js is for the server's, not for ours.
    format!(
        "if(location.protocol!=='tauri:'&&location.hostname!=='tauri.localhost')(()=>{{const APP={{platform:'{}',version:'{}',post:(kind,data)=>window.__TAURI_INTERNALS__.invoke('page',{{kind,data}}).catch(()=>{{}})}};\n{PAGE}\n}})()",
        if cfg!(windows) { "windows" } else { "linux" },
        env!("CARGO_PKG_VERSION")
    )
}

fn build_window(app: &AppHandle) -> tauri::Result<()> {
    let (nav, new) = (app.clone(), app.clone());
    WebviewWindowBuilder::new(app, "main", WebviewUrl::App("index.html".into()))
        .title("Athenaeum")
        .inner_size(1280.0, 840.0)
        .min_inner_size(360.0, 480.0)
        .center()
        .background_color(tauri::window::Color(17, 24, 39, 255))
        .theme(Some(Theme::Dark))
        .zoom_hotkeys_enabled(true)
        .initialization_script(page_script())
        .on_navigation(move |url| {
            if is_ours(url) || !matches!(url.scheme(), "http" | "https") {
                return matches!(url.scheme(), "tauri" | "http" | "https" | "about" | "blob" | "data");
            }
            let state = nav.state::<App>();
            let host = url.host_str();
            let server = state.server.lock().unwrap().as_ref().and_then(|s| s.host_str().map(str::to_string));
            let portal = state.config.lock().unwrap().portal.clone();
            // The server, and the portal that signs people in to it; the rest is for the browser.
            if host.is_some() && (host == server.as_deref() || host == portal.as_deref()) {
                return true;
            }
            let _ = nav.opener().open_url(url.as_str(), None::<&str>);
            false
        })
        .on_new_window(move |url, _| {
            if matches!(url.scheme(), "http" | "https" | "mailto") {
                let _ = new.opener().open_url(url.as_str(), None::<&str>);
            }
            NewWindowResponse::Deny
        })
        .build()?;
    Ok(())
}

// ---------------------------------------------------------------------- next to the clock

fn build_tray(app: &AppHandle) -> tauri::Result<()> {
    let item = |id: &str, text: &str| MenuItem::with_id(app, id, text, true, None::<&str>);
    let keep = CheckMenuItem::with_id(app, "keep", t("Garder l'écoute quand je ferme la fenêtre", "Keep playing when I close the window"), true, app.state::<App>().config.lock().unwrap().keep_playing, None::<&str>)?;
    let auto = CheckMenuItem::with_id(app, "auto", t("Démarrer avec l'ordinateur", "Start with the computer"), true, app.autolaunch().is_enabled().unwrap_or(false), None::<&str>)?;
    let menu = Menu::with_items(app, &[
        &item("show", t("Ouvrir Athenaeum", "Open Athenaeum"))?,
        &item("toggle", t("Lecture / pause", "Play / pause"))?,
        &item("back", t("Reculer de 30 secondes", "Back 30 seconds"))?,
        &item("forward", t("Avancer de 30 secondes", "Forward 30 seconds"))?,
        &PredefinedMenuItem::separator(app)?,
        &keep, &auto,
        &item("server", t("Changer de serveur", "Change server"))?,
        &PredefinedMenuItem::separator(app)?,
        &item("quit", t("Quitter", "Quit"))?,
    ])?;
    TrayIconBuilder::with_id("main")
        .icon(Image::from_bytes(include_bytes!("../icons/32x32.png"))?)
        .tooltip("Athenaeum")
        .menu(&menu)
        .show_menu_on_left_click(false)
        .on_tray_icon_event(|tray, e| {
            if let TrayIconEvent::Click { button: MouseButton::Left, button_state: MouseButtonState::Up, .. } = e {
                show(tray.app_handle());
            }
        })
        .on_menu_event(move |app, e| match e.id.as_ref() {
            "show" => show(app),
            "toggle" => page_do(app, "toggle", 0.0),
            "back" => page_do(app, "skip", -30.0),
            "forward" => page_do(app, "skip", 30.0),
            "keep" => { let on = keep.is_checked().unwrap_or(true); app.state::<App>().change(|c| c.keep_playing = on) }
            "auto" => {
                let auto_on = auto.is_checked().unwrap_or(false);
                let launch = app.autolaunch();
                let done = if auto_on { launch.enable() } else { launch.disable() };
                if done.is_err() { let _ = auto.set_checked(launch.is_enabled().unwrap_or(false)); }
            }
            "server" => choose_server(app),
            "quit" => app.exit(0),
            _ => {}
        })
        .build(app)?;
    Ok(())
}

fn main() {
    // WebKitGTK shows an empty window with NVIDIA's own driver unless this is off.
    #[cfg(target_os = "linux")]
    if std::path::Path::new("/proc/driver/nvidia").exists() && std::env::var_os("WEBKIT_DISABLE_DMABUF_RENDERER").is_none() {
        std::env::set_var("WEBKIT_DISABLE_DMABUF_RENDERER", "1");
    }

    tauri::Builder::<Wry>::default()
        .plugin(tauri_plugin_single_instance::init(|app, _, _| show(app)))
        .plugin(tauri_plugin_window_state::Builder::new().with_state_flags(
            tauri_plugin_window_state::StateFlags::SIZE | tauri_plugin_window_state::StateFlags::POSITION | tauri_plugin_window_state::StateFlags::MAXIMIZED,
        ).build())
        .plugin(tauri_plugin_autostart::init(tauri_plugin_autostart::MacosLauncher::LaunchAgent, None))
        .plugin(tauri_plugin_opener::init())
        .invoke_handler(tauri::generate_handler![host, page])
        .setup(|app| {
            let file = app.path().app_config_dir()?.join("config.json");
            let config: Config = std::fs::read(&file).ok().and_then(|b| serde_json::from_slice(&b).ok()).unwrap_or_default();
            app.manage(App { file, opening: Mutex::new(config.current.is_some()), config: Mutex::new(config), server: Mutex::new(None), playing: Mutex::new(false), title: Mutex::new("Athenaeum".into()) });
            build_window(app.handle())?;
            // Some Linux desktops have nowhere to show it: the app works without.
            if let Err(e) = build_tray(app.handle()) {
                eprintln!("No icon next to the clock: {e}");
            }
            Ok(())
        })
        .on_window_event(|window, event| {
            if let WindowEvent::CloseRequested { api, .. } = event {
                let app = window.app_handle();
                let state = app.state::<App>();
                let stay = *state.playing.lock().unwrap() && state.config.lock().unwrap().keep_playing && app.tray_by_id("main").is_some();
                if stay {
                    api.prevent_close();
                    let _ = window.hide();
                }
            }
        })
        .build(tauri::generate_context!())
        .expect("Athenaeum could not start")
        .run(|_, event| {
            if let RunEvent::ExitRequested { .. } = event {}
        });
}
