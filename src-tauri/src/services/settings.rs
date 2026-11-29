//! Settings: the one document the user edits, and the machine-side effects a
//! save has to carry out.
//!
//! The command file keeps only what a library cannot do: applying global
//! hotkeys and rebuilding the tray. Everything the settings *mean* — the
//! WebDAV credential, launch-at-login, the kernel-binary overrides and the
//! system-proxy takeover — happens here, where both transports can reach it.

use std::path::PathBuf;
use std::sync::Arc;

use crate::autostart::{AutoStart, WindowsAutoStart};
use crate::domain::settings::Language;
use crate::domain::Settings;
use crate::engine::{EngineKind, EngineRuntime};
use crate::error::{AppError, AppResult};
use crate::services::Ctx;
use crate::state::AppState;

/// Whether the launch-at-login entry is currently registered.
///
/// Read from the registry, not from the saved settings: the user (or an
/// uninstaller) can change it outside the app, and the switch should not lie.
pub fn autostart_status() -> AppResult<bool> {
    #[cfg(windows)]
    {
        WindowsAutoStart.enabled()
    }
    #[cfg(not(windows))]
    {
        Ok(false)
    }
}

/// Push the kernel-binary overrides from the settings into the runtime.
///
/// Both the startup path (after the store is loaded, before auto-connect) and
/// `save_settings` call this, so the runtime never starts a kernel the settings
/// file no longer names. An empty value means "use the engines directory" and
/// clears the override instead of becoming a path of its own.
///
/// The path is not checked here: the settings page reports whether the file is
/// there, and a kernel the user moves back into place should start working
/// without re-saving anything.
pub(crate) fn apply_engine_binaries(runtime: &EngineRuntime, settings: &Settings) {
    for (kind, value) in [
        (EngineKind::Xray, &settings.xray_binary),
        (EngineKind::SingBox, &settings.singbox_binary),
    ] {
        let trimmed = value.trim();
        runtime.set_binary(
            kind,
            match trimmed.is_empty() {
                true => None,
                false => Some(PathBuf::from(trimmed)),
            },
        );
    }
}

/// The saved document as it stands.
pub fn get_settings(state: &AppState) -> AppResult<Settings> {
    Ok(state.settings.read().clone())
}

/// What saving the settings means for a proxy we may already be holding.
#[derive(Debug, PartialEq, Eq)]
pub enum Takeover {
    /// Neither proxy field changed: the machine already matches the document.
    None,
    /// Point the system proxy at the running kernel (first take, or re-assert
    /// with an edited bypass list or a switched PAC mode).
    Take,
    /// Give the system proxy back: the user just turned the takeover off.
    Release,
}

/// Compare the saved settings before and after a save.
///
/// Only the two proxy fields are read: everything else a save changes is baked
/// into the config of the *next* start anyway. Callers check that a kernel is
/// running first — with nothing listening, there is nothing to take over or
/// give back.
pub(crate) fn takeover_change(before: &Settings, after: &Settings) -> Takeover {
    if before.system_proxy != after.system_proxy {
        return match after.system_proxy {
            true => Takeover::Take,
            false => Takeover::Release,
        };
    }
    // Still on, but the bypass list or the PAC switch moved: both change what
    // the registry must say, so only re-asserting makes the edit real.
    if after.system_proxy
        && (before.proxy_bypass != after.proxy_bypass || before.pac_enabled != after.pac_enabled)
    {
        return Takeover::Take;
    }
    Takeover::None
}

/// The two fields a save carries for the settings document.
#[derive(Debug, serde::Deserialize)]
pub struct SaveSettingsArgs {
    pub settings: Settings,
    #[serde(rename = "webdavPassword")]
    pub webdav_password: Option<String>,
}

