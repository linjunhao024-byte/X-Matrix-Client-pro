//! Launch at login.
//!
//! A proxy client that is not running when the machine boots does nothing, so
//! this is a real feature rather than a decorative switch. On Windows it is a
//! single value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
//!
//! The value is a command line, so the executable path is quoted: install
//! locations routinely contain spaces, and an unquoted path silently launches
//! the wrong thing (or nothing).
//!
//! The value name is owned by exactly one build: `X-Matrix` is the Tauri
//! version, the Avalonia shell writes `X-Matrix Desktop`. Both builds can sit
//! on the same machine during the rewrite, and neither may overwrite the
//! other's entry, so the name is a property of the caller rather than a
//! constant the two code paths happen to share.

use std::path::Path;

use crate::error::{AppError, AppResult};

/// The registry value name owned by the Tauri build. Also the name the user
/// sees in Task Manager's startup tab, so it is the product name, not a
/// technical id.
pub const VALUE_NAME: &str = "X-Matrix";

#[cfg(windows)]
const RUN_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";

/// Reading and writing the launch-at-login registration.
pub trait AutoStart {
    fn enabled(&self) -> AppResult<bool>;
    fn set(&self, enabled: bool) -> AppResult<()>;
}

/// The command line to register for `exe`.
pub fn command_line(exe: &Path) -> String {
    format!("\"{}\"", exe.display())
}

/// The tiny slice of a Run key the switch needs. Factored out so a unit test
/// can prove which value gets written without ever touching the real registry
/// (writing HKCU in a `cargo test` run would be a side effect on the developer's
/// machine, and the one thing the test must prove is *which* name is touched).
pub trait RunValue {
    fn get(&self, name: &str) -> Option<String>;
    fn set(&self, name: &str, command: &str) -> AppResult<()>;
    fn delete(&self, name: &str) -> AppResult<()>;
}

/// Turn the boolean switch into at most one write or delete against `run`.
///
/// Only ever `VALUE_NAME` is touched. `X-Matrix Desktop` (the shell) and any
/// other program's value are left exactly as they were — that separation is
/// the whole reason this lives apart from the platform registry code.
pub fn apply(run: &dyn RunValue, enabled: bool, exe: &Path) -> AppResult<()> {
    if enabled {
        run.set(VALUE_NAME, &command_line(exe))
    } else if run.get(VALUE_NAME).is_some() {
        // Only delete what we wrote: a missing value is not an error.
        run.delete(VALUE_NAME)
    } else {
        Ok(())
    }
}

#[cfg(windows)]
pub struct WindowsAutoStart;

#[cfg(windows)]
struct WinRunValue;

#[cfg(windows)]
impl RunValue for WinRunValue {
    fn get(&self, name: &str) -> Option<String> {
        use winreg::enums::HKEY_CURRENT_USER;
        use winreg::RegKey;

        let key = RegKey::predef(HKEY_CURRENT_USER).open_subkey(RUN_KEY).ok()?;
        key.get_value::<String, _>(name).ok()
    }

    fn set(&self, name: &str, command: &str) -> AppResult<()> {
        use winreg::enums::{HKEY_CURRENT_USER, KEY_SET_VALUE};
        use winreg::RegKey;

        let key = RegKey::predef(HKEY_CURRENT_USER)
            .open_subkey_with_flags(RUN_KEY, KEY_SET_VALUE)
            .map_err(|error| AppError::Io(error.to_string()))?;
        key.set_value(name, &command.to_string())
            .map_err(|error| AppError::Io(error.to_string()))
    }

    fn delete(&self, name: &str) -> AppResult<()> {
        use winreg::enums::{HKEY_CURRENT_USER, KEY_SET_VALUE};
        use winreg::RegKey;

        let key = RegKey::predef(HKEY_CURRENT_USER)
            .open_subkey_with_flags(RUN_KEY, KEY_SET_VALUE)
            .map_err(|error| AppError::Io(error.to_string()))?;
        key.delete_value(name)
            .map_err(|error| AppError::Io(error.to_string()))
    }
}

#[cfg(windows)]
impl AutoStart for WindowsAutoStart {
    fn enabled(&self) -> AppResult<bool> {
        use winreg::enums::HKEY_CURRENT_USER;
        use winreg::RegKey;

        let key = RegKey::predef(HKEY_CURRENT_USER)
            .open_subkey(RUN_KEY)
            .map_err(|error| AppError::Io(error.to_string()))?;
        match key.get_value::<String, _>(VALUE_NAME) {
            Ok(_) => Ok(true),
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => Ok(false),
            Err(error) => Err(AppError::Io(error.to_string())),
        }
    }

