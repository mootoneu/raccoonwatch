# raccoonwatch — UI Design (Phase 0)

Version: 1.0
Status: Approved — reflects the implemented UI.

## 1. Design principles

- The tray is the dashboard; windows are for management and details.
- At a glance the user must see which processes are running and which are not.
- No modal dialogs for status changes; notifications and inline errors only.
- Follow standard Win32/WinForms conventions: system font (Segoe UI), standard
  buttons (`Add…`, `Edit…`, `Delete`, `OK`, `Cancel`, `Apply`), keyboard navigation.

## 2. Tray icon

- Icon: raccoon with binoculars, generated from the provided PNGs into
  `assets/raccoonwatch.ico` (16/24/32/48 px images for tray and title bars).
- Tooltip (max ~63 chars): `raccoonwatch — 2 running / 5 configured`.
- Optional transient status overlays (small colored dot) or balloon notifications for
  failures; base icon remains recognizable.

## 3. Tray context menu layout

```
┌───────────────────────────────────────────┐
│ [icon] API server — Running             ▶ │  ← submenu
│ [icon] Backup job — Stopped             ▶ │
│ [icon] Worker — Starting                ▶ │
│ [icon] Legacy tool — Failed             ▶ │
├───────────────────────────────────────────┤
│ Start All                                 │
│ Stop All                                  │
├───────────────────────────────────────────┤
│ Manage Processes…                         │
│ Settings…                                 │
│ About…                                    │
├───────────────────────────────────────────┤
│ Update raccoonwatch…                      │
│ Exit                                      │
└───────────────────────────────────────────┘
```

- `Update raccoonwatch…` is enabled only when the application runs from a source
  checkout. It confirms, closes raccoonwatch, runs `scripts/update.ps1` (which rebuilds
  the Release executable with `scripts/build-release.ps1`), replaces the current
  executable, and restarts the application. A `.bak` copy of the previous executable is
  kept and progress is logged to `%LOCALAPPDATA%\raccoonwatch\logs\raccoonwatch-update.log`.
  It is disabled for installed copies and when the process is not `raccoonwatch.exe`.

Per-process submenu (example for Running):

```
┌─────────────────────────────────┐
│ Status: Running (PID 1234)      │ ← disabled info line
│ Uptime: 00:42:13                │ ← disabled info line
├─────────────────────────────────┤
│ Restart                         │
│ Stop                            │
├─────────────────────────────────┤
│ View Output…                    │
│ Edit…                           │
│ Open Project Folder             │
│ Update                          │
└─────────────────────────────────┘
```

- `Update` runs the configured updater (`UpdateCommandPath` plus
  `UpdateArguments`) as a one-off, visible process. The command kind is inferred from
  its extension: `.exe` runs directly, `.cmd`/`.bat` via `cmd.exe /c`, `.ps1` via
  PowerShell with `-ExecutionPolicy Bypass`. The item is disabled when no update
  command is configured; a non-zero exit code raises a notification.
- `Open Project Folder` opens the process's `WorkingDirectory` in Windows Explorer.
  When no working directory is configured, the command file's directory is used;
  the item is disabled when neither yields a path.
- For `Stopped`/`Exited`/`Failed`: Start enabled, Stop/Restart disabled.
- For `Starting`/`Stopping`: Start/Stop/Restart disabled until transition completes.
- Tray menu items use the embedded 16×16 `status-*.png` icons (green Running, red
  Stopped, amber Starting, orange Stopping, pink Exited, red Failed) instead of text
  glyphs; the status name remains in the item text. `Unknown` has no icon and is
  text-only. The text glyphs are still used in the Manage Processes status column.
- Entries are ordered by `StartOrder`, then name.
- Double-click on the tray icon opens Manage Processes; single right-click opens menu.

## 4. Manage Processes form

Modeless window, resizable, minimum 1100×420. Toolbar buttons; DataGridView with
double-buffered, alternating row colors.

```
┌───────────────────────────────────────────────────────────────────────────┐
│ Manage Processes                                               _ □ X      │
├───────────────────────────────────────────────────────────────────────────┤
│ [Add…] [Edit…] [Delete] [Start] [Stop] [Restart] [Update] [Upgrade]       │
│ [View Output] [Close]                                                     │
├───────────────────────────────────────────────────────────────────────────┤
│ Status │ Name        │ Type │ Command / Arguments │ Order│ Auto           │
│ ● Run  │ API server  │ Exe  │ C:\tools\api.exe... │  1   │ ✓              │
│ ○ Stop │ Backup job  │ Cmd  │ C:\scripts\backup.. │  2   │                │
│ ✖ Fail │ Worker      │ PS1  │ C:\scripts\worker.. │  3   │ ✓              │
├───────────────────────────────────────────────────────────────────────────┤
│ Tip: double-click a row to view output.                                   │
└───────────────────────────────────────────────────────────────────────────┘
```

- Editable fields/flags are only in the Add/Edit dialog; the grid is read-only except
  for ordering via the implemented Move Up/Move Down toolbar actions.