/// Persist a whole settings document and carry out its machine-side effects.
///
/// Returns the document as saved. The caller applies the two shell-only pieces
/// (global hotkeys, tray rebuild) — a library has no window to touch.
pub fn save_settings(
    ctx: &Ctx<'_>,
    mut settings: Settings,
    webdav_password: Option<String>,
) -> AppResult<Settings> {
    let state = ctx.state()?;
    let runtime: &Arc<EngineRuntime> = ctx.runtime;
    settings.validate().map_err(AppError::InvalidInput)?;

    // The WebDAV address is checked here, at save time, because a typo should
    // fail while the user is looking at the field instead of surfacing minutes
    // later as a network error. `None` means "keep the stored password": the
    // page sends nothing when the field was left untouched, and an empty
    // `Some("")` is the only way to forget one.
    let webdav_url = settings.webdav_url.trim().to_string();
    if !webdav_url.is_empty() {
        crate::net::webdav::resolve_target(&webdav_url)?;
    }
    settings.webdav_url = webdav_url;
    settings.webdav_username = settings.webdav_username.trim().to_string();
    match webdav_password {
        // Not trimmed: spaces are legal inside a password.
        Some(secret) if secret.is_empty() => {
            crate::syscreds::delete_secret(crate::syscreds::WEBDAV_TARGET)?
        }
        Some(secret) => crate::syscreds::set_secret(crate::syscreds::WEBDAV_TARGET, &secret)?,
        None => {}
    }

    // The proxy we may be holding was taken over from the old values, so the
    // decision below needs the document as it stood before this save.
    let before = state.settings.read().clone();

    // Launch-at-login is a side effect of the setting, not a separate switch,
    // but only when the value actually moved: the `X-Matrix` Run value may
    // belong to another build (the Avalonia shell writes `X-Matrix Desktop`, an
    // older install may own plain `X-Matrix`), and a save that left `auto_start`
    // alone must not rewrite or delete it. Applying it before we persist means a
    // failure still leaves the old value in the file too.
    #[cfg(windows)]
    if let Some(next) = crate::autostart::autostart_change(before.auto_start, settings.auto_start) {
        WindowsAutoStart.set(next)?;
    }

    *state.settings.write() = settings.clone();
    state.persist()?;
    // The runtime caches the executable per kernel; a saved path must take
    // effect for the next start without an app restart.
    apply_engine_binaries(runtime, &settings);

    // The system proxy is the one setting that points at a process, so it only
    // has a machine side effect while that process runs. Turning the takeover
    // off is a safety action: it must release the machine now, not at the next
    // start, or the user saves "off" and stays hijacked.
    let status = runtime.status();
    if status.running {
        match takeover_change(&before, &settings) {
            Takeover::Take => {
                let proxy = ctx.proxy()?;
                // The *running* kernel's port, never the saved one: a port
                // edited in the same save only takes effect on the next start,
                // and pointing the registry at it now would send every request
                // into a port nothing listens on. With a split this is the
                // kernel's HTTP inbound, not its mixed port.
                let port = if status.http_port != 0 {
                    status.http_port
                } else {
                    // A running kernel always reports resolved ports, so this
                    // is only reachable if that invariant ever breaks; falling
                    // back to the saved pair (resolved the same way the
                    // renderer resolves it) beats hijacking the machine into
                    // port 0.
                    crate::engine::Endpoints::new(
                        settings.mixed_port,
                        settings.http_port,
                        settings.socks_port,
                        settings.api_port,
                    )
                    .map(|endpoints| endpoints.proxy_port())
                    .unwrap_or(settings.mixed_port)
                };
                // The settings are already saved when this fails: the error
                // tells the user why the machine state did not follow, instead
                // of silently rolling their change back.
                if settings.pac_enabled {
                    // Rendered from the rules as they are saved now: a rule
                    // edited in this same save is part of the new script.
                    let script = crate::sysproxy::pac::render(
                        port,
                        &settings.proxy_bypass,
                        &crate::sysproxy::pac::direct_patterns(&state.rules.read()),
                    );
                    proxy.enable_pac(port, &settings.proxy_bypass, &script)?;
                } else {
                    proxy.enable_with_bypass("127.0.0.1", port, &settings.proxy_bypass)?;
                }
            }
            Takeover::Release => ctx.proxy()?.disable()?,
            Takeover::None => {}
        }
    }

    Ok(settings)
}

/// Change only the language.
///
/// The settings page applies a language the moment it is clicked, so it cannot
/// route through `save_settings`: that command takes the whole document, and
/// sending a form that still holds unsaved edits (a port half typed, say) would
/// save those too. This writes the one field; the caller rebuilds the tray,
/// whose menu wording follows it.
pub fn set_language(state: &AppState, language: Language) -> AppResult<Language> {
    {
        let mut settings = state.settings.write();
        if settings.language != language {
            settings.language = language;
        }
    }
    state.persist()?;
    Ok(language)
}

/// Body of the `set_language` route: the one field it changes.
#[derive(Debug, serde::Deserialize)]
pub struct SetLanguageArgs {
    pub language: Language,
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Settings differing from the defaults only in the two proxy fields.
    fn proxy_settings(system_proxy: bool, bypass: &str) -> Settings {
        Settings {
            system_proxy,
            proxy_bypass: bypass.to_string(),
            ..Settings::default()
        }
    }

    #[test]
    fn unchanged_proxy_settings_are_none() {
        let before = proxy_settings(true, "localhost");
        let after = before.clone();
        assert_eq!(takeover_change(&before, &after), Takeover::None);
    }

    #[test]
    fn turning_system_proxy_on_takes() {
        let before = proxy_settings(false, "localhost");
        let after = proxy_settings(true, "localhost");
        assert_eq!(takeover_change(&before, &after), Takeover::Take);
    }

    #[test]
    fn turning_system_proxy_off_releases() {
        let before = proxy_settings(true, "localhost");
        let after = proxy_settings(false, "localhost");
        assert_eq!(takeover_change(&before, &after), Takeover::Release);
    }

    #[test]
    fn editing_bypass_while_on_takes_again() {
        let before = proxy_settings(true, "localhost");
        let after = proxy_settings(true, "localhost;*.corp.example");
        assert_eq!(takeover_change(&before, &after), Takeover::Take);
    }

    #[test]
    fn editing_bypass_while_off_does_nothing() {
        let before = proxy_settings(false, "localhost");
        let after = proxy_settings(false, "localhost;*.corp.example");
        assert_eq!(takeover_change(&before, &after), Takeover::None);
    }

    #[test]
    fn switching_off_and_editing_bypass_releases() {
        // Both fields moved at once: giving the proxy back wins, because the
        // takeover is off and nothing should be re-asserted.
        let before = proxy_settings(true, "localhost");
        let after = proxy_settings(false, "localhost;*.corp.example");
        assert_eq!(takeover_change(&before, &after), Takeover::Release);
    }
}
