//! Tauri shells for backup export and import.
//!
//! The backup format, its validation and the replace operation live in
//! [`crate::services::backup`], shared with the WebDAV path. The file dialog is
//! the only shell-only half, so it stays here (see `NOT_ROUTED`).

use std::sync::Arc;

use tauri::{AppHandle, State};
use tauri_plugin_dialog::DialogExt;

use crate::engine::EngineRuntime;
use crate::error::{AppError, AppResult};

pub(crate) use crate::services::backup::BackupSummary;

use crate::state::AppState;

/// Write the whole configuration to a file the user picks.
///
/// Returns the path, or `None` when the dialog was cancelled — cancelling is
/// not an error and must not paint a red banner.
#[tauri::command]
#[specta::specta]
pub async fn backup_save(app: AppHandle, state: State<'_, AppState>) -> AppResult<Option<String>> {
    let text = crate::services::backup::collect(state.inner())?;

    let handle = app.clone();
    let name = format!("x-matrix-{}.json", crate::services::backup::stamp());
    tauri::async_runtime::spawn_blocking(move || {
        let picked = handle
            .dialog()
            .file()
            .set_title("导出配置")
            .set_file_name(name)
            .add_filter("X-Matrix 配置", &["json"])
            .blocking_save_file();

        let Some(path) = picked else {
            return Ok(None);
        };
        let path = path
            .into_path()
            .map_err(|error| AppError::InvalidInput(format!("所选路径不可用：{error}")))?;
        std::fs::write(&path, text)?;
        Ok(Some(path.display().to_string()))
    })
    .await
    .map_err(|error| AppError::Internal(format!("导出任务没有跑完：{error}")))?
}

/// Replace the whole configuration with the one in a file the user picks.
#[tauri::command]
#[specta::specta]
pub async fn backup_load(
    app: AppHandle,
    state: State<'_, AppState>,
    runtime: State<'_, Arc<EngineRuntime>>,
) -> AppResult<Option<BackupSummary>> {
    if runtime.status().running {
        return Err(AppError::Engine(
            "先停止内核再恢复配置：正在跑的内核还是按旧配置渲染的".to_string(),
        ));
    }

    let handle = app.clone();
    let picked = tauri::async_runtime::spawn_blocking(move || {
        handle
            .dialog()
            .file()
            .set_title("选择配置备份")
            .add_filter("X-Matrix 配置", &["json"])
            .blocking_pick_file()
    })
    .await
    .map_err(|error| AppError::Internal(format!("选择文件没有跑完：{error}")))?;

    let Some(path) = picked else {
        return Ok(None);
    };
    let path = path
        .into_path()
        .map_err(|error| AppError::InvalidInput(format!("所选路径不可用：{error}")))?;

    let text = std::fs::read_to_string(&path)?;
    let backup = crate::services::backup::parse_backup(&text)?;

    let summary = crate::services::backup::apply(state.inner(), backup)?;
    crate::refresh_tray(&app);
    Ok(Some(summary))
}
