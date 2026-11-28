//! Tauri shells for the settings commands.
//!
//! The document, its validation, the WebDAV credential, launch-at-login and the
//! system-proxy takeover all live in [`crate::services::settings`]. What stays
//! here is the two things only a windowed process can do: register global
//! hotkeys and rebuild the tray.

use std::sync::Arc;

use tauri::{AppHandle, State};

use crate::commands::engine::Proxy;
use crate::domain::settings::Language;
use crate::domain::Settings;
use crate::engine::EngineRuntime;
use crate::error::AppResult;
use crate::services::{Ctx, NOOP_NOTIFIER};
use crate::state::AppState;

/// Other modules (startup, the tray) still reach this helper through the
/// command path; the implementation moved to the service layer.
pub(crate) use crate::services::settings::apply_engine_binaries;

/// Whether the launch-at-login entry is currently registered.
///
/// Read from the registry, not from the saved settings: the user (or an
/// uninstaller) can change it outside the app, and the switch should not lie.
#[tauri::command]
#[specta::specta]
pub fn autostart_status() -> AppResult<bool> {
    crate::services::settings::autostart_status()
}

#[tauri::command]
#[specta::specta]
pub fn get_settings(state: State<'_, AppState>) -> AppResult<Settings> {
    crate::services::settings::get_settings(state.inner())
}

#[tauri::command]
#[specta::specta]
pub fn save_settings(
    app: AppHandle,
    state: State<'_, AppState>,
    runtime: State<'_, Arc<EngineRuntime>>,
    proxy: Proxy<'_>,
    settings: Settings,
    webdav_password: Option<String>,
) -> AppResult<Settings> {
    let context = Ctx {
        state: Some(state.inner()),
        runtime: runtime.inner(),
        proxy: Some(proxy.inner()),
        notify: &NOOP_NOTIFIER,
    };
    let settings = crate::services::settings::save_settings(&context, settings, webdav_password)?;

    // A chord is a machine-side registration, like the proxy key: saving a new
    // one has to take effect now, and saving an empty one has to release the old
    // combination, or the page would claim a shortcut the desktop no longer has.
    crate::hotkeys::apply(
        crate::hotkeys::parse_optional(&settings.hotkey_toggle).ok().flatten(),
        crate::hotkeys::parse_optional(&settings.hotkey_window).ok().flatten(),
        crate::hotkeys::parse_optional(&settings.hotkey_mode).ok().flatten(),
        crate::hotkeys::parse_optional(&settings.hotkey_test_all).ok().flatten(),
    );

    // The tray lists the node names and checks the current mode, so a saved
    // setting is a reason to rebuild it.
    crate::refresh_tray(&app);
    Ok(settings)
}

/// Change only the language.
///
/// The settings page applies a language the moment it is clicked, so it cannot
/// route through `save_settings`: that command takes the whole document, and
/// sending a form that still holds unsaved edits (a port half typed, say) would
/// save those too. This writes the one field and rebuilds the tray, whose menu
/// wording follows it.
#[tauri::command]
#[specta::specta]
pub fn set_language(
    app: AppHandle,
    state: State<'_, AppState>,
    language: Language,
) -> AppResult<Language> {
    let language = crate::services::settings::set_language(state.inner(), language)?;
    crate::refresh_tray(&app);
    Ok(language)
}
