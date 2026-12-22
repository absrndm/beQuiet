# Working on beQuiet

Read [docs/development.md](docs/development.md) for the code layout, the dictation rules and the commands.

## Workflow

- Work in small, testable steps. Choose simple implementations and leave unrelated improvements as suggestions.
- Run the simulated checks with `--skip-registry` after changing the fade, the dictation rules, the settings or the startup options. Only run registry tests with explicit permission.
- Ask before running anything that changes the volume of the PC.
- Keep dependencies minimal. Before adding an external package, explain its purpose, source, version and license.
- Write the app text, code, comments and documentation in English. Keep the README for someone discovering the app.

## Product boundaries

- Use session metadata for microphone detection. Never open a recording stream, read microphone samples, process speech or capture loopback audio.
- Keep dictation offline and telemetry-free. Only contact GitHub for the optional startup check and user-requested downloads. Avoid usage history and media titles. Require no administrator privileges, drivers or services.
- Only adjust the volume of an unambiguously identified playback session. In Pause mode, resume only sessions beQuiet successfully paused. Preserve mute and master volume. Keep a manual change while dictation lasts, then restore the volume from before dictation. Never raise a quiet session to the configured target.

## Privacy and releases

- Use only the project alias ABSRNDM and its GitHub noreply address for Git authors and committers. Check both identities before committing or tagging. Stop if either exposes personal information.
- Keep real names, personal email addresses, local user paths and machine identifiers out of tracked files, screenshots, metadata, logs and release assets. Inspect the diff and portable executable before publishing.
- Use MAJOR.MINOR.PATCH and matching vX.Y.Z tags. Increment the patch for fixes and default tuning, the minor for compatible features and the major for breaking changes. Version each release, not each commit.
- Record user-visible changes under Unreleased in [CHANGELOG.md](CHANGELOG.md). Follow the [release checklist](docs/development.md#release-checklist) before publishing.
