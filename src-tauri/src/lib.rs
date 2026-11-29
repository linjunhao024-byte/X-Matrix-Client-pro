mod commands;
pub mod core;
mod diagnostics;
mod documents;
mod export;
mod domain;
mod elevate;
mod engine;
mod error;
mod hotkeys;
pub mod ipc;
pub mod services;
mod import;
mod net;
mod power;
mod service;
mod service_client;
mod rulesets;
mod state;
mod autostart;
mod store;
mod syscreds;
mod sysproc;
mod sysproxy;
mod tray;
mod update;

use std::sync::Arc;
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};

use tauri::tray::{MouseButton, MouseButtonState, TrayIcon, TrayIconBuilder, TrayIconEvent};
use tauri::{AppHandle, Emitter, Manager, WindowEvent};

use engine::{EngineKind, EngineRuntime};
use state::AppState;
use store::Store;
use sysproxy::{ProxyGuard, SystemProxy};

/// Emit `src/services/bindings.ts` from the contract. Called by
/// `scripts/gen-contract.mjs` through the app binary (see `main.rs`).
pub fn export_contract(path: impl AsRef<std::path::Path>) -> Result<(), Box<dyn std::error::Error>> {
    ipc::builder().export(specta_typescript::Typescript::default(), path)?;
    Ok(())
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    // A kernel service copy of this same executable: it must not build a window
    // or a tray, it only hosts kernels for the GUI. Checked before anything
    // else so a service start never touches the window state or the store.
    if service::wants_service(std::env::args()) {
        std::process::exit(service::run_service());
    }

    let specta_builder = ipc::builder();

    // An elevated relaunch starts before the old process has finished exiting
    // (that order is what keeps a cancelled UAC prompt harmless), so the new
    // process waits here for the predecessor to disappear. Without this pause
    // it would reach the single-instance plugin while the old mutex is still
    // held and exit as a "second launch" — the app would vanish instead of
    // restarting. A normal launch has no such argument and returns at once.
    elevate::wait_for_predecessor();

    tauri::Builder::default()
        // First plugin on purpose: a second launch must hand its arguments to the
        // running instance and exit before it builds its own window and tray.
        // `--quit` is the second process being useful: it is the only way to ask
        // for a clean exit on Windows, where `taskkill /F` skips the tray
        // removal and leaves a dead icon behind.
        .plugin(tauri_plugin_single_instance::init(|app, argv, _cwd| {
            if wants_quit(&argv) {
                quit_cleanly(app);
                return;
            }
            reveal(app);
        }))
        .plugin(tauri_plugin_opener::init())
        .plugin(tauri_plugin_dialog::init())
        .plugin(tauri_plugin_clipboard_manager::init())
        .plugin(tauri_plugin_notification::init())
        // Remember where the user put the window. Only the three flags that
        // describe geometry: `visible` is ours (the "start hidden" setting),
        // and restoring a hidden/decorated state from disk would fight it.
        .plugin(
            tauri_plugin_window_state::Builder::default()
                .with_state_flags(
                    tauri_plugin_window_state::StateFlags::SIZE
                        | tauri_plugin_window_state::StateFlags::POSITION
                        | tauri_plugin_window_state::StateFlags::MAXIMIZED,
                )
                .build(),
        )
        .setup(|app| {
            // Everything the engine layer needs lives under one app-owned
            // directory: kernels in `engines/`, generated configs in `configs/`,
            // kernel stdout/stderr in `logs/`.
            let base = app.path().app_data_dir()?;
            let engines_dir = base.join("engines");
            let config_dir = base.join("configs");
            let log_dir = base.join("logs");
            for dir in [&engines_dir, &config_dir, &log_dir] {
                std::fs::create_dir_all(dir)?;
            }
            app.manage(AppState::load(Store::new(base.join("store.json"))));
            // One line per minute, kept for a week: the live chart forgets
            // everything on restart, this does not.
            app.manage(std::sync::Arc::new(crate::engine::TrafficLog::new(
                base.join("traffic.jsonl"),
            )));
            let runtime = Arc::new(EngineRuntime::new(engines_dir, config_dir, log_dir));
            // The store may point a kernel somewhere else (a portable install
            // or a build the user already trusts). Resolve it before the
            // runtime can be reached by auto-connect below, or the first start
            // of the session would silently use the engines directory.
            let saved = app.state::<AppState>().settings.read().clone();
            crate::commands::settings::apply_engine_binaries(&runtime, &saved);

            // An installed-and-running kernel service takes over starting
            // kernels; the probe runs once here and again after an install or
            // uninstall, because that is the only time the answer changes.
            runtime.refresh_service();
            app.manage(runtime);

            // If a snapshot survived the last run, that run died while holding
            // the system proxy. Put the user's settings back before doing
            // anything else.
            let guard = ProxyGuard::new(
                Box::new(windows_proxy()) as Box<dyn SystemProxy>,
                base.join("proxy-snapshot.json"),
                base.join("x-matrix.pac"),
            );
            let own_ports = {
                let saved_now = app.state::<AppState>();
                let read = saved_now.settings.read();
                [read.mixed_port, read.http_port, read.socks_port]
            };
            match guard.recover(&own_ports) {
                Ok(true) => eprintln!("x-matrix: 已恢复上次异常退出前的系统代理设置"),
                Ok(false) => {}
                Err(error) => eprintln!("x-matrix: 恢复系统代理设置失败：{error}"),
            }
            app.manage(Arc::new(guard));

            // A `--quit` launch with nothing running has nothing to stop, but it
            // must not settle in: no window left on screen, no tray icon
            // registered. Its only job is to make sure no stale proxy snapshot
            // or kernel outlives it, so it leaves through the same clean path.
            // The window already exists here — Tauri builds configured windows
            // before this hook runs — so it is hidden rather than skipped.
            if wants_quit(std::env::args()) {
                if let Some(window) = app.get_webview_window("main") {
                    let _ = window.hide();
                }
                quit_cleanly(app.handle());
                return Ok(());
            }

            // A tray that failed to appear must not make the window
            // unclosable: closing only hides when there is a tray to come back
            // from. Otherwise the user would have no way out.
            let tray_ok = match build_tray(app) {
                Ok(()) => true,
                Err(error) => {
                    eprintln!("x-matrix: 托盘创建失败，关窗将直接退出：{error}");
                    false
                }
            };
            app.manage(TrayAvailable(tray_ok));

            // Subscription sweep: one thread, one minute per tick. It only
            // fetches sources that are due, and a source with
            // `update_interval_minutes = 0` is never touched automatically.
            start_subscription_sweep(app.handle().clone());
            // The kernel can die at any moment, and nothing else in the app is
            // looking for that: the badge only learns on the next status poll.
            // This thread is the one that notices first.
            watch_engine_exits(app.handle().clone());
            auto_connect(app.handle().clone());
            // Same shape as the auto-connect above, and for the same reason:
            // probing every node is slow enough that doing it inline would hold
            // the first frame. Only runs when the user switched it on.
            test_on_start(app.handle().clone());

            // Every chord comes from the settings, so they can be rebound (and
            // switched off by clearing the text). A shortcut the user cannot
            // find is the same as no shortcut, which is why the settings page
            // shows what is actually registered.
            // The chords live on their own message thread (see `hotkeys`):
            // the plugin route registered them but never received the events.
            install_hotkeys(app.handle());

            // "Start hidden" is applied after the window exists but before the
            // user sees it: hiding later would flash a window first.
            let start_hidden = app
                .state::<AppState>()
                .settings
                .read()
                .start_minimized;
            if let Some(window) = app.get_webview_window("main") {
                ensure_window_reachable(&window);
                if start_hidden {
                    let _ = window.hide();
                    // 启动就藏起来也要走同一段：否则轻量模式在「开机自启从
                    // 托盘起」这条最常见的路径上永远不会生效。
                    set_quiet(app.handle(), true);
                }
            }
            Ok(())
        })
        // What the X button means is a setting, because both readings are
        // legitimate: "get out of the way, keep my tunnel" (tray) and "close
        // the program" (quit, which must also hand the system proxy back).
        // Without a tray there is no way back, so X always quits then.
        .on_window_event(|window, event| {
            if let WindowEvent::CloseRequested { api, .. } = event {
                let app = window.app_handle();
                let hide = tray_is_up(app) && app.state::<AppState>().settings.read().close_to_tray;
                api.prevent_close();
                if hide {
                    let _ = window.hide();
                    set_quiet(app, true);
                } else {
                    quit_cleanly(app);
                }
            }
        })
        .invoke_handler(specta_builder.invoke_handler())
        .build(tauri::generate_context!())
        .expect("error while building X-Matrix")
        .run(|app, event| {
            // Every normal way out has to take the icon away, including the
            // ones that never reach `quit_cleanly`: a session logout, a window
            // destroyed by the OS. Hiding an icon that is already hidden costs
            // nothing.
            if matches!(
                event,
                tauri::RunEvent::ExitRequested { .. } | tauri::RunEvent::Exit
            ) {
                remove_tray(app);
            }
        });
}

