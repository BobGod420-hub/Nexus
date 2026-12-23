# Hardware acceptance • pending

Use a noncritical desktop. Record Windows version, firmware, result, readback and observed behavior per row. Mark missing functions unsupported rather than passed. Preserve %APPDATA%/Nexus/Backups. Use one device per model. Never remove drivers or bypass an unsuccessful read.

## Preflight

- [ ] With Synapse open, verify both models and the paused warning. Try Refresh and confirm no writes. Exit Synapse normally. Confirm the warning clears.
- [ ] Read and independently note every original value. Change one setting at a time in a new profile. Confirm a timestamped backup before the first change. Compare readback and actual behavior. Stop on mismatch.
- [ ] Restore originals, read again, compare to preflight. Repeat after each device group.

## Basilisk

- [ ] Verify dongle 00B9, battery against a separate Synapse reading, tray tooltip and a single low alert at or below 15%. Check recovery after replacing battery.
- [ ] Test one stage then five. Verify each DPI value and active stage by readback and measured pointer travel. Check colors with Static and FollowStage using a mapped dpi action. Compare physical DPI button behavior separately.
- [ ] Test 125, 500 and 1000 Hz separately using an independent event-rate monitor. Read each back.
- [ ] Set 60 and 900 seconds if readable. Check actual idle and wake. Record lift-off distance as unsupported.
- [ ] Test left, right, middle, back, forward and each remaining physical control separately. Record the Windows event or lack thereof. Map one at a time to a mouse tap, key tap, macro, DPI cycle and next profile in a harmless app. Keep F12 available. Confirm what happens on other mice.
- [ ] Observe wheel and logo separately for static red/green/blue, breathing, spectrum, wave, reactive on click and off. Check 0/50/100% brightness. Record rejected effects and shared zones.
- [ ] Switch dongle to Bluetooth and back, both with and without receiver present. Check status and retained profiles. Bluetooth configuration is unsupported.

## Ornata

- [ ] Confirm 02A2. Test static red/green/blue, breathing, spectrum, wave, reactive on keypress and off. Compare all visible zones and 0/50/100% brightness. Record independent zones as unsupported.
- [ ] Toggle Game mode with mappings enabled. Check both Windows keys outside Nexus, then disable and confirm normal behavior.
- [ ] Bind a function key to MediaPlayPause and volume controls. Check physical media and Fn combinations independently. Verify macro and next profile bindings. Confirm F12 disables hooks.

## Application and resilience

- [ ] Save two profiles. Export, import under new names, compare settings, reject malformed JSON. If available, try a Synapse 3 export and compare recognized values before applying.
- [ ] Record A, delay and left-click inside recorder. Edit the delay. Play in a blank editor. Verify ordering, no recursion and released keys.
- [ ] Select notepad.exe under Preferences, apply a different fallback and enable Follow apps. Alternate focus and check profile, hardware readback and fallback. Test Sync on and off, compare both devices.
- [ ] Unplug and replug each device at idle and during Refresh. Sleep/resume, then re-read and apply. Check for hangs, stale values and lost profiles. Start Synapse and confirm pause.
- [ ] Close to tray, reopen, enable Start with Windows and reboot. Verify tray, saved profile selection, retained settings and actual device persistence separately. Re-enable session-only options. Disable startup and verify next login.
- [ ] Repeat idle benchmark with Synapse closed. Compare working set and CPU with an equal-duration Synapse-only sample on the same machine, summing related processes.
- [ ] Test portable and setup separately. Verify shortcut, normal-user launch, exit, manual uninstall and retained backups.
