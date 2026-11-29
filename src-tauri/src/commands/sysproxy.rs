//! System proxy commands.
//!
//! Deliberately narrow: the UI can *read* the state and *give back* what we
//! took, but it cannot seize the system proxy on a bare button press. Taking it
//! is bound to "a kernel is running *and* the saved setting says so": starting
//! a kernel with "system proxy" enabled takes it, and saving the settings while
//! a kernel runs re-asserts or releases it to match (`save_settings` does that
//! through [`crate::sysproxy::ProxyGuard`]). That is the same contract v2rayN
//! and Clash Verge use, and the one place where the ownership question has an
//! obvious answer.
//!
//! The bodies live in [`crate::services::sysproxy`]; these wrappers keep the
//! Tauri signature (`State<Arc<ProxyGuard>>`) and nothing else.

use std::sync::Arc;

use tauri::State;

use crate::error::AppResult;
use crate::services::{sysproxy as svc, EmptyArgs};
use crate::sysproxy::{ProxyGuard, SystemProxyStatus};

type Guard<'a> = State<'a, Arc<ProxyGuard>>;

/// What the system proxy looks like right now, and whether we are holding it.
#[tauri::command]
#[specta::specta]
pub fn system_proxy_status(guard: Guard<'_>) -> AppResult<SystemProxyStatus> {
    svc::system_proxy_status(guard.inner(), EmptyArgs {})
}

/// Give the system proxy back: restore the snapshot when one exists, and clear
/// a leftover that points at one of our own ports when it does not.
#[tauri::command]
#[specta::specta]
pub fn system_proxy_disable(
    state: State<'_, crate::AppState>,
    guard: Guard<'_>,
) -> AppResult<SystemProxyStatus> {
    svc::system_proxy_disable(&state, guard.inner(), EmptyArgs {})
}