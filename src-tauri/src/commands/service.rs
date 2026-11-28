//! Tauri shells for the Windows service commands.
//!
//! Reading the state, installing and uninstalling all live in
//! [`crate::services::service`]; the core is the legitimate owner of the
//! engines-directory decision and the elevation check.

use std::sync::Arc;

use tauri::State;

use crate::engine::EngineRuntime;
use crate::error::AppResult;

pub use crate::services::service::ServiceState;

#[tauri::command]
#[specta::specta]
pub fn service_state() -> ServiceState {
    crate::services::service::service_state()
}

#[tauri::command]
#[specta::specta]
pub fn service_install(runtime: State<'_, Arc<EngineRuntime>>) -> AppResult<ServiceState> {
    crate::services::service::install(runtime.inner())
}

#[tauri::command]
#[specta::specta]
pub fn service_uninstall(runtime: State<'_, Arc<EngineRuntime>>) -> AppResult<ServiceState> {
    crate::services::service::uninstall(runtime.inner())
}