/// Connect on launch, if the user asked for it and the last session still
/// resolves to a node whose kernel is installed.
///
/// Runs on its own thread after a short pause so the window paints first: a
/// kernel booting during the first frame makes the app look frozen. Every
/// reason to skip is logged and silent — a launch that cannot connect must
/// still be a usable launch.
fn auto_connect(app: AppHandle) {
    std::thread::spawn(move || {
        std::thread::sleep(std::time::Duration::from_millis(1200));
        let Some(state) = app.try_state::<AppState>() else {
            return;
        };
        let settings = state.settings.read().clone();
        if !settings.auto_connect {
            return;
        }
        let Some(node_id) = settings.last_node_id.clone() else {
            eprintln!("x-matrix: 自动连接跳过，还没有用过的节点");
            return;
        };
        let Some(kind) = settings.last_engine.as_deref().and_then(EngineKind::parse) else {
            eprintln!("x-matrix: 自动连接跳过，不知道上次用的是哪个内核");
            return;
        };
        let Some(runtime) = app.try_state::<std::sync::Arc<EngineRuntime>>() else {
            return;
        };
        let Some(proxy) = app.try_state::<std::sync::Arc<ProxyGuard>>() else {
            return;
        };
        if !runtime.binaries().iter().any(|b| b.kind == kind && b.present) {
            eprintln!("x-matrix: 自动连接跳过，内核目录里没有 {}", kind.as_str());
            return;
        }
        match commands::engine::prepare_start(&state, kind, &node_id)
            .and_then(|request| commands::engine::start_engine(&runtime, &proxy, request))
        {
            Ok(status) => {
                eprintln!("x-matrix: 已自动连接 {}", status.node_name);
                commands::engine::remember_session(&state, kind, &node_id);
                // The tray was built before this thread ran, so its toggle row
                // still says "start"; the kernel is now up.
                refresh_tray(&app);
            }
            Err(error) => eprintln!("x-matrix: 自动连接失败：{error}"),
        }
    });
}

