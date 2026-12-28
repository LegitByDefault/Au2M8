# Au2M8

Au2M8 is a Windows desktop automation app designed to run locally.

## Privacy and network policy

- No analytics, telemetry, cloud services, account system, or auto-update mechanism.
- No network APIs or outbound HTTP calls are included in the application source.
- Recordings are JSON files stored under `Documents\\Au2M8\\Recordings`.
- The project has no third-party NuGet package references.
- Future OCR/visual monitoring must use local Windows APIs or local image processing. Cloud AI is out of scope unless the user explicitly changes this requirement.

## Current foundation

- Global mouse recording: movement, left/right/middle clicks, and wheel.
- Optional keyboard recording (off by default); when enabled it records keys in other applications, so do not record passwords or other sensitive input.
- Playback confirmation in safety mode; F12 emergency stop.
- Playback of selected recordings.
- Local JSON save/load.
- Simple playback queue.
- F12 emergency stop during playback.
- Sky-blue Au2M8 identity.

## Build (Windows)

Install the .NET 8 SDK, then from this folder:

```powershell
dotnet build .\\Au2M8\\Au2M8.csproj -c Release
dotnet publish .\\Au2M8\\Au2M8.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The published app is self-contained. The build uses the .NET SDK and Windows desktop targeting packs; end-user execution does not require a separate .NET installation.

## Current limitations

This is an initial source foundation, not a finished installer. Screen-region selection, OCR/visual-change waits, repeat-until-condition workflows, and polished safety controls are still to be implemented and tested on Windows. Keyboard capture and playback confirmation are implemented in source but have not yet been compiled or tested on Windows. Mouse playback acts on the live desktop; only run a recording when the target application and screen are in the expected state.


## Automated Windows build

Every push to `main` starts a Windows CI build. The workflow compiles the WPF project and publishes a self-contained x64 build as a GitHub Actions artifact. This gives us a real Windows compile check; it does not replace interactive testing of mouse/keyboard hooks on a user's desktop.
