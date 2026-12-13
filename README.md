# ViWer

ViWer keeps a running Windows app in view while you work in another one. Pick the app from a list,
press **View this window**, and you get a floating box you can move and resize.

There are two modes.

**Real Window** changes the window itself. It goes always on top and, with **Chromeless** on, loses
its outer Windows frame. ViWer does not inject code into the app.

**Mirror** leaves the window where it is and shows a live copy in ViWer's own borderless window.
Crop to the video, resize to any shape, and the browser or player stays untouched.

C# 12, .NET 8, WPF and WPF-UI. Windows 10 (1903 or later) and Windows 11. No telemetry, no network
access, no account.

## Requirements

- Windows 10 version 1903 or later, or Windows 11.
- To build from source: the .NET 8 SDK. A newer SDK works too, as long as it can target
  `net8.0-windows`.


## Build, test, publish

```powershell
dotnet build ViWer.sln -c Release
dotnet test tests/ViWer.Tests -c Release
dotnet run --project src/ViWer.App -c Release
```

```powershell
dotnet publish src/ViWer.App -c Release -p:PublishProfile=win-x64
```

The executable lands in
`src/ViWer.App/bin/Release/net8.0-windows/publish/win-x64/ViWer.exe`.

One instance runs at a time. Starting ViWer again brings the open window to the front.

## Using it

1. Find the app in the list. The search box filters by app name, window title or path. The list
   refreshes every two seconds and keeps your selection and scroll position.
2. Pick **Real Window** (the default) or **Mirror**.
3. In Real Window mode, leave **Chromeless** on if you want the outer frame gone.
4. Press **View this window**.

### Real Window mode

The window becomes always on top. A small toolbar appears when the mouse moves near its top edge.
It holds a drag handle, play/pause and track buttons, an opacity slider, an aspect lock, the mode
switch and Stop viewing.

Some apps draw their own title bar: browsers, Electron apps, UWP apps. Chromeless removes only the
outer Windows frame, so those apps keep their tab strip or internal bar. ViWer warns you before the
session starts.

If removing the frame leaves no usable resize border, ViWer draws its own frame and the drag handle
moves the window. Turning chromeless off, or pressing Stop, puts back the saved style, placement and
topmost state.

### Mirror mode

The box is borderless, always on top, and resizable from every edge and corner. The whole surface
drags the box because the picture is view-only.

The toolbar appears when the mouse reaches the top of the box and hides when you stop moving it
there. The lock button blocks the toolbar: while blocked, a small lock sits at the top, and clicking
it brings the toolbar back. The pin button keeps the box on top and starts on. Press the playback
key (Space by default) while the mirror box has focus to send play/pause. You can change the key in
Settings.

- **Crop** dims everything except the part you drag. Enter applies, Esc cancels, R selects the whole
  frame. The crop is stored as fractions of the source, so resizes and DPI changes do not break it.
  The saved crop also records the source size. If the source changes size by more than 8 pixels, a
  small badge offers **Re-crop** or **Ignore**.
- **Layouts** saves a named layout per executable: crop, box position and size, monitor, DPI,
  opacity, aspect lock. Settings can apply the last used layout automatically when that app starts
  again.
- **Show original** brings the source window forward.
- If the source is minimized, the overlay offers **Restore window**. It does not take focus.
- If the source closes, the session ends and the tray shows a notification.

### Hotkeys

| Keys | Action |
| --- | --- |
| Ctrl+Alt+Space | Play / pause (system media key) |
| Ctrl+Alt+Right | Next track (system media key) |
| Ctrl+Alt+Left | Previous track (system media key) |
| Ctrl+Alt+Shift+R | Restore every changed window and stop all sessions |
| Space (configurable) | Play/pause while a mirror box has focus |

Media keys go to whichever app owns system media controls. That is usually the app you are
watching, but not always. The tooltip says so. If another app already owns a hotkey, ViWer names it
and keeps the other hotkeys.

The playback key only works while a mirror box has focus, so it never takes Space from the app you
are typing in. To change it, open Settings, click the key box and press the new key.

