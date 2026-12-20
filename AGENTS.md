# Working on beQuiet

Read [docs/development.md](docs/development.md) for the code layout, the dictation rules and the commands.

## Workflow

- Work in small, testable steps. Choose simple implementations and leave unrelated improvements as suggestions.
- Run the simulated checks after changing the fade, the dictation rules, the settings or the startup options.
- Ask before running anything that changes the volume of the PC.
- Keep dependencies minimal. Before adding an external package, explain its purpose, source, version and license.
- Write the app text, code, comments and documentation in English. Keep the README for someone discovering the app.

## Product boundaries

- Use session metadata for microphone detection. Never open a recording stream, read microphone samples, process speech or capture loopback audio.
- Keep normal operation offline and telemetry-free. Avoid usage history and media titles. Require no administrator privileges, drivers or services.
- Only adjust an unambiguously identified playback session. Preserve mute and master volume. Keep a manual change while dictation lasts, then restore the volume from before dictation. Never raise a quiet session to the configured target.