/// One latency round at startup, when the user asked for it.
///
/// Same shape as `auto_connect`: its own thread, every skip and failure only
/// logged, so a slow or dead network can never delay or break the launch. No
/// kernel is needed — the probe is a plain TCP handshake (`net::latency`).
fn test_on_start(app: AppHandle) {
    std::thread::spawn(move || {
        let Some(state) = app.try_state::<AppState>() else {
            return;
        };
        if !state.settings.read().test_on_start {
            return;
        }
        if state.nodes.read().is_empty() {
            eprintln!("x-matrix: 启动时测速跳过，还没有节点");
            return;
        }
        match tauri::async_runtime::block_on(commands::node::probe_nodes(&state, Vec::new())) {
            Ok(probes) => eprintln!("x-matrix: 启动时测速完成，{} 个节点", probes.len()),
            Err(error) => eprintln!("x-matrix: 启动时测速失败（不影响启动）：{error}"),
        }
    });
}

/// Refresh due subscriptions in the background.
///
/// A plain thread, not an async task: `reqwest::blocking` inside is what the
/// refresh path already uses, and one minute of granularity does not need a
/// timer wheel.
fn start_subscription_sweep(app: AppHandle) {
    std::thread::spawn(move || loop {
        std::thread::sleep(std::time::Duration::from_secs(60));
        let Some(state) = app.try_state::<AppState>() else {
            continue;
        };
        let now = crate::services::subscription::now_ms();
        let due: Vec<String> = state
            .subscriptions
            .read()
            .iter()
            .filter(|subscription| subscription.is_due(now))
            .map(|subscription| subscription.id.clone())
            .collect();
        // The sweep may have to stop a kernel whose node a refresh just took
        // away, and it shares the same runtime its refresh route decision uses.
        let kernel = app
            .try_state::<std::sync::Arc<EngineRuntime>>()
            .map(|runtime| Arc::clone(runtime.inner()));
        let proxy = app
            .try_state::<std::sync::Arc<ProxyGuard>>()
            .map(|proxy| Arc::clone(proxy.inner()));
        let running = kernel
            .as_ref()
            .map(|runtime| runtime.status().running)
            .unwrap_or(false);
        for id in due {
            let (Some(kernel), Some(proxy)) = (kernel.as_ref(), proxy.as_ref()) else {
                break;
            };
            match crate::services::subscription::refresh_one_blocking(&state, kernel, proxy, &id, running) {
                Ok(outcome) => {
                    println!(
                        "x-matrix: 订阅「{}」已更新，{} 个节点",
                        outcome.subscription.name, outcome.imported
                    );
                }
                Err(error) => {
                    eprintln!("x-matrix: 订阅 {id} 更新失败：{error}");
                    let mut subscriptions = state.subscriptions.write();
                    if let Some(existing) = subscriptions.iter_mut().find(|s| s.id == id) {
                        existing.last_error = Some(error.to_string());
                        existing.updated_at_ms = Some(crate::services::subscription::now_ms());
                    }
                }
            }
        }

        // Rule sets share the tick: they are the same kind of remote document,
        // and a second timer would only be another thing to reason about.
        for (name, outcome) in crate::services::ruleset::refresh_due_sets(&state, now) {
            match outcome {
                Ok(count) => println!("x-matrix: 规则集「{name}」已更新，{count} 条规则"),
                Err(error) => eprintln!("x-matrix: 规则集「{name}」更新失败：{error}"),
            }
        }
    });
}

