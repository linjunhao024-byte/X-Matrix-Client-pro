//! Elevation probes shared by the two transports.
//!
//! `app_elevated` is a question about the process, not a shell action: any
//! front end can ask it and get an honest answer, so it lives here and answers
//! on the core channel. Actually restarting the process is the shell-only half
//! and stays in the command file (see `NOT_ROUTED`).

/// Whether this process runs with an administrator token.
pub fn app_elevated() -> bool {
    crate::elevate::is_elevated()
}
