//! Tauri shells for the WebDAV commands.
//!
//! The URL/status wording, the snapshot and the backup reuse all live in
//! [`crate::services::webdav`]. This file only moves the network half of an
//! upload or restore onto a blocking thread so the IPC caller is not held.

use std::sync::Arc;

use tauri::{AppHandle, State};

use crate::engine::EngineRuntime;
use crate::error::{AppError, AppResult};
use crate::services::backup::BackupSummary;
use crate::state::AppState;

pub use crate::services::webdav::{WebdavPush, WebdavState};

#[tauri::command]
#[specta::specta]
pub fn webdav_state(state: State<'_, AppState>) -> AppResult<WebdavState> {
    crate::services::webdav::snapshot(state.inner())
}

#[tauri::command]
#[specta::specta]
pub async fn webdav_upload(
    state: State<'_, AppState>,
    runtime: State<'_, Arc<EngineRuntime>>,
) -> AppResult<WebdavPush> {
    let plan = crate::services::webdav::plan_upload(state.inner(), runtime.inner())?;
    tauri::async_runtime::spawn_blocking(move || crate::services::webdav::upload_plan(plan))
        .await
        .map_err(|error| AppError::Internal(format!("上传任务没有跑完：{error}")))?
}

/// Replace the configuration with the one in the cloud.
///
/// Refused while a kernel runs, for the same reason a file restore is: the
/// kernel is still rendering the document being replaced. The check happens
/// before the download, so a refused restore costs no traffic.
#[tauri::command]
#[specta::specta]
pub async fn webdav_restore(
    app: AppHandle,
    state: State<'_, AppState>,
    runtime: State<'_, Arc<EngineRuntime>>,
) -> AppResult<Option<BackupSummary>> {
    let plan = crate::services::webdav::plan_restore(state.inner(), runtime.inner())?;
    let (status, body) =
        tauri::async_runtime::spawn_blocking(move || crate::services::webdav::restore_download(plan))
            .await
            .map_err(|error| AppError::Internal(format!("恢复任务没有跑完：{error}")))??;

    let summary = crate::services::webdav::finish_restore(state.inner(), status, body)?;
    crate::refresh_tray(&app);
    Ok(summary)
}
