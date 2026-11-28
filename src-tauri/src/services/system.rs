//! System information that a headless core can answer on its own: what this
//! build is, whether a newer one exists, and what the outside world sees as our
//! address.
//!
//! Everything that needs a window — opening Explorer, picking a file, theming
//! the title bar, restarting the process — stays in the command file and is
//! listed in `NOT_ROUTED`. What is here is the part that means the same thing
//! without a UI.

use std::sync::Arc;

use serde::Serialize;
use specta::Type;

use crate::engine::EngineRuntime;
use crate::error::{AppError, AppResult};

#[derive(Debug, Clone, Serialize, Type)]
pub struct AppInfo {
    pub name: String,
    pub version: String,
    pub platform: String,
    pub arch: String,
}

/// Cheap liveness probe for the contract layer: if this renders, the whole
/// Rust -> bindings.ts -> Vue chain is wired correctly.
pub fn app_info() -> AppInfo {
    AppInfo {
        name: "X-Matrix".into(),
        version: env!("CARGO_PKG_VERSION").into(),
        platform: std::env::consts::OS.into(),
        arch: std::env::consts::ARCH.into(),
    }
}

/// Ask the release feed whether a newer build exists.
///
/// Network-bound; the Tauri shell moves it off the IPC thread so the window
/// stays usable while the answer is late.
pub fn check_update() -> AppResult<crate::update::UpdateStatus> {
    crate::update::check(env!("CARGO_PKG_VERSION"))
}

/// The address the outside world sees, and how the request reached it.
///
/// `via` is the honest half of the answer: an address read while the tunnel is
/// down belongs to this machine, and showing it without saying so would look
/// like traffic went through a proxy when it did not.
#[derive(Debug, Clone, Serialize, Type)]
pub struct ExitIp {
    /// The address exactly as the echo service answered it.
    pub ip: String,
    /// `"proxy"` (through the local mixed inbound) or `"direct"`.
    pub via: String,
}

/// The hosts tried in order until one answers.
///
/// A single hard-coded host turns "this network blocks that one service" into
/// "no exit IP at all": on the test machine `api.ipify.org` is unreachable
/// while all three below answer. The order is a decision — icanhazip first
/// (plain body, just the address), then ifconfig.me, then ipinfo.io — and it is
/// what the failure summary reports, so it is not incidental.
const EXIT_IP_CANDIDATES: [&str; 3] = [
    "https://ipv4.icanhazip.com",
    "https://ifconfig.me/ip",
    "https://ipinfo.io/ip",
];

/// Long enough for a slow mobile link, short enough that a request blocked by
/// the network is over before the user gives up on the button.
const EXIT_IP_TIMEOUT: std::time::Duration = std::time::Duration::from_secs(8);

/// How much of a bad answer we quote back before it stops being readable.
const EXIT_IP_ECHO_MAX: usize = 120;

/// Accept only something that really is an address.
///
/// A captive portal answers 200 with a login page, and some public endpoints
/// answer an HTML error page with a 200 as well; putting that body on the home
/// screen would present junk as "your exit IP". Whitespace is collapsed so a
/// multi-line body stays one readable line, and the echo is capped.
pub(crate) fn parse_exit_ip(body: &str) -> AppResult<String> {
    let text = body.trim();
    if text.is_empty() {
        return Err(AppError::Engine("出口 IP 的回答看不懂：空内容".into()));
    }
    if let Ok(address) = text.parse::<std::net::IpAddr>() {
        return Ok(address.to_string());
    }
    let single_line = text.split_whitespace().collect::<Vec<_>>().join(" ");
    let mut echo: String = single_line.chars().take(EXIT_IP_ECHO_MAX).collect();
    if single_line.chars().count() > EXIT_IP_ECHO_MAX {
        echo.push('…');
    }
    Err(AppError::Engine(format!("出口 IP 的回答看不懂：{echo}")))
}

/// The short name used in the failure summary: the URL without its scheme.
///
/// Three full URLs make a 200-character error nobody reads, and the host is
/// what tells the user which service their network cannot reach.
pub(crate) fn candidate_host(url: &str) -> &str {
    url.strip_prefix("https://")
        .or_else(|| url.strip_prefix("http://"))
        .unwrap_or(url)
}

/// The one line shown when every candidate failed: each host once, in the order
/// it was tried, with the reason that host gave.
///
/// Pure, so the wording is testable without opening a socket.
pub(crate) fn attempts_line(attempts: &[(String, String)]) -> String {
    let joined = attempts
        .iter()
        .map(|(host, reason)| format!("{host} {reason}"))
        .collect::<Vec<_>>()
        .join("；");
    format!("出口 IP 都问不到：{joined}")
}