### Tray

The tray menu shows ViWer, lists the active sessions with **Show** and **Stop viewing**, restores
all windows and exits. Settings can start ViWer minimized to the tray, make the close button hide
the window, show mirror boxes in the taskbar, and set the playback key. A start-to-tray launch
creates no visible window, so nothing flashes.

## Recovery and safety

Before ViWer changes another app's window, it saves the style, extended style, rectangle, window
placement, topmost state and layered attributes in `journal.json`. That state comes back when you
stop viewing, switch a feature off, switch modes, exit ViWer or hit an unhandled exception.

If ViWer was killed, the next start checks every journal entry: the window still exists, the
process id matches, the executable matches. Then it offers **Restore previous windows**. A stale
handle is never used.

Only documented user-mode APIs are used. No DLL injection, no in-process hooks, no memory
patching. Changes to a foreign window go through one serialized queue per window.

## Where the files are

Everything stays on the machine, under `%AppData%\ViWer`:

| File | Contents |
| --- | --- |
| `layouts.json` | Named layouts per executable, versioned, written atomically |
| `settings.json` | Tray, startup and layout preferences |
| `journal.json` | Restore records for a crash |
| `logs\viwer-YYYYMMDD.log` | Rolling log, 7 days kept |

A JSON file that cannot be read is renamed to `*.corrupt-<timestamp>` and replaced with defaults.
A bad settings file never stops ViWer from starting.

## Known limits

- **Mirror engine:** DWM thumbnails only. Windows Graphics Capture is behind `IMirrorEngine` but not
  implemented. It needs Direct3D 11 and a second airspace strategy.
- **Chromium occlusion:** Chrome, Brave, Edge, Opera and Vivaldi can stop drawing a page while their
  window is completely covered. Keep part of the browser visible. ViWer does not touch your browser
  settings; the help dialog explains the browser's own occlusion flag.
- **Protected video** can show as black in a mirror. ViWer does not bypass content protection. Use
  Real Window mode for that content.
- **Opacity in Real Window mode** is best effort. Some apps draw incorrectly when made layered.
  ViWer checks the API result, reverts on failure and warns.
- **Chromeless** removes only the outer Windows frame. Apps with their own frame keep it.
- **Elevated apps** block Real Window mode while ViWer is not elevated. Mirror mode still works.
  ViWer offers a restart as administrator.
- **Exclusive-fullscreen games** are blocked with an explanation. Switch the game to windowed or
  borderless first.
- **Aspect lock in Real Window mode** applies to ViWer's own resize frame, not to a native resize
  border.
- **One window per session.** Several windows from one process can each have a session, but a
  layout belongs to the executable.
- **Crop preview is live**, not a frozen picture. A freeze would need screen capture, which ViWer
  does not do.
- **Windows 10** has no Mica, so ViWer uses a solid surface. Rounded mirror corners are a Windows 11
  feature.
- Mirror sessions need DWM composition. A 1080p video is cheap; ViWer makes no promise about
  arbitrary GPU loads.

## Project layout

```
ViWer.sln
  src/ViWer.Core      interop, models, math, stores, analyzer, controller, thumbnail engine
  src/ViWer.App       WPF views, view models, sessions, tray, theming, DI
  tests/ViWer.Tests   xUnit tests for the pure logic
```

- `ViWer.Core.Interop` holds every `DllImport` in one place, with the Win32 pitfall noted where it
  matters. No HWND work reaches a view model.
- `SerializedWindowDispatcher` gives each target handle its own gate, so a restore cannot interleave
  with a move.
- `SessionManager` lives in the app because it owns WPF windows. Core only sees `ISessionManager`.
- Window events come from out-of-context `SetWinEventHook` hooks on the UI thread. There is no tight
  polling loop: a one-second watchdog per real session, one 700 ms source check per mirror.
- Mirror controls live in a separate transparent overlay window. A DWM thumbnail is drawn above the
  host's WPF content, so a control inside the mirror window would be hidden.