/// Watch the kernel for a death nobody asked for, once a second.
///
/// `status()` is the only place that can see a kernel exit — the process handle
/// lives behind the runtime's mutex — so polling is the discovery mechanism.
/// What this thread changes is *who* polls: without it, a dead kernel waits for
/// the window to ask, and a minimized app never does.
///
/// It runs for the life of the process on purpose: a kernel can be started,
/// crash, be restarted, and crash again, and each death is news.
fn watch_engine_exits(app: AppHandle) {
    std::thread::spawn(move || loop {
        std::thread::sleep(std::time::Duration::from_millis(1000));
        let Some(runtime) = app.try_state::<Arc<EngineRuntime>>() else {
            // Managed state is gone, so the app is on its way out; this thread
            // must die with it instead of holding the handle forever.
            return;
        };
        // One status call does both jobs: it reaps the dead kernel and records
        // the exit code it just saw.
        let _ = runtime.status();
        let Some(code) = runtime.take_unexpected_exit() else {
            continue;
        };
        // The tunnel is gone but Windows may still be routing everything through it.
        // Handing the proxy back here is what keeps a crash from becoming "no internet
        // at all"; a failure is reported and must not stop the notification.
        // Released before the emit on purpose: the listener re-reads the proxy badge
        // and must not see our old "已接管" state.
        let released = match app.try_state::<Arc<ProxyGuard>>() {
            Some(guard) => match guard.release_if_active() {
                Ok(released) => released,
                Err(error) => {
                    eprintln!("x-matrix: 内核退出后交还系统代理失败（不影响通知）：{error}");
                    false
                }
            },
            None => false,
        };
        if released {
            eprintln!("x-matrix: 内核退出后已交还系统代理");
        }
        // `--quit` and the X button go through `stop()` first, and a stop marks
        // the exit as expected — so this branch is never reached on those
        // paths, rather than suppressed with a flag here.
        if let Err(error) = app.emit("engine://exited", code) {
            eprintln!("x-matrix: 内核退出事件推送失败：{error}");
        }
        notify_engine_exit(&app, code, released);
    });
}

/// Tell the user the kernel died without waiting for them to open the window.
///
/// A notification is a courtesy, not part of the lifecycle: a denied permission
/// or a platform without a notification service prints one line and the watcher
/// carries on. It must never panic, and never be the reason a start/stop fails.
fn notify_engine_exit(app: &AppHandle, code: i32, released_proxy: bool) {
    use tauri_plugin_notification::NotificationExt;

    // Assembled here, so it cannot reuse `src/i18n/*`: the backend has no
    // access to the webview bundle. One branch per language; a store without a
    // language (or an unreadable one) reads as Simplified Chinese, the default.
    let language = app
        .try_state::<AppState>()
        .map(|state| state.settings.read().language)
        .unwrap_or(crate::domain::settings::Language::Zh);
    // The proxy sentence only appears when the watcher actually handed it back:
    // claiming "网络已恢复直连" after a failed restore would be a lie the user
    // discovers by trying to browse.
    let (title, body) = match language {
        crate::domain::settings::Language::En => {
            let mut body =
                format!("A kernel died on its own (code {code}). Open Logs to see what it said.");
            if released_proxy {
                body.push_str(" The system proxy was handed back, so the network goes direct again.");
            }
            ("X-Matrix · kernel exited", body)
        }
        crate::domain::settings::Language::ZhTw => {
            let mut body = format!("內核意外結束（代碼 {code}），點「日誌」看它最後說了什麼。");
            if released_proxy {
                body.push_str("系統代理已交還，網路已恢復直連。");
            }
            ("X-Matrix · 內核已結束", body)
        }
        crate::domain::settings::Language::Zh => {
            let mut body = format!("内核意外退出（代码 {code}），点「日志」看它最后说了什么。");
            if released_proxy {
                body.push_str("系统代理已交还，网络已恢复直连。");
            }
            ("X-Matrix · 内核已退出", body)
        }
    };

    // Log both outcomes: without the success line a silent toast setting on the
    // machine looks exactly like a notification that was never attempted.
    match app.notification().builder().title(title).body(body).show() {
        Ok(()) => eprintln!("x-matrix: 内核退出通知已发送（退出码 {code}）"),
        Err(error) => eprintln!("x-matrix: 内核退出通知发送失败（不影响主流程）：{error}"),
    }
}

