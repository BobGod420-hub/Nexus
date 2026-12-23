# Nexus UI comparison

The original build had one property grid. Its mouse, keyboard and lighting screenshots select the relevant row. The new captures use the WinForms client rendering at 1220 × 790. Device values come from the connected hardware.

| View | Original | Redesign |
|---|---|---|
| Dashboard | [Before](before/dashboard.png) | [After](after/dashboard.png) |
| Mouse | [Before](before/mouse.png) | [After](after/mouse.png) |
| Keyboard | [Before](before/keyboard.png) | [After](after/keyboard.png) |
| Lighting | [Before](before/lighting.png) | [After](after/lighting.png) |
| Macro editor | [Before](before/macro.png) | [After](after/macro.png) |

## Live mouse checks

A temporary test build invoked the same hit targets used by mouse clicks. It captured pending and completion frames from the live control tree. The [trace](hardware.txt) includes final raw settings and replug results. These in-progress captures precede final text fitting and sleep-state refinements.

| Change | Pending | Read back | Restored |
|---|---|---|---|
| Stage 2 | [DPI](after/dpi-pending.png) | [800 × 800](after/dpi-result.png) | [1600 × 1600](after/restore-dpi-result.png) |
| Polling | [Rate](after/polling-pending.png) | [500 Hz](after/polling-result.png) | [125 Hz](after/restore-polling-result.png) |
| Lighting | [Color](after/color-pending.png) | [Static #3EBCFF](after/color-result.png) | [Spectrum](after/restore-color-result.png) |

The disconnect test temporarily filtered the 00B9 receiver out of the capture build’s enumeration. [Disconnected](after/simulated-removal.png), [retry](after/simulated-error.png) and [reconnected](after/simulated-replug.png). A later refinement removes placeholder stages while no table is available. A physical cable test remains outstanding.
