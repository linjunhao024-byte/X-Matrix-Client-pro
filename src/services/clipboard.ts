/**
 * The desktop clipboard, one module wide.
 *
 * The UI used to call `navigator.clipboard`, which WebView2 treats as a web
 * page asking for a permission and answers with a Chromium "allow / deny"
 * bubble. That is the wrong shape for a desktop program, so every read and
 * write goes through the Tauri clipboard plugin instead.
 *
 * The calls are wrapped here rather than imported per component for two
 * reasons: one place to change if the plugin's API moves, and a unit test can
 * prove that a clipboard read goes to the plugin and never to
 * `navigator.clipboard` (a component is hard to mount under vitest — same
 * trade-off as `processlist.ts`).
 */
import { readText, writeText } from '@tauri-apps/plugin-clipboard-manager'

/** Whatever the OS clipboard holds right now; rejects when it cannot be read. */
export function readClipboardText(): Promise<string> {
  return readText()
}

/** Put `text` on the OS clipboard; rejects when it cannot be written. */
export function writeClipboardText(text: string): Promise<void> {
  return writeText(text)
}

/**
 * The plugin's own words for a clipboard failure, or an empty string when it
 * gave none. Callers show this next to a localized sentence so a real refusal
 * ("clipboard is empty", an OS policy error) is never swallowed.
 */
export function clipboardFailureText(cause: unknown): string {
  if (cause instanceof Error) return cause.message.trim()
  if (cause === null || cause === undefined) return ''
  return String(cause).trim()
}
