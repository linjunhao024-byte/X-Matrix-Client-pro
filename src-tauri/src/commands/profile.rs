//! Tauri shells for the profile commands.
//!
//! Profiles are several sets of nodes and rules, one active at a time. All of
//! the logic — the file order, the memory swap, the kernel restart on switch —
//! lives in [`crate::services::profile`] so it is testable without a Tauri
//! runtime. What stays here is the command signature and the tray rebuild that
//! a library cannot do.

use tauri::{AppHandle, State};

use crate::commands::engine::{Proxy, Runtime};
use crate::error::AppResult;
use crate::state::AppState;

pub use crate::services::profile::{ProfileView, SwitchReport};

#[tauri::command]
#[specta::specta]
pub fn profiles_list(state: State<'_, AppState>) -> Vec<ProfileView> {
    crate::services::profile::list_profiles(state.inner())
}

#[tauri::command]
#[specta::specta]
pub fn profile_create(
    state: State<'_, AppState>,
    name: String,
    from: Option<String>,
) -> AppResult<ProfileView> {
    crate::services::profile::create_profile(state.inner(), &name, from.as_deref())
}

#[tauri::command]
#[specta::specta]
pub fn profile_rename(
    state: State<'_, AppState>,
    id: String,
    name: String,
) -> AppResult<ProfileView> {
    crate::services::profile::rename_profile(state.inner(), &id, &name)
}

#[tauri::command]
#[specta::specta]
pub fn profile_delete(state: State<'_, AppState>, id: String) -> AppResult<()> {
    crate::services::profile::delete_profile(state.inner(), &id)
}

/// Save the YAML overlay of one profile. Singular `profile_` prefix, like the
/// other per-row commands.
#[tauri::command]
#[specta::specta]
pub fn profile_merge_set(
    state: State<'_, AppState>,
    id: String,
    text: String,
) -> AppResult<ProfileView> {
    crate::services::profile::set_merge(state.inner(), &id, text)
}

/// Switch profiles, restarting the kernel on the new one when it was running.
///
/// The kernel is stopped before the state is swapped (a running kernel was
/// rendered from the old profile) and started again only after the new profile
/// is actually the active one. When the new profile has no node, the honest
/// outcome is a stopped kernel plus a note, not a kernel started on a node that
/// is not in the profile the user picked.
#[tauri::command]
#[specta::specta]
pub async fn profile_switch(
    app: AppHandle,
    state: State<'_, AppState>,
    runtime: Runtime<'_>,
    proxy: Proxy<'_>,
    id: String,
) -> AppResult<SwitchReport> {
    let report =
        crate::services::profile::switch_profile(state.inner(), runtime.inner(), proxy.inner(), &id)?;
    crate::refresh_tray(&app);
    Ok(report)
}
