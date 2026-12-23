# Implementation report

## Sources and license

This is a source-informed C# port of protocol semantics, not a clean-room implementation. Nexus is released under GPL version 2 only. No upstream driver, Swift binary or kernel code is bundled. The GPL text is included. The local .ref research clones are excluded from Git.

* [OpenRazer driver d2ef627](https://github.com/openrazer/openrazer/tree/d2ef6275b0a4b8accc30df10993dd0c2ed7f26dd/driver) — razerchromacommon.c (Copyright 2015 Terri Cain, GPL-2.0-or-later), extended matrix, polling, DPI table, power commands and common report format.
* [MacRazer 7e0f428](https://github.com/SorcRR/MacRazer/tree/7e0f4280459d7ad61d0e7084feb3a0f71e88ee22/Sources/MacRazer) — GPLv2 license file. RazerDevices.swift, RazerAccessories.swift and RazerCommands.swift informed the 1F transaction, brightness LEDs 01 and 05, mouse effect target 00, keyboard target 05 and preservation of one-based stage numbering. Its Bluetooth implementation uses separate framing. Its verification applies to its own software.
* [Synapse 3 archive example](https://zdkl.blogspot.com/2023/01/) describes ZIP and XML. The local App Engine data directories showed Chromium storage including IndexedDB and LevelDB. No matching export was supplied or found in the inspected locations. The experimental importer reads only unique numeric DPI and PollingRate XML elements in a bounded ZIP. It skips ambiguous values and rejects archives with no supported values. A single DPI becomes a one-stage draft. No evidence that this covers a particular real export. No Synapse 4 database migration.

## Feature matrix

Done means implemented in software. Physical coverage is listed below. Partial includes features limited by the host or requiring device confirmation.

| Feature | Status | Extent |
|---|---|---|
| Dashboard, USB discovery and conflict pause | Done | Both targets detected in the tray run |
| Mouse DPI and stage reads and writes | Partial | 1–5 stages, 100–18000, linked X/Y, initial axis values preserved in backup. Color association local only |
| Polling and sleep | Partial | 125/500/1000 Hz, 60–900 s if readable |
| Battery and warning | Partial | Raw byte scaled to percent every ~30 s, tray tooltip and Windows notification at ≤15%. No discharge calibration |
| Nine controls | Partial | Five standard Windows mouse buttons, keyboard keys, mouse taps, one macro, DPI cycle and next profile. Additional controls only if already emitting distinct Windows keys. No onboard binding |
| Lift-off distance | Missing | No validated getter/setter for this model |
| Bluetooth management | Missing | Best-effort presence hint. Dongle presence does not establish a live radio link |
| Mouse wheel and logo | Partial | Shared effect and scroll brightness. No independent logo control |
| Keyboard lighting | Partial | One backlight group. No independent zones or per-key addressing |
| Both lighting engines | Partial | Off, static, single breathing, spectrum, wave and reactive requests, brightness. Firmware may reject effects or the 0F/82 getter. Missing or unfamiliar readback blocks writes |
| Lighting sync | Partial | Same settings sent sequentially, no frame or phase lock |
| Keyboard game mode, media and macros | Partial | Host-side Windows-key suppression and key bindings. No firmware Fn interception or onboard macro programming |
| JSON profiles, manual and app switching | Done | Local import/export, foreground process every ~750 ms, fallback profile. Hooks and watcher are session-only. Reapply after reconnect |
| Macro recorder/editor | Partial | Focused recording, delays, clicks, text editing, one macro per profile. No movement or hardware storage. Elevated targets may reject input |
| Tray and startup | Done | Battery in tooltip. Per-user startup, manual uninstall |
| Synapse migration | Partial | Experimental archive subset only |
| Update check | Missing | No network requests |

## Redesign and evidence

[Before and after](screenshots/README.md) includes five page pairs and [live hardware evidence](screenshots/hardware.txt). The redesigned UI keeps the .NET 8 WinForms host and uses double-buffered drawing for the scaled device maps, controls and preview swatches. This keeps the existing Windows input, tray lifecycle and profile schema and avoids another UI runtime. Previews only animate on visible lighting pages. The canvas is pointer-oriented and lacks full keyboard navigation and screen reader support. Bindings and detailed macro scripts still use text editing.

The profile engine and command plans remain in place. The transport now accepts the observed short Ornata spectrum/off header with validated checksum and zero padding. The mouse converts the observed 00/01 shared LED reply into the 01/00 write target. Readbacks pass through to the UI. Changes are serialized and sliders settle before sending. Backups and verification remain mandatory. A mismatch reports requested and returned values, with retry. Applying a multi-setting profile can partially succeed. Reconnect refreshes reported values without replaying unsaved writes.

The connected mouse reported 80% battery and five stages, the keyboard reported spectrum at 40%. A capture build dispatched clicks to the UI handlers against the actual 00B9 receiver. The mouse confirmed stage 2 at 800 × 800, polling at 500 Hz and static #3EBCFF. After each test, the original was restored through the same controls. Final normalized bytes for the stage list, current DPI, polling, timeout, brightness and effect matched their initial values. Brightness stayed at 0% so visible color was not assessed. A physical receiver unplug remains outstanding. The Ornata subsequently verified static #429CFE and the restored #419BFF at unchanged 100% brightness. Its 0F/82 static reply reports nine bytes rather than the requested twelve. The decoder now recognizes complete short backlight effects with validated checksum, LED, length and zero padding. Other keyboard modes still need physical testing.

In a test build, filtering out the dongle from HID enumeration caused a disconnected display after 136 ms. Reinsertion preserved a modified draft and read 1600 × 1600 from the actual mouse. This is a sample, not a latency guarantee. A sleeping mouse also stopped responding with the dongle still visible and resumed after movement. The release distinguishes this condition from a disconnected receiver and retries the battery read after five seconds. The conflict banner, physical hotplug and extended wake cycles still need manual QA.

Release publish passed 33 assertions including encoding, CRC, profile and macro parsing, backup, restore, rejected writes, mismatched polling readback and lighting reply validation. Both devices were present with conflict detection clear for the benchmarks. Idle timing uses 5 seconds warmup then 30 seconds of process CPU divided by elapsed time and logical processor count. Memory is the ending working set.

| Window | Total CPU | One logical CPU | Working set | Private bytes |
|---|---:|---:|---:|---:|
| Final overview | 0.321% | 3.853% | 63.4 MiB | 19.4 MiB |
| Tray before wake refinement | 0.273% | 3.281% | 59.6 MiB | 17.4 MiB |

The tray sample ended with battery unavailable. The final overview reported 80%. These samples satisfy the total-CPU and working-set budgets. Animated pages and active operations were not benchmarked. No matched Synapse benchmark was run. To repeat, close Nexus and run `Nexus.exe --benchmark` or `Nexus.exe --tray --benchmark` in a writable directory. The process exits after writing idle.txt.
