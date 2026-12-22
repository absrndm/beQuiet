# beQuiet

Turn down or pause your media while you dictate.

beQuiet is a small Windows 11 tray app that automatically lowers or pauses your music, videos and podcasts when you start dictating. When you release the microphone, beQuiet restores the volume or resumes playback. Choose audio ducking or pause for voice typing and dictating prompts to Claude Code, Codex and other AI tools.

<img src="docs/panel.png" alt="Dampen lowers playback to 15% during dictation" width="320">
<img src="docs/pause.png" alt="Pause resumes playback at up to 50% before fading back up" width="320">

## Features

- Pauses playing media and resumes the sessions it paused in **Pause** mode.
- Keeps the music low while the microphone is in use, even if you pause to think.
- Lets you set how low the volume drops and how long it takes to go down and come back.
- Ignores chat apps such as Discord, Teams and Zoom, and any other app you choose.
- Changes only the player's volume, never the master volume.
- Works offline and never records you.
- Runs from a single 0.6 MB `.exe`, with no installer or admin rights.

## Download

1. Get `beQuiet.exe` from the [latest release](https://github.com/absrndm/beQuiet/releases/latest).
2. Put it in any folder and open it. The icon appears next to the clock or under the hidden icons arrow.

It needs 64-bit Windows 11 and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). If the runtime is missing, a message offers to download it.

The executable isn't signed, so Windows may say that it protected your PC the first time. To open it anyway, choose **More info** and then **Run anyway**.

## Usage

Right-click the tray icon to open the panel. Choose **Dampen** (the default) or **Pause**. Each mode remembers its own times.

**Pause** pauses sessions that are playing through Windows media controls when dictation starts. Pressing Play during dictation works immediately. It waits after dictation and resumes only the sessions it paused. The slider sets the starting volume for the fade back up (50% by default), capped at the original volume. Fades apply when one player has a clear audio match. Otherwise playback pauses and resumes directly.

In **Dampen**, the slider sets how low the media goes, and the times below it set the fade down, the wait after the microphone is released and the fade up. By default, the media drops to 15% over 0.2 seconds, waits 0.5 seconds after the microphone is released and returns to its original volume over two seconds.

The switch at the top turns beQuiet off. If you move the player's volume while dictating, it stays there until the microphone is released and then returns to where it was before.

In **Settings** you can:

- Turn on **Start with the system**.
- Adjust **Playback polling interval** to choose how often Dampen checks for new players during dictation (60 ms by default). Lower values respond faster but use more CPU. Higher values use less CPU but may add a slight delay.
- Add beQuiet to the Start menu.
- Choose the **Excluded apps**, which can use the microphone without lowering the media. If one is missing, use the microphone in it and open the list again.

## Portable use

Your settings are saved in `%LOCALAPPDATA%\beQuiet`, not next to the executable. If you move the file, open it once from the new folder to update its startup entry and Start menu shortcut. To update manually, exit beQuiet and replace the file.

The portable app checks GitHub Releases once when it starts, if online. You can turn off **Check for updates on startup** in **Settings**. GitHub receives the request and your IP address. Dictation works without internet. There are no periodic checks or background services.

When a newer version is available, click **Update** to download it, check its SHA-256 digest against GitHub and restart in the same folder. If the folder blocks new files, beQuiet stays open and offers to open the release page for a manual download. Automatic checks require a public repository.

To remove it, turn off **Start with the system**, choose **Exit** and delete the executable, the settings folder and the Start menu shortcut.

## Compatibility

beQuiet works with players that report to the Windows media controls. It has been tested with Spotify from the Microsoft Store and YouTube in Chrome.

- Dampen lowers each playing app with a unique audio match. If one app has multiple matching audio sessions, beQuiet skips that app.
- A browser counts as a single player, so all its tabs are lowered together.
- A call or voice message in a browser tab counts as dictation.
- If the media drops too much, Windows may be lowering it too. Choose **Do nothing** in the Communications tab of the Windows sound settings.

## Privacy

beQuiet only asks Windows which apps are using the microphone. It never accesses the audio from your microphone or your player, reads media titles or keeps a usage history. It has no telemetry.

Besides your settings, it saves the player's app and volume while it's lowered, so it can restore them if beQuiet crashes or is force-closed.

## Build from source

You need Windows 11 and the .NET 10 SDK.

```powershell
dotnet build
dotnet run --project tests/BeQuiet.Simulation -- --skip-registry
dotnet publish src/BeQuiet.App -p:PublishProfile=Portable
```

The last command puts the portable executable in `artifacts\portable`. The [development notes](docs/development.md) cover the code layout, the checks and the diagnostic tool.

## Support and contributions

beQuiet is a personal project, shared as is. I don't offer support or accept pull requests, but you're free to fork it and make it your own.

## License

[MIT](LICENSE). The executable includes the .NET launcher, whose notice is in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) and in **Settings > About > Licenses**.
