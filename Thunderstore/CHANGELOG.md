## 1.1.0

### Added
* Mods can pair numeric settings in two columns. CreatureManager 1.5.0 uses this layout to compare Global and Boss stats side by side.
* Each value keeps its own Edit and Reset controls and write permissions. Narrow windows and filtered or incomplete groups show individual settings.
* Mod authors can opt in for float settings without range limits using `GridGroup`, `GridRows`, `GridColumn` and `GridRow`.

### Fixed
* Integer sliders now round to the nearest whole number. Ranges beyond the slider’s exact precision use text input in both the list and the edit window, preserving large values such as `16777217`.

## 1.0.9

### Added
* Refresh standard `Browsable` and `ReadOnly` tags while F1 is open. Dependent settings can hide, reappear, or become editable without reopening the window, including settings hidden when first collected.

### Fixed
* Reconnect visibility and read-only flags when a mod replaces its configuration description or tags, including replacements made during language changes. Preserve tag precedence and nullable fallback behavior.
* Recheck the current flags before writing or invoking custom drawers. Discard pending edits and recordings when settings become hidden or read-only, and close their active dropdowns.
* Defer list changes to the next GUI Layout and preserve unrelated pending input when drawing is interrupted. Retain Path of Valheiman's existing permission and staged-edit behavior.

### Maintenance
* Cache attribute members and check up to 64 collected BepInEx settings per frame in rotation, alongside visible-row checks.
* Add regression coverage for dynamic state changes, tag replacement, editing cleanup, and write guards. Move the developer guide to GitHub documentation and keep the README concise.

## 1.0.8

### Changed
* Keep simultaneous shortcut key presses pending so a later single press can identify the main key. Support combinations such as Ctrl+Shift followed by X, or Y+X followed by C, in both the main window and setting editor.
* Show pending keys immediately with a trailing `+ ...`. Request another attempt if a combination key is released before the main key is known, and retain protection against ambiguous presses and releases within the same frame.
* Display Ctrl, Alt, and Shift modifiers before other held keys, while keeping the actual main key last and preserving left/right distinctions. Shift followed by Alt and Alt followed by Shift retain their respective main keys.
* Preserve existing bindings, BepInEx storage format, confirmation on a combination key's release once the main key is known, and the setting editor's explicit Apply action.

### Maintenance
* Extend managed regression coverage for pending combinations, cancellation, fast taps, modifier display order, and unchanged shortcut serialization.

## 1.0.7

### Changed
* Show the detected shortcut combination as each key is pressed in the main window and setting editor, including combinations of three or more keys. Clear the preview on cancellation or ambiguous input.
* Preserve the existing recording and storage behavior: the last pressed key is the main key, releasing a key in the combination confirms it once, and the setting editor still requires Apply to save. Previewing intermediate combinations does not change the actual setting.
* Update the BepInExPack dependency to 5.4.2360.

## 1.0.6

### Added
* Add a single Background dimming option (0-100) under General, shared by the main window, setting editor, and file editor. Adjust it through the settings UI or configuration file.
* Keep the original appearance at the default value of 0. Higher values reduce game-background visibility behind window contents, and 100 blocks it completely in the content area. Preserve title bars, borders, text, and existing panel and hover colors.

## 1.0.5

### Changed
* Record new built-in shortcuts with the last pressed key as the main key, then confirm when any key in that combination is released. Ask for another attempt when presses occur within the same frame and their order cannot be determined.
* Display shortcuts as modifiers followed by the main key. Preserve existing bindings, BepInEx configuration serialization, custom hotkey drawers, and the detail editor's explicit Apply action.
* Keep partially typed ranged numeric values in an edit buffer instead of clamping each keystroke. Validate and clamp completed input when submitted, while preserving read-only checks and Path of Valheiman edit locks.
* Include single KeyCode settings in the Keybinds only filter.

### Fixed
* Cancel abandoned shortcut recordings on window close, focus loss, or editor changes. Prevent a recording key from also triggering the manager's hotkeys, and prevent simultaneous built-in key recording in the main and detail windows.
* Isolate settings-collection failures to the affected plugin so incomplete metadata or a failing entry does not hide other plugins' settings.
* Restore the GUI coordinate matrix only when the matching Harmony prefix changed it, including when manager visibility changes during the call.

### Performance and maintenance
* Reuse GUI styles until their inputs change and save window geometry after interaction, with related configuration updates written together.
* Add managed regression coverage for shortcut press/release ordering, recording ownership, serialization, numeric editing, and batched window configuration saves.

## 1.0.4

### Fixed
* Restore Path of Valheiman's effective world-setting values and client edit locks when its ConfigManager integration was skipped because ConfigManager loaded later. Use PoV's own policy functions without modifying its DLL or configuration.
* Recheck edit permissions for open setting editors and block writes and Reset when PoV reports a lock. Display locked values without invoking custom drawers that could write directly to configuration entries. Preserve ordinary settings and skip value/write fallback paths already handled by PoV's native patches.

### Compatibility
* Bind the optional integration once after plugin initialization and release cached delegates on shutdown. If a bound PoV callback fails, keep its settings read-only instead of allowing unchecked edits.
* The original early type-lookup warning and the unrelated Evasion mastery-category warning may still appear. This update restores the settings integration; it does not alter PoV's startup or skill-tree data.

## 1.0.3
* README change.
* Update the BepInExPack dependency to 5.4.2351.

## 1.0.2

### Fixed
* Restore Harmony initialization on Valheim 1.0.7 by targeting its new inventory pointer-down and touch-click handlers after `InventoryGrid.OnRightClick` was removed.
* Block touch drag-to-drop actions that bypass ordinary button events while the settings window is open, while preserving release callbacks that clear pressed and drag state.

### Maintenance
* Build against original Valheim assemblies and validate Harmony targets, inventory guard boundaries, and menu/scaler reflection fields against client and dedicated-server metadata.
* Run managed regression tests as Debug by default and update the BepInExPack dependency to 5.4.2350.

## 1.0.1

### Added
* Add disposable external setting registration for owners without a BaseUnityPlugin config. Owners retain value storage, validation, and persistence, with safe registration replacement and callback failure isolation.
* Support live read-only external settings through null setters, with editing and Reset disabled.
* Add inline external number editing with Enter/focus-loss commit and Esc cancellation. Retain rejected input and reflect owner reloads when not editing.
* Support external string editing, enum choices, and grouped flags while preserving dynamic descriptions and nullable values.

### Fixed
* Preserve null Reset values, case-only string edits, and pending text/list editor changes.
* Refresh cached file trees after changes, including trash operations.
* Preserve exclusive file-save conflict checks and add staged writes with backup recovery on write failures.
* Clean up owned menu buttons and listeners on disable, restoring menu navigation and cursor state.

### Maintenance
* Simplify metadata copying and reuse editor, enum, and flag metadata caches. Refresh external setting lists only when registrations change.
* Add managed regression coverage for external settings, editing, file conflicts, rollback, and cache invalidation; run it before release packaging.
* Add automatic local plugin deployment for Debug builds with DeployToGame=true.

## 1.0.0
* Initial release
