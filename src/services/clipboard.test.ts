import { beforeEach, describe, expect, it, vi } from 'vitest'

// `vi.hoisted` so the mock factory and the assertions share the exact same
// spies; a plain const would be in the temporal dead zone when vi.mock runs.
const plugin = vi.hoisted(() => ({
  readText: vi.fn(),
  writeText: vi.fn(),
}))

vi.mock('@tauri-apps/plugin-clipboard-manager', () => plugin)

import { clipboardFailureText, readClipboardText, writeClipboardText } from './clipboard'

describe('clipboard service', () => {
  beforeEach(() => {
    plugin.readText.mockReset()
    plugin.writeText.mockReset()
  })

  it('reads through the Tauri plugin, never navigator.clipboard', async () => {
    const navigatorRead = vi.fn()
    vi.stubGlobal('navigator', {
      clipboard: { readText: navigatorRead, writeText: vi.fn() },
    })
    plugin.readText.mockResolvedValue('pasted from the plugin')

    await expect(readClipboardText()).resolves.toBe('pasted from the plugin')
    expect(plugin.readText).toHaveBeenCalledTimes(1)
    // The whole point of I-02: the browser API must not be the path any more.
    expect(navigatorRead).not.toHaveBeenCalled()

    vi.unstubAllGlobals()
  })

  it('writes through the Tauri plugin too', async () => {
    plugin.writeText.mockResolvedValue(undefined)

    await expect(writeClipboardText('a share link')).resolves.toBeUndefined()
    expect(plugin.writeText).toHaveBeenCalledWith('a share link')
  })

  it('keeps the plugin error message instead of dropping it', () => {
    expect(clipboardFailureText(new Error('剪贴板被系统策略禁用'))).toBe('剪贴板被系统策略禁用')
    expect(clipboardFailureText('plain string')).toBe('plain string')
    expect(clipboardFailureText(null)).toBe('')
  })
})
