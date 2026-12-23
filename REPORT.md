# Implementation report

## Sources and license

This is a source-informed C# port of protocol semantics, not a clean-room implementation. Nexus is released under GPL version 2 only. No upstream driver, Swift binary or kernel code is bundled. The GPL text is included. The local .ref research clones are excluded from Git.

* [OpenRazer driver d2ef627](https://github.com/openrazer/openrazer/tree/d2ef6275b0a4b8accc30df10993dd0c2ed7f26dd/driver) — razerchromacommon.c (Copyright 2015 Terri Cain, GPL-2.0-or-later), extended matrix, polling, DPI table, power commands and common report format.
* [MacRazer 7e0f428](https://github.com/SorcRR/MacRazer/tree/7e0f4280459d7ad61d0e7084feb3a0f71e88ee22/Sources/MacRazer) — GPLv2 license file. RazerDevices.swift, RazerAccessories.swift and RazerCommands.swift informed the 1F transaction, brightness LEDs 01 and 05, mouse effect target 00, keyboard target 05 and preservation of one-based stage numbering. Its Bluetooth implementation uses separate framing. Its verification applies to its own software.
* [Synapse 3 archive example](https://zdkl.blogspot.com/2023/01/) describes ZIP and XML. The local App Engine data directories showed Chromium storage including IndexedDB and LevelDB. No matching export was supplied or found in the inspected locations. The experimental importer reads only unique numeric DPI and PollingRate XML elements in a bounded ZIP. It skips ambiguous values and rejects archives with no supported values. A single DPI becomes a one-stage draft. No evidence that this covers a particular real export. No Synapse 4 database migration.

## Feature matrix

Done means implemented in software. Every USB command remains provisional pending acceptance. Partial includes features limited by the host or requiring device confirmation.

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
| JSON profiles, manual and app switching | Done | Local import/export, foreground process every ~1.5 s, fallback profile. Hooks and watcher are session-only. Reapply after reconnect |
| Macro recorder/editor | Partial | Focused recording, delays, clicks, text editing, one macro per profile. No movement or hardware storage. Elevated targets may reject input |
| Tray and startup | Done | Battery in tooltip. Per-user startup, manual uninstall |
| Synapse migration | Partial | Experimental archive subset only |
| Update check | Missing | No network requests |

## Evidence

Windows PnP returned Ornata V3 X on 1532:02A2 and Basilisk V3 X HyperSpeed on 1532:00B9. A separate read-only descriptor probe found 91-byte feature buffers on MI_02 and MI_00 respectively, usage page 1. RazerAppEngine was running. No device configuration was changed, no Synapse process stopped and no live command round trip established. Windows access restrictions, report ID, response sizes, timing or rejected getters could prevent configuration. Partial writes require checking Read and Restore. Backups accumulate with changes. Existing HID calls can block a worker until Windows returns.

Release publish and 22 automated assertions passed. Coverage includes CRC and corrupt replies, stage encoding, lighting and polling bytes, JSON round trip, bounds, macro parsing and balanced input, synthetic ZIP import, mock conflict, backup-before-write, restore and invalid current state. Both executable names ran --test. The installer copy and shortcut were not exercised. Tests do not simulate actual keystrokes or certify firmware.

A pre-final Release tray build ran with both USB devices visible and Synapse conflict active. After 5 seconds warmup, a 30-second sample measured 0.521% of one logical CPU or 0.043% of total CPU, ending at 64.1 MiB working set and 18.0 MiB private bytes. This meets the requested idle targets only for that sample. No matched Synapse benchmark or active-device measurement was made. No comparative performance claim. Run `Nexus.exe --tray --benchmark` from a writable folder with Nexus closed to repeat. It exits after writing idle.txt.