/// Ask a public echo service which address it saw.
///
/// The route is decided before the request. A running kernel means the mixed
/// inbound is up and the answer has to come through it; otherwise the same
/// request leaves the machine on its own, and `via` says which happened.
pub fn exit_ip(runtime: &Arc<EngineRuntime>) -> AppResult<ExitIp> {
    let status = runtime.status();
    // The running kernel's HTTP inbound: that is the port that speaks HTTP,
    // and with a split it is not the configured mixed port. Taken from the
    // status, not the saved settings, so an unsaved port edit cannot send
    // this probe into a port nothing listens on.
    let (via, proxy) = if status.running {
        ("proxy", Some(status.http_port))
    } else {
        ("direct", None)
    };

    let mut attempts: Vec<(String, String)> = Vec::new();
    for url in EXIT_IP_CANDIDATES {
        let answer = crate::net::remote::fetch_answer(url, EXIT_IP_TIMEOUT, None, proxy, "出口 IP");
        let reason = match answer {
            // Only a 2xx body counts: some services answer 403 with a page
            // that says nothing about the address.
            Ok(answer) if (200..300).contains(&answer.status) => {
                match parse_exit_ip(&answer.body) {
                    // First accepted answer wins; the remaining hosts are
                    // not asked, so a working lookup stays one request.
                    Ok(ip) => return Ok(ExitIp { ip, via: via.to_string() }),
                    Err(error) => {
                        let text = error.to_string();
                        // "出口 IP 的回答看不懂" is already the summary's opening.
                        text.strip_prefix("出口 IP ").unwrap_or(&text).to_string()
                    }
                }
            }
            Ok(answer) => format!("返回 HTTP {}", answer.status),
            Err(error) => {
                let text = error.to_string();
                // "拉取出口 IP失败" repeats what the summary says; keep "拉取失败：…".
                format!("拉取失败：{}", text.strip_prefix("拉取出口 IP失败：").unwrap_or(&text))
            }
        };
        attempts.push((candidate_host(url).to_string(), reason));
    }
    Err(AppError::Engine(attempts_line(&attempts)))
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The fallback order is a decision (see the const): a harmless-looking
    /// reordering changes which service a user's first request hits.
    #[test]
    fn the_exit_ip_candidates_keep_their_documented_order() {
        assert_eq!(
            EXIT_IP_CANDIDATES,
            [
                "https://ipv4.icanhazip.com",
                "https://ifconfig.me/ip",
                "https://ipinfo.io/ip",
            ]
        );
    }

    /// A failed lookup has to say which services were tried and what each one
    /// answered, in order, with every host named exactly once.
    #[test]
    fn the_attempts_line_names_each_host_once_in_order() {
        let one = attempts_line(&[("ipinfo.io/ip".into(), "回答看不懂：<html>".into())]);
        assert_eq!(one, "出口 IP 都问不到：ipinfo.io/ip 回答看不懂：<html>");
        assert!(!one.contains('；'), "a single attempt needs no separator: {one}");

        let three = attempts_line(&[
            ("ipv4.icanhazip.com".into(), "拉取失败：连接超时".into()),
            ("ifconfig.me/ip".into(), "返回 HTTP 403".into()),
            ("ipinfo.io/ip".into(), "回答看不懂：<html>".into()),
        ]);
        assert!(three.starts_with("出口 IP 都问不到："), "{three}");
        assert_eq!(three.matches('；').count(), 2, "three attempts, two separators: {three}");
        for url in EXIT_IP_CANDIDATES {
            let host = candidate_host(url);
            assert_eq!(three.matches(host).count(), 1, "each host appears exactly once: {three}");
        }
        assert!(three.ends_with("ipinfo.io/ip 回答看不懂：<html>"), "{three}");
    }

    /// The common case: ipify answers one address and a trailing newline.
    #[test]
    fn an_ipv4_answer_loses_its_trailing_newline() {
        assert_eq!(parse_exit_ip("203.0.113.7\n").expect("valid IPv4"), "203.0.113.7");
    }

    #[test]
    fn an_ipv6_answer_is_kept_as_an_address() {
        assert_eq!(parse_exit_ip(" 2001:db8::1 \n").expect("valid IPv6"), "2001:db8::1");
    }

    /// A captive portal or an HTML error page must never be shown as an IP.
    #[test]
    fn a_garbage_answer_is_reported_instead_of_shown() {
        let error = parse_exit_ip("<html><body>Sign in to Wi-Fi</body></html>")
            .expect_err("HTML is not an address");
        assert!(
            error.to_string().contains("看不懂"),
            "the message must say the answer was unreadable: {error}"
        );
    }

    #[test]
    fn an_empty_answer_is_reported_too() {
        let error = parse_exit_ip("   \n\t").expect_err("blank body is not an address");
        assert!(
            error.to_string().contains("看不懂"),
            "the message must say the answer was unreadable: {error}"
        );
    }
}
