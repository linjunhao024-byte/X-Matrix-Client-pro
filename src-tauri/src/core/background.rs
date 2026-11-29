//! The six behaviours that used to live only inside Tauri's `run()`.
//!
//! A `--serve` core is a full application life-support process: a windowless
//! client may never call `engine_start` by hand, and nobody is polling for a
//! kernel that died. So the same background work the GUI starts in `lib.rs`
//! has to run here as well — otherwise using the Avalonia shell means:
//! "connect on launch" does nothing, a crashed kernel keeps its `running` badge,
//! subscriptions never refresh on their own, and a proxy snapshot from a hard
//! exit is never handed back.
//!
//! These functions are started *only* by [`super::serve`]. The Tauri build never
//! reaches this module: `run()` starts the identical work inline (see the
//! `auto_connect` / `test_on_start` / `start_subscription_sweep` /
//! `watch_engine_exits` / `ProxyGuard::recover` sites in `lib.rs`). One process
//! is one or the other — `main.rs` forks on `--serve` before `run()` — so the
//! two copies can never both run: there is no `--serve` inside a Tauri launch,
//! and no Tauri launch inside a `--serve` process.
//!
//! Failure policy: every background action logs and returns. None of them may
//! panic, because a panic in a detached thread is silent and would leave the
//! user with a core that looks alive but does nothing. The log channel is
//! `stderr`, the same place [`super::server`] already writes its lifecycle
//! lines (`x-matrix core: …`), which the launcher folds into
//! `logs/core.out.log`.
//!
//! Every loop and one-shot checks [`CoreContext::is_shutting_down`], and the
//! periodic sleeps are sliced (mirrors `engine/groupwatch.rs`) so `/shutdown`
//! is honoured within half a second instead of after a full interval.

use std::sync::Arc;
use std::thread::{self, JoinHandle};
use std::time::{Duration, Instant};

use crate::domain::Settings;
use crate::engine::EngineKind;
use crate::services::{node as svc_node, ruleset as svc_ruleset, subscription as svc_subscription};

use super::CoreContext;

/// How long `auto_connect` waits before touching the kernel.
///
/// Same 1.2 s as `lib.rs`: a kernel booting during the first frame makes an
/// attached UI look frozen, and the UI needs a moment to paint first.
const AUTO_CONNECT_DELAY: Duration = Duration::from_millis(1_200);

/// Subscription/ruleset sweep cadence. Matches `lib.rs:327`'s one minute.
const SWEEP_INTERVAL: Duration = Duration::from_secs(60);

/// Kernel-exit poll cadence. Matches `lib.rs:395`'s one second: the kernel
/// handle lives behind the runtime mutex, so polling `status()` is the only way
/// to notice a death nobody asked for.
const EXIT_POLL_INTERVAL: Duration = Duration::from_secs(1);

/// Largest step in any sliced sleep, so a stop request is seen quickly.
const SLEEP_SLICE: Duration = Duration::from_millis(500);

/// Whether to auto-connect on start, decided from settings alone.
///
/// Pure on purpose: the decision rules are the interesting part and must be
/// testable without a kernel, a socket or an `AppHandle`. The presence of the
/// kernel binary is checked by the caller (it needs the runtime), which is why
/// the decision carries the *intent*, not the success.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum AutoConnect {
    /// Start `node_id` with `kind`.
    Connect { kind: EngineKind, node_id: String },
    /// Do nothing; the reason is a log line.
    Skip(&'static str),
}

/// Decide the auto-connect action from settings.
///
/// Mirrors the three skip branches in `lib.rs`'s `auto_connect`: switched off,
/// no remembered node, unknown remembered kernel. A caller that has a target
/// still has to confirm the binary is present before it starts anything.
pub fn plan_auto_connect(settings: &Settings) -> AutoConnect {
    if !settings.auto_connect {
        return AutoConnect::Skip("未开启自动连接");
    }
    let Some(node_id) = settings.last_node_id.clone() else {
        return AutoConnect::Skip("自动连接跳过，还没有用过的节点");
    };
    let Some(kind) = settings.last_engine.as_deref().and_then(EngineKind::parse) else {
        return AutoConnect::Skip("自动连接跳过，不知道上次用的是哪个内核");
    };
    AutoConnect::Connect { kind, node_id }
}

