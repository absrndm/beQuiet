# Development notes

How beQuiet is built and checked, and why it works the way it does. The [README](../README.md) presents the app.

## Code layout

`src/BeQuiet.Core` holds the code shared by the tray app in `src/BeQuiet.App` and the console diagnostic in `src/BeQuiet.Diagnostic`.

| File | Responsibility |
|---|---|
| `TrayApp` | Owns the tray icon and opens its panel, and restores the player on exit or sign-out |
| `TrayPanel`, `PanelControls` | The panel with its pages: main, Settings, Excluded apps, About and Licenses |
| `PanelAccent` | Fades the violet of the panel to gray when the app is off |
| `PanelArt`, `PanelTheme` | Name and icons drawn in code and the light and dark colors |
| `PanelPlacement` | Centers the panel on the tray icon and keeps it on the screen |
| `TrayIcon` | Draws the tray icon for each state, including the frames of the moving chevron, and finds where it is |
| `TrayAnimation` | Plays the chevron while the volume comes back |
| `BeQuiet.ico` | Icon of the executable, exported from `TrayIcon.Draw` in its play state from 16 to 256 pixels. Export it again if that drawing changes |
| `DictationSettings` | Values the panel edits, with their limits |
| `SettingsFile` | Loads and saves those values as JSON |
| `StartupEntry` | Starts the app at sign-in through the Run key of the user |
| `StartMenuShortcut` | Adds the app to the Start menu of the user and tells whether it is there |
| `DictationWorker` | Runs the loop on its own thread and turns it on and off |
| `SingleInstance` | Refuses a second process that could change volumes |
| `DictationLoop` | Polls the microphone and drives the rules |
| `DictationDucker` | Decides when to lower, restore or switch players |
| `SessionVolume` | Fades one session and remembers its original volume |
| `PendingVolumes` | Saves the original volume while a player is low, so the next run can recover it |
| `PlaybackSessions` | Matches playing apps to unique audio sessions |
| `MicrophoneSessions` | Lists the apps that hold the microphone and applies exclusions |
| `MediaControls`, `CoreAudio` | Windows interop, declared by hand |
| `SafeExit` | Restores the volume before the console exits |

The WinRT and Core Audio interfaces are declared by hand, so the project needs no external packages.

## Build and check

Use Windows 11 and the .NET 10 SDK.

```powershell
dotnet build
dotnet run --project tests/BeQuiet.Simulation -- --skip-registry
```

The simulated checks cover the fade, dictation, worker, single instance, icon state, panel placement, time limits, settings file and Start menu shortcut. They also cover a lost audio output, a closed player, failing media controls, the gap left by sleep and forced ends. They use a fake volume, never touch real audio and exit with code 0 when all pass.

Omit `--skip-registry` only with explicit permission to run the startup entry tests. They create and delete the test key `HKCU\Software\BeQuiet.Simulation`.

Open `src/BeQuiet.App/bin/Debug/net10.0-windows/beQuiet.exe` from File Explorer. An app started from a terminal can be closed along with it, which leaves no time to restore the volume.

### Portable executable

```powershell
dotnet publish src/BeQuiet.App -p:PublishProfile=Portable
```

The profile makes one executable of about 0.6 MB that uses the installed .NET 10 Desktop Runtime. If the runtime is missing, the launcher that the SDK puts in every .NET executable shows a message with a button to download it. The profile turns on the single file late in the build because the SDK otherwise downloads three runtime packages that are not used.