/// Whether a tray icon exists, so closing the window can hide instead of quit.
struct TrayAvailable(bool);

fn tray_is_up(app: &AppHandle) -> bool {
    app.try_state::<TrayAvailable>()
        .map(|state| state.0)
        .unwrap_or(false)
}

/// The tray icon and its menu.
///
/// The icon is held in managed state on purpose: the icon leaves the
/// notification area when its last handle is dropped, so a local binding would
/// make the tray disappear the moment setup returned. The slot is an `Option`
/// so the exit path can take the icon out and drop it while the process is
/// still alive — that drop is the only thing that issues `NIM_DELETE`, whereas
/// `set_visible(false)` just tells the shell to hide a button it keeps.
struct TraySlot(Mutex<Option<TrayIcon<tauri::Wry>>>);

fn build_tray(app: &mut tauri::App) -> Result<(), Box<dyn std::error::Error>> {
    // One line per process lifetime, so a log that shows two rows is proof that
    // something really did build a second icon.
    static TRAY_BUILDS: AtomicUsize = AtomicUsize::new(0);
    let build = TRAY_BUILDS.fetch_add(1, Ordering::Relaxed) + 1;
    eprintln!("x-matrix: 创建托盘图标 pid={} 第 {} 次", std::process::id(), build);

    let menu = tray::build(app.handle())?;
    let icon = app
        .default_window_icon()
        .cloned()
        .ok_or("打包里没有应用图标，托盘做不出来")?;

    let tray = TrayIconBuilder::with_id("main")
        .icon(icon)
        .tooltip("X-Matrix")
        .menu(&menu)
        .show_menu_on_left_click(false)
        .on_menu_event(|app, event| match event.id.as_ref() {
            "show" => reveal(app),
            "toggle" => toggle_kernel(app),
            "quit" => quit_cleanly(app),
            // Everything else is a node or a proxy mode picked from a submenu.
            other => tray::on_row(app, other),
        })
        .on_tray_icon_event(|tray, event| {
            if let TrayIconEvent::Click {
                button: MouseButton::Left,
                button_state: MouseButtonState::Up,
                ..
            } = event
            {
                reveal(tray.app_handle());
            }
        })
        .build(app)?;

    app.manage(TraySlot(Mutex::new(Some(tray))));
    set_tray_tooltip(app.handle());
    Ok(())
}

/// Start or stop the kernel from the tray.
///
/// Same sequence as the buttons in the window (start = kernel then proxy,
/// stop = proxy then kernel); the only difference is that there is no UI to
/// report an error to, so failures go to the console and the tooltip.
fn toggle_kernel(app: &AppHandle) {
    let Some(runtime) = app.try_state::<Arc<EngineRuntime>>() else {
        return;
    };
    let runtime = Arc::clone(runtime.inner());
    let Some(proxy) = app.try_state::<Arc<ProxyGuard>>() else {
        return;
    };
    let proxy = Arc::clone(proxy.inner());
    let app = app.clone();
    std::thread::spawn(move || {
        let result = if runtime.status().running {
            proxy
                .disable()
                .and_then(|()| runtime.stop())
                .map(|_| ())
        } else {
            match app.try_state::<AppState>() {
                Some(state) => {
                    let settings = state.settings.read().clone();
                    let node_id = settings.last_node_id.clone().unwrap_or_default();
                    let kind = settings
                        .last_engine
                        .as_deref()
                        .and_then(EngineKind::parse)
                        .unwrap_or(EngineKind::Xray);
                    if node_id.is_empty() {
                        Err(crate::error::AppError::InvalidInput(
                            "还没有选过节点，先在窗口里选一个".into(),
                        ))
                    } else {
                        commands::engine::prepare_start(&state, kind, &node_id)
                            .and_then(|request| {
                                commands::engine::start_engine(&runtime, &proxy, request)
                            })
                            .map(|_| ())
                    }
                }
                None => Ok(()),
            }
        };
        if let Err(error) = result {
            eprintln!("x-matrix: 托盘操作失败：{error}");
        }
        refresh_tray(&app);
    });
}

