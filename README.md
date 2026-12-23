# Nexus

Independent Windows 11 x64 device studio for Razer devices. Not affiliated with or endorsed by Razer Inc. Product names identify compatible hardware. Experimental GPL-2.0-only release. See [evidence and limitations](REPORT.md) and [hardware checklist](ACCEPTANCE.md) before applying settings.

| Device | Transport | Scope |
|---|---|---|
| Basilisk V3 X HyperSpeed | USB 1532:00B9 MI_00 | DPI, stages, battery, polling, timeout and lighting commands |
| Basilisk V3 X HyperSpeed | Bluetooth 00BA | Best-effort detection only |
| Ornata V3 X | USB 1532:02A2 MI_02 | Single backlight group and brightness |

Windows enumerated both USB targets. The mouse passed live stage, polling and color write/readback checks. The keyboard passed four lighting modes with hardware and visual confirmation. See the [lighting audit](audit/README.md). An unsupported read blocks the affected step. Use one unit per model. Snapshots are model-specific, not serial-specific.

## Build and launch

Run `./build.ps1` in PowerShell with a .NET 10.0.405 SDK (see global.json) and Windows x64 runtime packs for .NET 8. Restore may download packs. Targets .NET 8. The script publishes self-contained single files and runs built-in tests. Outputs are unsigned. The runtime can extract native components into the user's temp folder.

* Run **out/Nexus.exe** directly, or launch **out/NexusSetup.exe** to copy it to %LOCALAPPDATA%/Programs/Nexus and add a current-user Start shortcut. Keep the setup filename intact because it selects installer mode. No elevation, driver installation or background service. To uninstall, uncheck Start with Windows, exit through the tray, remove the shortcut and installed directory. Keep %APPDATA%/Nexus for recovery.
* Close Synapse and its App Engine normally. Nexus pauses device access when it recognizes a conflicting process. The app reads settings at connection. Click **Refresh** to query them again. An unavailable value is not a default. Never try to force a write through a read error.
* Select a sidebar device or **Configure** on Overview. A dot by the profile name means unsaved edits. DPI, polling, lighting and sleep changes are live. Saving only persists the draft. Discarding edits does not undo hardware writes. The footer shows pending, verified values or an error. Open **Activity** to review earlier results. Retry repeats the failed operation.
* On Performance, drag a stage or click its number field to type a value. **Test** switches stages on the mouse. The highlighted row is the selection, and **Active** identifies the stage reported by the mouse. Click a colored dot to edit its local color. Turn on stage lighting to send a static color on Nexus stage changes.
* Click the wheel for scroll lighting, or select a keyboard region for the single wired backlight. Pick a preview, edit the hex value or drag RGB channels. **Sync devices** limits the picker to shared effects and sends them sequentially. Forward and back open Windows button assignments.
* Use the profile menu to switch saved profiles or save a copy. Preferences includes import, export, executable matching, applying an entire profile and restoring original device settings. Imported profiles open as drafts. Review all actions before enabling mappings. **Follow apps** pauses during unsaved changes. Startup loads the last manually activated profile without forcing hardware writes.
* Macro studio records only inside the capture window. Close it to finish. Edit steps such as `down A; wait 70; up A`. One sequence per profile, 512 steps and 60 seconds maximum. Edit assignments one per line, e.g. `XButton1=macro`, `XButton2=dpi`, `F8=next`, `F9=MediaPlayPause`, `F10=block`. Keys use Windows Forms Keys names. Actions send taps. **Global mappings** affect all matching input devices outside Nexus. F12 disables hooks. Game mode requires mappings enabled. Avoid primary-button mappings. Never record sensitive text. Profiles store macro steps in plain JSON.
* Close hides the window. Double-click the tray icon to reopen. Exit from its menu after operations finish. Start with Windows uses HKCU Run. There is no account, cloud, telemetry, network updater or firmware command.

## Safety and architecture

C# with WinForms on .NET 8 keeps the tray, window lifecycle, native handles and Windows input available without a browser runtime. The self-contained download trades size for deployment independence.

1. Hid.cs enumerates present interfaces using Configuration Manager and HidP. The plugin matches VID, PID, interface, usage page and feature length. HidD uses a shared, zero-access handle and report ID zero. A fresh handle per operation avoids stale handles after device changes.
2. Wire builds 90 bytes with transaction 1F, big-endian DPI and XOR over offsets 2–87. It checks status, identifiers, lengths and checksum. No arbitrary-report UI.
3. Devices.cs defines capabilities and allowlisted setting plans. Before sending any changes for a device, it reads and validates all targeted settings, then atomically renames a JSON snapshot under %APPDATA%/Nexus/Backups. Values are base64 argument bytes keyed by setting. Each change requires matching readback. A failure can leave earlier changes active. Restore originals takes the earliest recorded value per field and backs up the current state first. Keep backups private and intact. There is no cross-device transaction.
4. Profiles.cs handles validated local JSON in %APPDATA%/Nexus/Profiles. Legacy.cs handles limited archive import. Actions.cs handles opt-in hooks and SendInput. Dashboard.cs hosts the tray, polls presence independently of transfers, and queues writes. Canvas.cs draws the scaled WinForms surface and handles pointer input. Pages.cs, Controls.cs, Diagrams.cs and Macros.cs contain the device and profile UI. See [visual comparison](screenshots/README.md). Program.cs contains startup, setup and tests.
5. To add a device, first measure the USB descriptors and capture reference command semantics. Add a Device subclass, exact match, flags, validated read/write setting pairs and fixtures. Register it in Dashboard.devices, extend the status display and profile editor, and test conflict, restore and hotplug with the real device. Bluetooth needs a separate transport. Never send these USB reports over a guessed interface.

## License

GPL-2.0-only, see [LICENSE](LICENSE). Protocol semantics ported with reference to OpenRazer and MacRazer. See [REPORT.md](REPORT.md) for attribution. Distribute corresponding source and license alongside releases and preserve applicable runtime notices.
