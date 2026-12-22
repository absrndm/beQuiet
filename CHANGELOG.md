# Changelog

## Unreleased

## 1.1.1 - 2026-12-22

### Added

- Settings now lets you adjust the playback polling interval in Dampen from 20 to 200 ms. The default is 60 ms.

### Fixed

- Switching from Pause to Dampen lowers identifiable sessions before Play. Dampen checks for new players more frequently during dictation.
- Switching from Dampen to Pause sends Pause before restoring the volume.
- Dampen now handles multiple independently identifiable players, including players that start later.
- Pause acts once when dictation starts. Pressing Play during dictation now works on the first try, including in another app.
- A transient playback status no longer discards a paused session. A rejected Play gets one retry.
- Pause now lets you choose the starting volume for the fade back up. It defaults to 50% and never exceeds the original volume.
- If the app folder blocks new files, Update offers a manual download and keeps beQuiet running.

## 1.1.0 - 2026-12-22

### Added

- Pause mode with separate timing settings, a magenta accent and support for multiple players.
- An optional startup check for GitHub Releases. Click Update to download and restart in place.

### Changed

- New and reset settings now lower playback to 15% over 0.2 seconds, wait 0.5 seconds after dictation ends and restore the volume over 2 seconds. Existing saved values are unchanged.

## 1.0.0

- Initial release with automatic volume reduction during dictation.