    // X-Matrix 归 Tauri 版；Avalonia 壳用 X-Matrix Desktop，两者互不覆盖。
    fn set(&self, enabled: bool) -> AppResult<()> {
        if enabled {
            let exe = std::env::current_exe()
                .map_err(|error| AppError::Io(format!("拿不到程序路径：{error}")))?;
            apply(&WinRunValue, true, &exe)
        } else {
            // Disabling needs no executable path; pass a throwaway one.
            apply(&WinRunValue, false, Path::new(""))
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::collections::BTreeMap;
    use std::path::PathBuf;
    use std::sync::Mutex;

    struct Fake {
        present: Mutex<bool>,
    }

    impl AutoStart for Fake {
        fn enabled(&self) -> AppResult<bool> {
            Ok(*self.present.lock().unwrap())
        }

        fn set(&self, enabled: bool) -> AppResult<()> {
            *self.present.lock().unwrap() = enabled;
            Ok(())
        }
    }

    /// An in-memory Run key that records every write and delete, so a test can
    /// assert which names were touched without the real registry.
    #[derive(Default)]
    struct MemoryRunValue {
        values: Mutex<BTreeMap<String, String>>,
        deleted: Mutex<Vec<String>>,
    }

    impl MemoryRunValue {
        fn with(entries: &[(&str, &str)]) -> Self {
            let map = entries
                .iter()
                .map(|(name, value)| (name.to_string(), value.to_string()))
                .collect();
            Self { values: Mutex::new(map), deleted: Mutex::new(Vec::new()) }
        }
    }

    impl RunValue for MemoryRunValue {
        fn get(&self, name: &str) -> Option<String> {
            self.values.lock().unwrap().get(name).cloned()
        }

        fn set(&self, name: &str, command: &str) -> AppResult<()> {
            self.values
                .lock()
                .unwrap()
                .insert(name.to_string(), command.to_string());
            Ok(())
        }

        fn delete(&self, name: &str) -> AppResult<()> {
            self.values.lock().unwrap().remove(name);
            self.deleted.lock().unwrap().push(name.to_string());
            Ok(())
        }
    }

    #[test]
    fn the_registered_command_is_quoted() {
        let line = command_line(&PathBuf::from(r"C:\Program Files\X-Matrix\x-matrix.exe"));
        assert_eq!(line, r#""C:\Program Files\X-Matrix\x-matrix.exe""#);
    }

    #[test]
    fn enabling_then_disabling_is_reversible() {
        let fake = Fake { present: Mutex::new(false) };
        assert!(!fake.enabled().unwrap());
        fake.set(true).unwrap();
        assert!(fake.enabled().unwrap());
        fake.set(false).unwrap();
        assert!(!fake.enabled().unwrap());
    }

    #[test]
    fn the_run_value_name_belongs_to_the_tauri_build_alone() {
        // The shell registers itself under a different name; holding both names
        // apart here is what stops the two builds overwriting each other.
        assert_eq!(VALUE_NAME, "X-Matrix");
        assert_ne!(VALUE_NAME, "X-Matrix Desktop");
    }

    #[test]
    fn autostart_touches_only_its_own_run_value() {
        // The shell's value and an unrelated program are already registered.
        let run = MemoryRunValue::with(&[
            ("X-Matrix Desktop", r#""C:\Apps\XMatrix.Desktop.exe""#),
            ("SomeOtherApp", r#""C:\Other\app.exe""#),
        ]);
        let exe = PathBuf::from(r"C:\Program Files\X-Matrix\x-matrix.exe");

        apply(&run, true, &exe).unwrap();
        {
            let values = run.values.lock().unwrap();
            assert_eq!(values.get(VALUE_NAME).unwrap(), &command_line(&exe));
            // Neither the shell's entry nor anything else is touched.
            assert_eq!(
                values.get("X-Matrix Desktop").unwrap(),
                r#""C:\Apps\XMatrix.Desktop.exe""#
            );
            assert_eq!(values.get("SomeOtherApp").unwrap(), r#""C:\Other\app.exe""#);
        }

        apply(&run, false, &exe).unwrap();
        {
            let values = run.values.lock().unwrap();
            assert!(values.get(VALUE_NAME).is_none());
            assert!(values.contains_key("X-Matrix Desktop"));
            assert!(values.contains_key("SomeOtherApp"));
        }
        // Exactly one name was ever deleted, and it is ours.
        assert_eq!(*run.deleted.lock().unwrap(), vec![VALUE_NAME.to_string()]);
    }
}
