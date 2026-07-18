# QuickWheel v1.6

QuickWheel is a native Windows radial launcher built with C# and WPF. It uses an original visual design and only borrows the **hold, aim, release** interaction pattern common to radial menus.

## What is implemented

- Tap the activation key normally without losing the keystroke.
- Hold the activation key for the configured delay (default: **1500 ms**) to open QuickWheel.
- Release to launch the highlighted item, or release with no selection to cancel.
- Professional Control Center UI opens when `QuickWheel.exe` is launched manually.
- Background-only startup when Windows launches QuickWheel with `--background`.
- Main radial ring with 4, 6, 8, 10, or 12 slots.
- Optional outer utility ring with 4, 6, or 8 contextual actions.
- Center hub displays the active wheel and page position.
- Smooth fade, scale, selection glow, and expanded selected wedges.
- Apps, shortcuts, folders, files, websites, Steam games, and commands.
- Separate **Add Application**, **Add Folder**, **Add Website**, **Add Shortcut/File**, **Add Command**, and **Add Steam** actions.
- Drag files, folders, executables, shortcuts, and browser URLs directly onto a slot or drop zone.
- Drag configured cards to reorder slots within the same ring.
- Automatic executable icon extraction and custom PNG/ICO support.
- Unlimited profiles and wheels.
- Mouse wheel, Tab, Shift+Tab, and Xbox bumpers switch wheels.
- Mouse and Xbox left-stick radial selection.
- JSON configuration saved at `%APPDATA%\QuickWheel\config.json`.
- Per-monitor placement and Per-Monitor V2 DPI support.
- Tray menu, auto-start option, profile rules, and plugin-ready launch handlers.

## Build and run

Requirements:

- Windows 10 version 2004 or later, or Windows 11.
- .NET 8 SDK.

The easiest method is to double-click:

```text
BUILD-AND-RUN.bat
```

The script builds a self-contained Windows x64 package and opens the Control Center. It does **not** request administrator permission.

Manual PowerShell build:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force
.\build.ps1
.\publish\QuickWheel.exe
```

The distributable application is created inside:

```text
publish\
```

Send the complete `publish` folder to another Windows user. Because it is self-contained, they do not need the .NET SDK.

## Using the Control Center

1. Choose a profile and wheel from the left sidebar.
2. Set the main slot count.
3. Use the separate add buttons or drag an item onto a main slot.
4. Enable the outer utility ring and configure its actions independently.
5. Drag cards to rearrange their positions.
6. Set the activation key and hold delay.
7. Click **Save Changes**.
8. Click **Test Wheel** to preview the real overlay.

## Default interaction

1. Tap **V** to type `v` normally.
2. Hold **V** for 1.5 seconds to display QuickWheel.
3. Move toward a main or outer segment.
4. Release **V** to launch it.
5. Keep the pointer in the center or outside all segments to cancel.

## Notes

- Existing v1.3 configuration files are migrated automatically. The new outer ring is added without deleting existing slots.
- Windows SmartScreen may warn because this development build is not code-signed.
- Startup time and RAM goals must be measured on the final signed release build and target hardware.

## Change the activation key

Open **Activation & Appearance**, click **Change key**, press the key you want, then click **Save Changes**. The new key applies immediately; restarting QuickWheel is not required. Modifier keys such as Ctrl, Alt, Shift, and the Windows key cannot be used alone.
