# beQuiet

**Automatically lower your music and videos while you dictate on Windows 11.**

beQuiet is a small tray app that turns down Spotify, YouTube, podcasts and other media as soon as an app starts using your microphone, and brings the volume back when you finish. It's audio ducking for voice typing and speech to text, made for people who dictate to AI tools such as Claude Code, Codex, Gemini CLI and GitHub Copilot.

<img src="docs/panel.png" alt="The beQuiet panel, with the volume to drop to and the fade times" width="320">

## Features

- **Automatic.** The media drops when you start dictating, waits a second when you stop and then rises smoothly. Resume before it's back and it drops again.
- **Only the player changes.** The master volume and mute settings stay untouched, and media that is already quiet is left alone.
- **Your adjustments count.** Change the player's volume while dictating and beQuiet keeps your level until you finish, then returns to the volume you had before.
- **Calls don't trigger it.** Discord, Teams and Zoom are excluded, and you can change the list.
- **Private and offline.** It never records or listens to your microphone.
- **Small and portable.** One file of about 0.6 MB, with no installer.

## Download

1. Get `BeQuiet.exe` from the [latest release](https://github.com/absrndm/BeQuiet/releases/latest).
2. Put it in any folder and open it. The icon appears next to the clock, possibly behind the arrow for hidden icons.

It needs 64-bit Windows 11 and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). If the runtime is missing, a message offers to download it.

The executable isn't signed, so Windows may say that it protected your PC the first time. To open it anyway, choose **More info** and then **Run anyway**.

## Usage

Right-click the tray icon to open the panel. There you can choose how low the media goes, how long it takes to drop, how long beQuiet waits after you stop and how long the rise takes. Hold Shift while using the mouse wheel to change a time by whole seconds. The switch at the top turns beQuiet off and restores the volume.

In **Settings** you can:

- Start beQuiet with Windows, which is off by default.
- Add it to the Start menu.
- Choose the **Excluded apps**, which can use the microphone without lowering the media. If one is missing, use the microphone in it and open the list again.

## Portable use

beQuiet keeps its settings in `%LOCALAPPDATA%\BeQuiet`, not next to the executable, so you can replace or move the file without losing them. After moving it, open it once from the new folder and it updates its startup entry and its Start menu shortcut.

To remove it, turn off **Start with the system**, choose **Exit** and delete the executable, the settings folder and the Start menu shortcut.

## Compatibility

beQuiet works with players that report to the Windows media controls. It has been tested with Spotify from the Microsoft Store and YouTube in Chrome.

- Only one app can be playing. With two at once, beQuiet can't tell which one to lower and leaves both alone.
- A browser counts as a single player, so all its tabs are lowered together.
- A call or voice message in a browser tab counts as dictation.
- Windows can also lower other sounds during calls. If the media drops too much, choose **Do nothing** in the Communications tab of the Windows sound settings.

## Privacy

beQuiet never records audio, reads microphone samples or captures what you're playing. It only asks Windows which apps are using the microphone. It doesn't read media titles or keep a usage history.

It works offline, without telemetry, administrator privileges, drivers or services. Besides your settings, it saves the player's app and volume while it's lowered, so it can restore them if beQuiet is closed by force.

## Build from source

You need Windows 11 and the .NET 10 SDK. beQuiet is written in C# with Windows Forms and uses no external packages.

```powershell
dotnet build
dotnet run --project tests/BeQuiet.Simulation
dotnet publish src/BeQuiet.App -p:PublishProfile=Portable
```

The last command leaves the portable executable in `artifacts\portable`. The [development notes](docs/development.md) cover the code layout, the checks and the diagnostic tool.

## License

[MIT](LICENSE). The executable includes the .NET launcher, whose notice is in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) and in **Settings > About > Licenses**.