/// Whether the startup latency round should run, given the node count.
///
/// Same two guards as `lib.rs`'s `test_on_start`: opt-in, and there has to be
/// something to probe. Returns the skip reason when it should not run.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum StartProbe {
    Run,
    Skip(&'static str),
}

pub fn plan_test_on_start(settings: &Settings, node_count: usize) -> StartProbe {
    if !settings.test_on_start {
        return StartProbe::Skip("未开启启动时测速");
    }
    if node_count == 0 {
        return StartProbe::Skip("启动时测速跳过，还没有节点");
    }
    StartProbe::Run
}

/// Owns the handles of the loops this module spawned, so `serve()` can wait for
/// them after `/shutdown` and leave nothing running behind the endpoint file's
/// removal.
pub struct Background {
    loops: Vec<JoinHandle<()>>,
}

impl Background {
    /// Wait for every loop to observe the shutdown flag and return.
    ///
    /// The one-shot startup tasks (`auto_connect`, `test_on_start`) are spawned
    /// detached on purpose: each checks the flag before doing anything heavy,
    /// and the process exits immediately after `serve()` returns, so a straggler
    /// cannot outlive the core. Only the periodic loops are joined, because they
    /// are the threads that would otherwise poll forever.
    pub fn join(self) -> usize {
        let count = self.loops.len();
        for handle in self.loops {
            let _ = handle.join();
        }
        count
    }
}

/// Start every background behaviour. Called once, from [`super::serve`].
///
/// Order matters, and copies `lib.rs`'s setup:
/// 1. hand back a proxy snapshot a previous hard exit left behind, *before*
///    anything else can look at the proxy;
/// 2. spawn the exit watcher and the sweep (periodic);
/// 3. spawn auto-connect and the startup probe (one-shot, each on its own
///    thread so a slow kernel or a dead network never delays `serve()`).
pub fn start(context: &Arc<CoreContext>) -> Background {
    recover_proxy(context);

    let mut loops = Vec::new();
    {
        let context = Arc::clone(context);
        loops.push(thread::spawn(move || watch_engine_exits(context)));
    }
    {
        let context = Arc::clone(context);
        loops.push(thread::spawn(move || subscription_sweep(context)));
    }

    {
        let context = Arc::clone(context);
        thread::spawn(move || auto_connect(context));
    }
    {
        let context = Arc::clone(context);
        thread::spawn(move || test_on_start(context));
    }

    Background { loops }
}

/// Hand back the system proxy if a snapshot survived the last run.
///
/// `lib.rs:134`'s exact shape, including the `let read = …` binding: reading the
/// ports inline would make `[read.mixed_port, …]` borrow a temporary that is
/// dropped before the array is used (E0716). The three ports are "ours" so the
/// recovery does not mistake a foreign proxy for its own stale one.
fn recover_proxy(context: &CoreContext) {
    let own_ports = {
        let read = context.state.settings.read();
        [read.mixed_port, read.http_port, read.socks_port]
    };
    match context.proxy.recover(&own_ports) {
        Ok(true) => eprintln!("x-matrix core: 已恢复上次异常退出前的系统代理设置"),
        Ok(false) => {}
        Err(error) => eprintln!("x-matrix core: 恢复系统代理设置失败：{error}"),
    }
}

