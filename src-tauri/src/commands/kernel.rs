//! Tauri shells for the kernel update commands.
//!
//! Downloading, verifying, staging and swapping all live in
//! [`crate::services::kernel`]. These shells only decide where the work runs
//! (off the IPC thread) and rebuild the tray afterwards.

use std::sync::Arc;

use tauri::{AppHandle, State};

use crate::engine::EngineKind;
use crate::error::AppResult;
use crate::state::AppState;

use super::engine::{run_blocking, Proxy, Runtime};

pub use crate::services::kernel::{KernelRelease, KernelUpdate};

/// Check what upstream has, and what this machine has, without touching either.
#[tauri::command]
#[specta::specta]
pub async fn kernel_check(
    state: State<'_, AppState>,
    runtime: Runtime<'_>,
    kind: EngineKind,
) -> AppResult<KernelRelease> {
    let running = runtime.status().running;
    let (proxy_port, route_note) = crate::services::kernel::fetch_route(state.inner(), running);
    let runtime = Arc::clone(runtime.inner());
    run_blocking(move || {
        crate::services::kernel::check(&runtime, kind, proxy_port, route_note)
    })
    .await
}

/// Download the newest official kernel and replace the one in `engines/`.
#[tauri::command]
#[specta::specta]
pub async fn kernel_install(
    app: AppHandle,
    state: State<'_, AppState>,
    runtime: Runtime<'_>,
    proxy: Proxy<'_>,
    kind: EngineKind,
) -> AppResult<KernelUpdate> {
    let update = crate::services::kernel::install(state.inner(), runtime.inner(), proxy.inner(), kind)?;
    // The tray's toggle says what the next click does; a swap changes that.
    crate::refresh_tray(&app);
    Ok(update)
}