/// Make the toggle label and the tooltip describe what is actually running.
pub fn refresh_tray(app: &AppHandle) {
    let Some(tray) = app.tray_by_id("main") else {
        return;
    };

    // Rebuild rather than patch: the check marks on the node rows and the
    // start/stop wording all move together, and a half-updated menu is how you
    // end up clicking "stop" while the kernel is already stopped.
    match tray::build(app) {
        Ok(menu) => {
            let _ = tray.set_menu(Some(menu));
        }
        Err(error) => eprintln!("x-matrix: 托盘菜单重建失败：{error}"),
    }

    set_tray_tooltip(app);
}

/// The tooltip is the only part of the tray that is not rebuilt: it carries the
/// live node name and port, which change without the menu changing.
fn set_tray_tooltip(app: &AppHandle) {
    let Some(tray) = app.tray_by_id("main") else {
        return;
    };
    let status = app
        .try_state::<Arc<EngineRuntime>>()
        .map(|runtime| runtime.status())
        .unwrap_or_default();
    // The HTTP inbound, i.e. the port the system proxy and a browser would
    // use; with a split the configured mixed port is not listening.
    let tooltip = if status.running {
        format!("X-Matrix · {} · :{}", status.node_name, status.http_port)
    } else {
        "X-Matrix · 未连接".to_string()
    };
    let _ = tray.set_tooltip(Some(tooltip));
}

/// Keep a restored window reachable.
///
/// The geometry plugin replays the last position verbatim, and a saved position
/// can point at a monitor that is gone — unplugged dock, projector, VM session
/// with a different resolution. Restoring an invisible window is worse than
/// forgetting where it was, so a window that lands on no monitor at all is
/// re-centred on the primary one.
fn ensure_window_reachable(window: &tauri::WebviewWindow) {
    let Ok(position) = window.outer_position() else {
        return;
    };
    let Ok(size) = window.outer_size() else {
        return;
    };
    let monitors = window.available_monitors().unwrap_or_default();
    if monitors.is_empty() {
        return;
    }
    let overlaps_any = monitors.iter().any(|monitor| {
        let origin = monitor.position();
        let area = monitor.size();
        let left = position.x.max(origin.x);
        let top = position.y.max(origin.y);
        let right = (position.x + size.width as i32).min(origin.x + area.width as i32);
        let bottom = (position.y + size.height as i32).min(origin.y + area.height as i32);
        right > left && bottom > top
    });
    if !overlaps_any {
        let _ = window.center();
    }
}

/// Wires every chord to the window: start/stop, show/hide, mode, test-all.
///
/// Registration is best effort — another proxy client may already own the
/// combination, and an app that refuses to start over a shortcut would be
/// worse than one without them. The failure is only logged.
fn install_hotkeys(app: &AppHandle) {
    let app_handle = app.clone();
    // Read the saved chords under the same lock the save path takes, so a
    // startup racing a save still registers one coherent set.
    let (toggle, window, mode, test_all) = {
        let settings = app.state::<AppState>().settings.read().clone();
        (
            hotkeys::parse_optional(&settings.hotkey_toggle).ok().flatten(),
            hotkeys::parse_optional(&settings.hotkey_window).ok().flatten(),
            hotkeys::parse_optional(&settings.hotkey_mode).ok().flatten(),
            hotkeys::parse_optional(&settings.hotkey_test_all).ok().flatten(),
        )
    };
    hotkeys::install(
        move |chord| match chord {
            hotkeys::Chord::Toggle => toggle_kernel(&app_handle),
            hotkeys::Chord::Window => toggle_window(&app_handle),
            hotkeys::Chord::Mode => cycle_mode(&app_handle),
            hotkeys::Chord::TestAll => test_all_nodes(&app_handle),
        },
        toggle,
        window,
        mode,
        test_all,
    );
}