/// One latency round at startup, when enabled. One-shot; never blocks `serve()`.
///
/// Matches `test_on_start` in `lib.rs`: no kernel is needed (the probe is a
/// plain TCP handshake), every skip and failure is only logged.
fn test_on_start(context: Arc<CoreContext>) {
    let settings = context.state.settings.read().clone();
    let node_count = context.state.nodes.read().len();
    match plan_test_on_start(&settings, node_count) {
        StartProbe::Skip(reason) => {
            eprintln!("x-matrix core: {reason}");
            return;
        }
        StartProbe::Run => {}
    }
    if context.is_shutting_down() {
        return;
    }
    match svc_node::test_nodes_latency(
        &context.state,
        svc_node::IdsArgs { ids: Vec::new() },
    ) {
        Ok(probes) => eprintln!("x-matrix core: 启动时测速完成，{} 个节点", probes.len()),
        Err(error) => eprintln!("x-matrix core: 启动时测速失败（不影响启动）：{error}"),
    }
}

/// Connect on launch, if the user asked for it. One-shot; mirrors `lib.rs`.
fn auto_connect(context: Arc<CoreContext>) {
    if !sleep_until(Instant::now() + AUTO_CONNECT_DELAY, &context) {
        return;
    }
    let settings = context.state.settings.read().clone();
    let (kind, node_id) = match plan_auto_connect(&settings) {
        AutoConnect::Connect { kind, node_id } => (kind, node_id),
        AutoConnect::Skip(reason) => {
            eprintln!("x-matrix core: {reason}");
            return;
        }
    };
    // The remembered kernel may not be installed on this machine; starting it
    // would fail with a confusing "file not found", so skip with a clear line.
    if !context
        .runtime
        .binaries()
        .iter()
        .any(|binary| binary.kind == kind && binary.present)
    {
        eprintln!(
            "x-matrix core: 自动连接跳过，内核目录里没有 {}",
            kind.as_str()
        );
        return;
    }
    if context.is_shutting_down() {
        return;
    }
    match crate::services::engine::prepare_start(&context.state, kind, &node_id)
        .and_then(|request| {
            crate::services::engine::start_engine(&context.runtime, &context.proxy, request)
        }) {
        Ok(status) => {
            eprintln!("x-matrix core: 已自动连接 {}", status.node_name);
            crate::services::engine::remember_session(&context.state, kind, &node_id);
        }
        Err(error) => eprintln!("x-matrix core: 自动连接失败：{error}"),
    }
}

/// Watch the kernel for a death nobody asked for, once a second.
///
/// `status()` both reaps the dead kernel and records its exit code; taking
/// `take_unexpected_exit` afterwards is destructive, so one death is reported
/// exactly once. The runtime has no `AppHandle` here, so the "hand the proxy
/// back" half of `lib.rs`'s watcher is kept and the notification half is not:
/// there is no window to notify.
fn watch_engine_exits(context: Arc<CoreContext>) {
    loop {
        if context.is_shutting_down() {
            return;
        }
        let _ = context.runtime.status();
        if let Some(code) = context.runtime.take_unexpected_exit() {
            let released = match context.proxy.release_if_active() {
                Ok(released) => released,
                Err(error) => {
                    eprintln!("x-matrix core: 内核退出后交还系统代理失败（不影响后续）：{error}");
                    false
                }
            };
            if released {
                eprintln!("x-matrix core: 内核意外退出（退出码 {code}），已交还系统代理");
            } else {
                eprintln!("x-matrix core: 内核意外退出（退出码 {code}）");
            }
        }
        if !sleep_until(Instant::now() + EXIT_POLL_INTERVAL, &context) {
            return;
        }
    }
}