Carrying .NET inside would make the file about 49 MB and put [part of it](https://github.com/dotnet/core/blob/main/license-information-windows.md) under the .NET Library License instead of MIT.

### Release checklist

1. Review [Unreleased](../CHANGELOG.md#unreleased) against the last release tag. Choose one version for the whole release using the [version rules](../AGENTS.md#privacy-and-releases). A new default should leave existing saved values intact. Document any required migration.
2. Set `Version` in `src/BeQuiet.App/BeQuiet.App.csproj`. Move the release notes to a dated heading (`X.Y.Z - YYYY-MM-DD`) and keep an empty Unreleased section. Update the README if installation, permissions, network access or controls change.
3. Build, run the simulated checks and publish the portable executable locally. Record any skipped checks. Verify that the executable's product version matches the project version.
4. Check the Git identities, diff, release notes, screenshots and executable metadata against the privacy rules. Review the files to upload individually. Leave out debug symbols and local build logs.
5. When publication is authorized, tag the verified commit as `vX.Y.Z` and attach the matching `beQuiet.exe` to its GitHub Release. Verify the published download matches the tested file. Use a new version for corrections so each tag identifies one build.

## Playback modes and updates

Run the portable executable with `--preview` to open the panel with the worker off, default settings in memory, no startup changes and no network check. Turning it on controls real playback.

`DictationPause` holds session references only for the current dictation. A single matched player fades to zero before pausing and returns to its original volume while paused. The resume fade starts at the lower of the saved resume volume (50% by default) and the original level. Multiple players use direct commands. Only the initial snapshot can trigger a pause. Reopening the microphone during the wait continues the same dictation. A rejected Play gets one retry after 300 ms on the same paused session. A manual restart observed after a confirmed pause releases that session. Closing the app resumes pending sessions. A forced termination loses the session references.

`ReleaseUpdate` accepts stable vX.Y.Z releases with a beQuiet.exe asset and a SHA-256 digest. Trust rests on GitHub over HTTPS and the repository's publishing permissions. The digest checks integrity, not an independent publisher signature. If a temporary file cannot be created beside the executable, the app offers a manual download before exiting. The running file is renamed before replacement. An immediate launch failure restores the old file. The new process cleans up the backup after startup.

- **Pause:** Dampen is the default. Pause only sessions that are playing. Resume only sessions beQuiet successfully paused and can still identify. Leave previously paused sessions alone. Keep separate timing settings for each mode.
- **Updates:** Keep dictation fully functional offline. When enabled (the default), check GitHub Releases once at startup without blocking the app. Skip the check when offline. Do not retry, poll, install a service or send telemetry. Download and install only on request. Verify authenticity before replacing the executable and preserve settings.

## Dictation rules

Any app that is not excluded and holds the microphone counts as dictation. The loop polls the active capture sessions every 250 ms. A browser process does not identify a tab.

`DampenGroup` runs one `DictationDucker` per playing app. Each app must have exactly one matching active session that no other playing app claims. When switching to Pause, send the pause commands before restoring the lowered volumes. In the reverse direction, prepare uniquely matched mixer sessions before sending Play, including inactive sessions belonging to paused players. An interrupted fade transfers its existing volume handle directly. During dictation Dampen polls for new players every 60 ms by default. Settings allows 20 to 200 ms in 10 ms steps. Fade timing and microphone checks have separate schedules. External playback can be audible before Windows exposes the session. Packaged apps are matched by app ID and others by executable name. Apps that do not report to the Windows media controls are ignored, which keeps the sound cues of dictation apps from being selected.

With the default settings, the player drops to 15% over 0.2 s. After the last capture ends, the app waits 0.5 s and raises the volume over two seconds. Dictating again before the end lowers it again and keeps the first original volume.

- A manual change lasts until the rise starts. Moving the volume during the rise stops it and keeps that value.
- If the player stays paused for one second during dictation, its original volume returns at once, so a paused app is not left altered. Shorter pauses are ignored because some players report them between tracks.
- Playback that starts during dictation is lowered at once. Switching to another player restores the first one.
- Excluding the last app that counts as dictation while it is in use restores the player in one step.
- Turning the app off restores the player with a quick fade. Exit and signing out restore it in one step.

### Failures and forced ends

If audio calls keep failing for one second, beQuiet tries to restore the player once more and lets go of it. A player that moves to another output while it is low may stay at full volume there until the next dictation.

Before lowering a player, beQuiet writes its app ID, its original volume and the floor to `%LOCALAPPDATA%\beQuiet\pending.json`, and deletes them once it is restored. After a forced end or a power cut, the next run restores that player in one step when its session is unambiguous and still at the floor. If its volume is anywhere else, beQuiet leaves it alone and forgets it, which includes a forced end in the middle of a fade.

## Tray app

The icon shows play while waiting, a microphone during dictation and a chevron that moves up from the end of dictation until the volume is back. The pass in progress ends before the play icon appears. The icon turns gray when the app is off. The animations are skipped when Windows animations are off.

The panel is a plain window because a `ContextMenuStrip` keeps the arrow keys for itself. It closes when it loses the focus and follows the theme of the taskbar, not the one of the apps. Escape and the back button of the mouse go back one page at a time, and close the panel from the main one. Its tooltips let the mouse through, since Windows gives a normal one the focus when clicked, which would close the panel.

In Dampen the floor keeps the first focus, so a stray Space does not turn the app off. Holding the speaker icon for three seconds restores the default volume and times.

### Settings

Closing the panel saves the values in `%LOCALAPPDATA%\beQuiet\settings.json`. A missing or damaged file gives the defaults. The names of the excluded apps are process names and can also be edited in the `excludedApps` list of that file while beQuiet is closed.

Excluded apps lists the saved exclusions, the default ones and the running apps that Windows lists with a microphone session. The list is read each time it opens, and only the excluded names are saved.

Start with the system writes the path of the executable to the `Run` key of the user in the registry. Add to Start menu creates `beQuiet.lnk` in the Start menu of the user, and only shows while the shortcut is missing, damaged or pointing to another copy. Windows is the only place that stores both, so the panel always shows the real state. Neither needs elevation.

Each time the app opens, it corrects the entry and the shortcut if the program they name no longer exists. They are left alone while that copy exists, so a development build does not take them from the installed one.

The app, its executable, the settings folder and the startup entry are named beQuiet. The projects and folders of the code use BeQuiet.

## Diagnostic tool

The console diagnostic shows what beQuiet sees. Run it in a normal desktop session without elevation. The tray app, `--dictation` and `--volume-test` refuse to start while another of them is running, since a second instance could take an already lowered volume as the original.

```powershell
dotnet run --project src/BeQuiet.Diagnostic                              # Apps that start and stop using the microphone
dotnet run --project src/BeQuiet.Diagnostic -- --check                   # The same, once
dotnet run --project src/BeQuiet.Diagnostic -- --playback                # Players, active sessions and Dampen matches
dotnet run --project src/BeQuiet.Diagnostic -- --playback --check        # The same, once
dotnet run --project src/BeQuiet.Diagnostic -- --volume-test --dry-run   # What the volume test would change
dotnet run --project src/BeQuiet.Diagnostic -- --volume-test             # Lowers the selected session for five seconds
dotnet run --project src/BeQuiet.Diagnostic -- --dictation               # The dictation rules, with a log
```

The first mode and `--dictation` accept process names to replace the default exclusions, such as `-- --dictation Discord Zoom`. Stop any continuous mode with Ctrl+C, which restores the volume. The first two modes and `--playback` are read-only.

## Compatibility

Tested with Spotify from the Microsoft Store and YouTube in Chrome as players, and with dictation in Chrome, Claude Desktop and ChatGPT Desktop. Discord held the microphone without lowering the media.

Not tested yet: Firefox, Edge and the desktop version of Spotify as players, Zoom and Teams as excluded apps, and changing the audio output, sleeping or closing the player while it is low. Those last three pass the simulated checks. Firefox is recognized only in its default install location.
