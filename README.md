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
- Playback confirmation in safety mode; a three-second focus-switch countdown before input begins; new recordings save the names of target application processes and playback blocks when a different app is foreground; F12 emergency stop, with automatic release of held keys/buttons if playback is interrupted.
- Playback validates loaded recording event types, key codes, pointer coordinates, delays, and event count before sending live input. Missing or null event lists in imported JSON are normalized safely before display.
- Playback preserves recorded pauses up to five minutes; longer or invalid delays are rejected during recording validation.
- Playback of selected recordings; recording and playback are prevented from running at the same time.
- Built-in Help / How to use guide covering recording, playback, queues, screen triggers, privacy, and current limitations.
- Local JSON save/load with a Save As dialog, overwrite confirmation, and visible error handling.
- Visible playback queue with add, remove-selected, and clear controls; queue edits are applied to the next run while an active run uses a fixed snapshot.
- Playback queue with a user-selected repeat count (1–100 passes) and a stop control.
- F12 emergency stop during playback.
- Local screen-region monitoring using sampled pixels on the primary display, with optional wait-for-change followed by wait-until-stable behavior.
- Optional trigger to play the selected recording or playback queue after the sampled region changes and then remains visually unchanged for the chosen duration. The monitor samples 256 pixels every 500 ms; it can miss changes between sample points, and change-first mode waits indefinitely until a sampled change occurs (use Cancel wait to stop it).
- Sky-blue Au2M8 identity.

## Build (Windows)

Install the .NET 8 SDK, then from this folder:

```powershell
dotnet build .\\Au2M8\\Au2M8.csproj -c Release
dotnet publish .\\Au2M8\\Au2M8.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The published app is self-contained. The build uses the .NET SDK and Windows desktop targeting packs; end-user execution does not require a separate .NET installation.

## Current limitations

This is an initial source foundation, not a finished installer. OCR/text recognition, exact window-title/control targeting, and repeat-until-condition workflow editing remain future work. New recordings capture the process names receiving mouse or keyboard actions and check that one of those processes is foreground after the playback countdown; older recordings without this metadata still require manual target checking. Screen monitoring now supports dragging a rectangle over the primary display or entering pixel coordinates manually. It samples pixels locally and detects sampled visual changes and stability, not text or semantic state. These features and the keyboard/mouse hooks still need Windows build and interactive testing. Mouse playback acts on the live desktop. After starting playback, use the three-second countdown to switch to the intended target app. New recordings are blocked if the foreground process does not match a process captured during recording; this process-name check is a guardrail, not exact window or control targeting.


## Automated Windows build

Every push to `main` starts a Windows CI build. The workflow compiles the WPF project and publishes a self-contained x64 build as a GitHub Actions artifact. This gives us a real Windows compile check; it does not replace interactive testing of mouse/keyboard hooks on a user's desktop.


## Windows app icon

The sky-blue Au2M8 icon is generated locally by the checked-in PowerShell script using Windows' built-in System.Drawing APIs. Before building locally, run:

~~~powershell
.\Au2M8\make-icon.ps1
dotnet build .\Au2M8\Au2M8.csproj -c Release
~~~

The Windows Actions workflow generates the icon before build and publish, embedding it in the executable without a NuGet dependency or an online asset fetch.