/// Refresh due subscriptions (and, on the same tick, due rule sets), one minute
/// apart — the cadence `lib.rs`'s `start_subscription_sweep` uses.
///
/// Both are the same kind of remote document, so they share the tick; a second
/// timer would only be another thing to reason about. A failed refresh is
/// recorded on the source itself (`record_refresh_error`), the same way the
/// GUI sweep does, so a silently dead subscription shows up as a red row.
fn subscription_sweep(context: Arc<CoreContext>) {
    loop {
        if !sleep_until(Instant::now() + SWEEP_INTERVAL, &context) {
            return;
        }
        let now = svc_subscription::now_ms();
        let due = svc_subscription::due_subscription_ids(&context.state, now);
        let running = context.runtime.status().running;
        for id in due {
            if context.is_shutting_down() {
                return;
            }
            match svc_subscription::refresh_one_blocking(
                &context.state,
                &context.runtime,
                &context.proxy,
                &id,
                running,
            ) {
                Ok(outcome) => println!(
                    "x-matrix core: 订阅「{}」已更新，{} 个节点",
                    outcome.subscription.name, outcome.imported
                ),
                Err(error) => {
                    eprintln!("x-matrix core: 订阅 {id} 更新失败：{error}");
                    svc_subscription::record_refresh_error(&context.state, &id, &error.to_string());
                }
            }
        }

        for (name, outcome) in svc_ruleset::refresh_due_sets(&context.state, now) {
            match outcome {
                Ok(count) => println!("x-matrix core: 规则集「{name}」已更新，{count} 条规则"),
                Err(error) => eprintln!("x-matrix core: 规则集「{name}」更新失败：{error}"),
            }
        }
    }
}

/// Sleep until `deadline`, waking early when shutdown is requested.
///
/// Returns `true` if the deadline was reached, `false` if a shutdown cut the
/// wait short. Sliced so a stop is honoured within [`SLEEP_SLICE`] rather than
/// after a full minute.
fn sleep_until(deadline: Instant, context: &CoreContext) -> bool {
    loop {
        if context.is_shutting_down() {
            return false;
        }
        let left = deadline.saturating_duration_since(Instant::now());
        if left.is_zero() {
            return true;
        }
        thread::sleep(left.min(SLEEP_SLICE));
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn settings() -> Settings {
        Settings::default()
    }

    #[test]
    fn auto_connect_is_off_by_default() {
        assert_eq!(
            plan_auto_connect(&settings()),
            AutoConnect::Skip("未开启自动连接")
        );
    }

    #[test]
    fn auto_connect_needs_a_remembered_node() {
        let mut settings = settings();
        settings.auto_connect = true;
        assert_eq!(
            plan_auto_connect(&settings),
            AutoConnect::Skip("自动连接跳过，还没有用过的节点")
        );
    }

    #[test]
    fn auto_connect_needs_a_known_kernel() {
        let mut settings = settings();
        settings.auto_connect = true;
        settings.last_node_id = Some("n1".into());
        settings.last_engine = Some("not-a-kernel".into());
        assert_eq!(
            plan_auto_connect(&settings),
            AutoConnect::Skip("自动连接跳过，不知道上次用的是哪个内核")
        );
    }

    #[test]
    fn auto_connect_targets_the_remembered_pair() {
        let mut settings = settings();
        settings.auto_connect = true;
        settings.last_node_id = Some("n1".into());
        settings.last_engine = Some("sing-box".into());
        assert_eq!(
            plan_auto_connect(&settings),
            AutoConnect::Connect {
                kind: EngineKind::SingBox,
                node_id: "n1".into(),
            }
        );
    }

    #[test]
    fn auto_connect_accepts_xray_as_the_last_kernel() {
        let mut settings = settings();
        settings.auto_connect = true;
        settings.last_node_id = Some("n2".into());
        settings.last_engine = Some("xray".into());
        assert_eq!(
            plan_auto_connect(&settings),
            AutoConnect::Connect {
                kind: EngineKind::Xray,
                node_id: "n2".into(),
            }
        );
    }

    #[test]
    fn the_startup_probe_is_opt_in() {
        assert_eq!(
            plan_test_on_start(&settings(), 5),
            StartProbe::Skip("未开启启动时测速")
        );
    }

    #[test]
    fn the_startup_probe_needs_nodes() {
        let mut settings = settings();
        settings.test_on_start = true;
        assert_eq!(
            plan_test_on_start(&settings, 0),
            StartProbe::Skip("启动时测速跳过，还没有节点")
        );
        assert_eq!(plan_test_on_start(&settings, 3), StartProbe::Run);
    }
}