/// One press of the mode chord: store the next mode, and if a kernel is running
/// re-render it on the same ports through the same swap the UI uses.
///
/// The mode is saved even when nothing is running — the tray and the settings
/// page have to show what the user just picked, and the next start reads it
/// from the store. Every failure is logged only: a hotkey that throws a dialog
/// nobody asked for would be worse than one that quietly did nothing.
fn cycle_mode(app: &AppHandle) {
    let Some(state) = app.try_state::<AppState>() else {
        return;
    };
    let next = {
        let mut settings = state.settings.write();
        let next = domain::settings::next_mode(settings.mode);
        settings.mode = next;
        next
    };
    if let Err(error) = state.persist() {
        // The in-memory value is what the UI reads, so the switch still looks
        // applied; only the store write failed, which is worth a line, not a
        // panic and not a silent rollback.
        eprintln!("x-matrix: 热键切换模式后保存失败：{error}");
    }
    let Some(runtime) = app.try_state::<Arc<EngineRuntime>>() else {
        return;
    };
    let status = runtime.status();
    if !status.running {
        refresh_tray(app);
        return;
    }
    let Some(proxy) = app.try_state::<Arc<ProxyGuard>>() else {
        return;
    };
    // The running kernel knows what it was started with; the settings are the
    // fallback for the moment between a start and `remember_session`.
    let kind = status.kind.or_else(|| {
        state
            .settings
            .read()
            .last_engine
            .as_deref()
            .and_then(EngineKind::parse)
    });
    let node_id = status
        .node_id
        .clone()
        .or_else(|| state.settings.read().last_node_id.clone());
    let (Some(kind), Some(node_id)) = (kind, node_id) else {
        eprintln!(
            "x-matrix: 热键切到 {next:?} 模式，但不知道当前用的是哪个内核/节点，模式已保存，下次启动生效"
        );
        refresh_tray(app);
        return;
    };
    match tauri::async_runtime::block_on(commands::engine::apply_engine(
        app,
        kind,
        &node_id,
        &state,
        Arc::clone(&runtime),
        Arc::clone(&proxy),
    )) {
        Ok(_) => {
            eprintln!("x-matrix: 热键切到 {next:?} 模式，内核已按新配置重启");
            refresh_tray(app);
        }
        Err(error) => {
            eprintln!("x-matrix: 热键切到 {next:?} 模式后重启内核失败（模式已保存）：{error}");
        }
    }
}

/// One press of the "test all" chord: the same full round the nodes page runs,
/// on its own thread so the hotkey message loop stays free to pump chords.
fn test_all_nodes(app: &AppHandle) {
    let app = app.clone();
    std::thread::spawn(move || {
        let Some(state) = app.try_state::<AppState>() else {
            return;
        };
        match tauri::async_runtime::block_on(commands::node::probe_nodes(&state, Vec::new())) {
            Ok(probes) => eprintln!("x-matrix: 热键测速完成，{} 个节点", probes.len()),
            Err(error) => eprintln!("x-matrix: 热键测速失败：{error}"),
        }
    });
}

/// Bring the window back from the tray (or from minimised).
fn reveal(app: &AppHandle) {
    if let Some(window) = app.get_webview_window("main") {
        let _ = window.show();
        let _ = window.unminimize();
        let _ = window.set_focus();
        // 先让窗口真的在屏幕上，再恢复刷新：界面回来时第一眼看到的必须是
        // 刚拉过的数字，而不是几十分钟前那一份。
        set_quiet(app, false);
    }
}

/// 窗口从屏幕上消失/回来时统一走这里：轻量模式开着就把内存目标压下去，
/// 并通知界面暂停或恢复刷新。失败只打日志，不能挡住隐藏窗口。
fn set_quiet(app: &AppHandle, quiet: bool) {
    // 单实例插件可能在 setup 之前就把 `reveal` 叫到这里，那时 AppState 还
    // 没挂上：按「没开轻量模式」处理，只发事件，不碰系统调用。
    let lite = app
        .try_state::<AppState>()
        .map(|state| state.settings.read().lite_mode)
        .unwrap_or(false);
    if lite {
        // 两半分开记日志：工作集回收和界面内存目标是两条不同的系统路径，
        // 一条成一条败时必须看得出是哪一条，不能合并成「轻量模式失败」。
        let mut notes: Vec<String> = Vec::new();
        if let Err(error) = crate::power::set_background(quiet) {
            notes.push(format!("回收工作集没成：{error}"));
        }
        match app.get_webview_window("main") {
            Some(window) => {
                if let Err(error) = crate::power::set_webview_memory(&window, quiet) {
                    notes.push(format!("界面内存目标没设成：{error}"));
                }
            }
            None => notes.push("找不到主窗口".to_string()),
        }
        if notes.is_empty() {
            eprintln!(
                "x-matrix: 轻量模式{}：{}",
                if quiet { "开" } else { "关" },
                if quiet {
                    "界面内存目标已降到低，刷新暂停"
                } else {
                    "界面内存目标已恢复，刷新恢复"
                }
            );
        } else {
            // 失败只记录：窗口该隐藏照隐藏，界面照常收到下面那条事件。
            eprintln!(
                "x-matrix: 轻量模式{}，但{}",
                if quiet { "开" } else { "关" },
                notes.join("；")
            );
        }
    }
    // 这条事件无论开关都发：界面靠它决定停不停表，而不是自己猜窗口状态。
    let _ = app.emit("xm:quiet", quiet);
}

