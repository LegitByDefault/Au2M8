# Au2M8

Au2M8 is a Windows desktop automation app designed to run locally.

## Privacy and network policy

- No analytics, telemetry, cloud services, account system, or auto-update mechanism.
- No network APIs or outbound HTTP calls are included in the application source.
- Recordings are JSON files stored under `Documents\\Au2M8\\Recordings`.
- The project has no third-party NuGet package references.
- Screen OCR uses the built-in Windows OCR engine in the signed MSIX package; it does not download language packs or send screen contents anywhere. Cloud AI is out of scope unless the user explicitly changes this requirement.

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
- Windows UI Automation text reading for accessible controls inside the selected screen rectangle. The reader records control types and names, detects independently scrollable controls, samples vertical/horizontal scroll positions, and attempts to restore each control's original scroll position.
- Clipboard-free Unicode text transfer to a selected destination application. The user selects the destination by switching to it during a short capture countdown; its intended input field must be focused.
- Automatic text transfer after the monitored region becomes stable is enabled by default. The optional Request Approval checkbox displays a preview and requires confirmation before transfer.
- The text reader and transfer path operate locally and do not read or overwrite the clipboard.
- Each recording can store an ordered monitor sequence of multiple screen rectangles, each with its own stable duration and optional wait-for-change setting. Run the sequence to monitor area 1, then area 2, and so on within the same saved recording.
- Optional trigger to play the selected recording or playback queue after the sampled region changes and then remains visually unchanged for the chosen duration. The monitor samples 256 pixels every 500 ms; it can miss changes between sample points, and change-first mode waits indefinitely until a sampled change occurs (use Cancel wait to stop it).
- Sky-blue Au2M8 identity.

## Build and distribution (Windows)

Install the .NET 8 SDK, then from this folder:

```powershell
dotnet build .\\Au2M8\\Au2M8.csproj -c Release
dotnet publish .\\Au2M8\\Au2M8.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The published app is self-contained. The build uses the .NET SDK and Windows desktop targeting packs; end-user execution does not require a separate .NET installation. GitHub Actions creates a release bundle containing a portable ZIP and a signed MSIX installer. The MSIX gives the WPF desktop app package identity for Windows OCR. The build uses a temporary self-signed certificate; the installer script trusts that certificate for the current Windows user before installing. This is a development signing certificate, not a verified commercial publisher identity.

## Current limitations

This is an evolving source foundation, not a finished installer. Pixel-based screen monitoring is separate from text reading: it detects sampled visual changes and stability, not meaning. UI Automation can only read content that an application exposes through Windows accessibility providers; some editors, canvases, remote desktops, custom-rendered controls, and graphics-only content may expose little or no text. The current reader inspects accessible scrollable controls at a set of horizontal/vertical positions, reads exposed descendant text at each viewport, and restores the prior scroll position, but this is not a guarantee that every off-screen item in every application was exposed. The portable ZIP does not have package identity and may not be able to use Windows.Media.Ocr; install the MSIX build for that feature. Windows OCR uses languages already installed on the PC. It does not download language packs. Automatic text transfer is enabled by default after a monitored region becomes stable; Request Approval can be enabled to preview and approve each transfer. Transfer sends Unicode keyboard input to the selected destination window and requires the intended input field to retain focus. It does not use the clipboard. These features and the keyboard/mouse hooks still need interactive testing on a user's desktop. Mouse playback acts on the live desktop. After starting playback, use the three-second countdown to switch to the intended target app. New recordings are blocked if the foreground process does not match a process captured during recording; this process-name check is a guardrail, not exact window or control targeting.


## Automated Windows build

Every push to `main` starts a Windows CI build. The workflow compiles the WPF project and publishes a self-contained x64 build as a GitHub Actions artifact. This gives us a real Windows compile check; it does not replace interactive testing of mouse/keyboard hooks on a user's desktop.


## Windows app icon

The sky-blue Au2M8 icon is generated locally by the checked-in PowerShell script using Windows' built-in System.Drawing APIs. Before building locally, run:

~~~powershell
.\Au2M8\make-icon.ps1
dotnet build .\Au2M8\Au2M8.csproj -c Release
~~~

The Windows Actions workflow generates the icon before build and publish, embedding it in the executable without a NuGet dependency or an online asset fetch.
