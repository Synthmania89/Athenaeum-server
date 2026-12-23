fn main() {
    // Both commands are closed to every page until a capability opens them: "host" to the page shipped in the app
    // (capabilities/local.json), "page" to the address of the chosen server only (added while running, main.rs).
    tauri_build::try_build(
        tauri_build::Attributes::new().app_manifest(tauri_build::AppManifest::new().commands(&["host", "page"])),
    )
    .expect("tauri build");
}