- "Auto" column reflects `AutoStartOnLaunch`.
- Live status column updates from `IProcessManager.StateChanged`.
- Delete asks: `Delete "Backup job"? It is currently running and will be stopped.`
- `Update` runs the selected process's configured update command. `Upgrade` stops the
  process, runs the update command and starts it again. Both are disabled when the
  selected process has no update command configured.
- Add/Edit/Delete and reordering are persisted immediately through `ISettingsService`;
  there is no separate unsaved-state buffer. Closing the window hides it; application
  exit is handled from the tray menu.

## 5. Process edit dialog (`Add` / `Edit`)

```
┌──────────────────────────────────────────────┐
│ Add Process                          _ □ X   │
├──────────────────────────────────────────────┤
│ Display name:  [API server               ]   │
│ Kind:          [Executable ▼]               │
│ Command path:  [C:\tools\api.exe       ][...]│
│ Arguments:     [--port 5000               ]  │
│ Working dir:   [C:\tools                ][...]│
│ Update command:[C:\tools\update.ps1     ][...]│
│ Update args:   [-Force                       ]│
│ Start order:   [1]                           │
│ ☑ Start this process when raccoonwatch starts│
│ Notes:         [                            ]│
│                                              │
│ ⓘ PowerShell scripts run with -ExecutionPolicy Bypass.
│ Validation message (inline, red)             │
│                         [OK]  [Cancel]        │
└──────────────────────────────────────────────┘
```

- `Kind` combo switches validation and file picker filter (`.exe` / `.cmd;*.bat` /
  `.ps1`).
- Inline validation runs on OK and on field blur; errors never throw a message box
  storm.
- Editing a running process: changing command/working directory requires a restart;
  the dialog shows that hint on OK.

## 6. Process output form (terminal-like)

```
┌──────────────────────────────────────────────────────────────┐
│ Output — API server                                 _ □ X    │
├──────────────────────────────────────────────────────────────┤
│ [icon] [Start] [Restart] [Stop] [Update]                     │
│ Process: [API server ▼]  Font size: [11]  [Pause] [Clear]    │
│                                             [Save…] [Close]  │
├──────────────────────────────────────────────────────────────┤
│ > starting server...                                         │
│ > listening on http://localhost:5000                          │
│ [ERR] failed to load config (falling back to defaults)        │
│ ▌                                                             │
└──────────────────────────────────────────────────────────────┘
```

- The toolbar starts with the raccoon icon followed by `Start`, `Restart`, `Stop` and
  `Update`, which act on the selected process and follow the same enabled-state rules as
  the tray submenu. `Update` is disabled when the process has no update command.
- Dark background (`#1E1E1E`), monospace font (Cascadia Mono / Consolas fallback),
  stdout light grey, stderr soft red, ANSI SGR colors parsed.
- Auto-scroll follows tail until the user scrolls up (then a "Resume follow" hint) or
  presses Pause. On restart a separator line is inserted.
- Save writes the current buffer to a UTF-8 `.log` file via a Save dialog.
- Buffered output is shown for processes that already exited.

## 7. Settings form

```
┌──────────────────────────────────────────────┐
│ Settings                            _ □ X    │
├──────────────────────────────────────────────┤
│ ☑ Start raccoonwatch with Windows            │
│   (current entry: C:\path\raccoonwatch.exe)  │
│ ☐ Stop tracked processes when exiting        │
│ ☑ Show notifications on failures             │
│ Status polling interval: [2000] ms           │
│ Fast polling after action: [250] ms          │
│ Fast polling duration: [120000] ms           │
│ Output history per process: [5000] lines     │
│ Log level: [Information ▼]  [Open log folder]│
│                         [Apply] [OK] [Cancel]│
└──────────────────────────────────────────────┘
```

- Registry state is the source of truth for the autostart checkbox; a mismatched path
  shows a repair link.
- Changing polling/history takes effect immediately (history re-bounds buffers; the
  normal interval is re-read by the monitor loop each iteration, and the next
  Start/Stop/Restart uses the new fast interval and window).
- Fast polling only applies for a limited time after a process action; it then falls back
  to the normal interval so idle CPU usage stays negligible.

## 8. About window

Accessible from the tray via `About…`. Displays, in rows:

```
        Raccoon Watch
  Manage your processes easily
   [400 px raccoon artwork]
 [GitHub icon] https://github.com/mootoneu/raccoonwatch.git
                                  [Close]
```

The artwork and GitHub icon are embedded resources so they are present in
single-file publishes. Clicking the link opens the repository in the default browser.

## 9. Accessibility and keyboard support

- All controls reachable via Tab with logical order.
- DataGridView supports arrow keys, Delete key for delete action and Enter for edit.
- Buttons expose accessible names. The tray menu is fully keyboard navigable after
  opening with the keyboard.
- Status is conveyed by text and glyph, not color alone.
- Forms respect system DPI and scale at 100/125/150/200%.

## 10. Window lifecycle and threading UX

- Closing Manage/Output/Settings hides or closes only that window; the tray app stays.
- Form updates are marshalled to the UI thread; slow operations show a wait cursor or
  become async with disabled buttons rather than freezing.
- On Exit: confirm if `StopProcessesOnExit` is enabled ("This will stop N processes"),
  persist settings, dispose resources, remove icon.