/// Hide the window without touching the tunnel — the whole reason this runs
/// from a global chord is that the user is working in another app.
fn toggle_window(app: &AppHandle) {
    let Some(window) = app.get_webview_window("main") else {
        eprintln!("x-matrix: 显隐快捷键找不到主窗口");
        return;
    };
    eprintln!(
        "x-matrix: 显隐窗口 visible={:?} minimized={:?}",
        window.is_visible(),
        window.is_minimized()
    );
    let hidden = !window.is_visible().unwrap_or(true) || window.is_minimized().unwrap_or(false);
    if hidden {
        reveal(app);
    } else {
        let _ = window.hide();
        set_quiet(app, true);
    }
}

/// Whether this process was asked to quit rather than to run.
///
/// The flag is matched exactly: a path or a node name that merely contains
/// `--quit` must not turn a normal launch into a shutdown.
fn wants_quit<S: AsRef<str>>(args: impl IntoIterator<Item = S>) -> bool {
    args.into_iter().any(|arg| arg.as_ref() == "--quit")
}

/// Take the icon out of the notification area for good.
///
/// `set_visible(false)` is not enough: it asks the shell to hide a button it
/// keeps, so every restart leaves one more invisible entry behind, and Windows
/// keeps a dead icon in the tray until the pointer sweeps over it. A row of
/// those looks like the app spawned several copies. `TrayIcon` is reference
/// counted and the platform icon is deleted only when the last clone is
/// dropped, so both handles are released here: the one in managed state and
/// the one the resource table registered.
fn remove_tray(app: &AppHandle) {
    if let Some(slot) = app.try_state::<TraySlot>() {
        if let Ok(mut held) = slot.0.lock() {
            drop(held.take());
        }
    }
    drop(app.remove_tray_by_id("main"));
}

/// Set while an exit is under way. The window close path, the tray Quit row and
/// a `--quit` process talking to the running instance can all reach
/// `quit_cleanly` within the same moment; only the first one does the work.
static QUITTING: AtomicBool = AtomicBool::new(false);

/// Quit on purpose: give the system proxy back and stop the kernel *before*
/// the process disappears, rather than relying on destructors at exit.
fn quit_cleanly(app: &AppHandle) {
    // The Windows exit path and the `--quit` path both land here, so the work
    // happens once and the second caller just returns.
    if QUITTING.swap(true, Ordering::SeqCst) {
        return;
    }
    if let Some(guard) = app.try_state::<Arc<ProxyGuard>>() {
        let _ = guard.disable();
    }
    if let Some(runtime) = app.try_state::<Arc<EngineRuntime>>() {
        let _ = runtime.stop();
    }
    remove_tray(app);
    // `Shell_NotifyIconW(NIM_DELETE)` is a cross-process call into explorer and
    // the shell retires the button asynchronously: exiting in the same tick can
    // leave the icon behind. A short pause is enough for it to be processed.
    std::thread::sleep(std::time::Duration::from_millis(150));
    app.exit(0);
}

#[cfg(windows)]
fn windows_proxy() -> sysproxy::WindowsProxy {
    sysproxy::WindowsProxy::new()
}

#[cfg(test)]
mod tests {
    use super::wants_quit;

    #[test]
    fn a_quit_launch_is_recognised() {
        assert!(wants_quit(["X-Matrix.exe", "--quit"]));
        assert!(wants_quit(vec!["X-Matrix.exe".to_string(), "--quit".to_string()]));
    }

    #[test]
    fn a_plain_launch_does_not_quit() {
        assert!(!wants_quit(["X-Matrix.exe"]));
        assert!(!wants_quit(Vec::<String>::new()));
        assert!(!wants_quit(["X-Matrix.exe", "--quit-later"]));
    }

    #[test]
    fn a_quit_launch_elsewhere_on_the_command_line_is_not_the_flag() {
        assert!(!wants_quit([r"C:\--quit\x.exe"]));
        assert!(!wants_quit(["--quitter"]));
    }
}
