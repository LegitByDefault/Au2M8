# Au2M8

Au2M8 is a Windows desktop automation app designed to run locally.

## Privacy and network policy

- No analytics, telemetry, cloud services, account system, or auto-update mechanism. Optional developer diagnostics can be enabled by the user; they write technical exception metadata locally only and never upload logs.
- Au2M8 makes no external network connections during normal app use. The bundled local AI starts `llama-server.exe` bound only to `127.0.0.1` and sends inference requests to that loopback address; prompts and responses stay on this PC. The server is stopped when the app closes.
- The GitHub build workflow downloads the model and runtime during packaging, verifies both SHA-256 hashes, and includes them in the release ZIP. Au2M8 does not download them when running.
- Recordings are JSON files stored under `Documents\\Au2M8\\Recordings`.
- The project has no third-party NuGet package references. The release bundle includes the llama.cpp CPU runtime (MIT) and Qwen3-0.6B Q4_0 model (Apache-2.0), with their license files.
- Screen OCR uses the built-in Windows OCR engine in the signed MSIX package; it does not download language packs or send screen contents anywhere. Cloud AI is out of scope.

## Current foundation

- Global mouse recording: movement, left/right/middle clicks, and wheel.
- Optional keyboard recording (off by default); when enabled it records keys in other applications, so do not record passwords or other sensitive input.
- Playback confirmation in safety mode; a three-second focus-switch countdown before input begins; new recordings save the names of target application processes and playback blocks when a different app is foreground; F12 global playback stop, plus Ctrl+Alt+Esc global emergency stop that revokes AI actions and requests cancellation of playback, screen monitoring, and AI generation. Held playback keys/buttons are released if playback is interrupted.
- Playback validates loaded recording event types, key codes, pointer coordinates, delays, and event count before sending live input. Missing or null event lists in imported JSON are normalized safely before display.
- Playback preserves recorded pauses up to five minutes; longer or invalid delays are rejected during recording validation.
- Playback of selected recordings; recording and playback are prevented from running at the same time.
- Built-in Help / How to use guide with a first-run safety checklist, first recording/playback walkthrough, AI permission setup, diagnostics instructions, feature explanations, privacy guidance, and current limitations.
- Local JSON save/load with a Save As dialog, overwrite confirmation, and visible error handling.
- Visible playback queue with add, remove-selected, and clear controls; queue edits are applied to the next run while an active run uses a fixed snapshot.
- Playback queue with a user-selected repeat count (1–100 passes) and a stop control.
- F12 stops playback only; Ctrl+Alt+Esc is the global AI/playback emergency stop.
- Local screen-region monitoring using sampled pixels on the primary display, with optional wait-for-change followed by wait-until-stable behavior.
- Windows UI Automation text reading for accessible controls inside the selected screen rectangle. The reader records control types and names, detects independently scrollable controls, samples vertical/horizontal scroll positions, and attempts to restore each control's original scroll position.
- Clipboard-free Unicode text transfer to a selected destination application. The user selects the destination by switching to it during a short capture countdown; its intended input field must be focused.
- Automatic text transfer after the monitored region becomes stable is enabled by default. The optional Request Approval checkbox displays a preview and requires confirmation before transfer.
- The text reader and transfer path operate locally and do not read or overwrite the clipboard.
- Each recording can store an ordered monitor sequence of multiple screen rectangles, each with its own stable duration and optional wait-for-change setting. Run the sequence to monitor area 1, then area 2, and so on within the same saved recording.
- Optional trigger to play the selected recording or playback queue after the sampled region changes and then remains visually unchanged for the chosen duration. The monitor samples 256 pixels every 500 ms; it can miss changes between sample points, and change-first mode waits indefinitely until a sampled change occurs (use Cancel wait to stop it).
- Local AI chat using the bundled Qwen3-0.6B Q4_0 model and llama.cpp CPU runtime; Send/Stop controls; local conversation memory with Clear chat and Delete memory controls. Chat memory is stored under `%LOCALAPPDATA%\\Au2M8\\ChatMemory.json`. The AI master switch starts OFF; turn it ON to enable chat. Enter sends the message, while Shift+Enter inserts a new line.
- Live Au2M8 application awareness is supplied with every chat turn: host identity/version, main UI tabs and controls, recording/playback/queue state, current Smart Actions options and text-transfer destination, active permission profile and individual grants, global action-gate state, folder scope, and approval policy. The model is explicitly told that knowing a capability exists does not grant permission; `AiPermissionBroker` and `AiActionExecutor` independently enforce the live policy at execution time. Recording, playback, and queue functions are described as user-operated controls unless an AI action tool actually exists.
- Windows CI tests the bundled local model using the same persistent llama-server and Jinja chat template as the app. Regression checks cover a greeting, structured multi-turn history, exact Au2M8 identity/version recall, and permission-profile/action-gate recall. These tests do not replace live interactive testing on the user's PC.
- Five numbered local chat context panels: 01 AI Notes (assistant-owned), 02 Your Notes, 03 Hardline Instructions, 04 Reference Folders, and 05 Included Files. Their contents are included in each local chat prompt and persisted separately under `%LOCALAPPDATA%\\Au2M8\\ChatContext.json`. Selected folders contribute their path and a bounded top-level directory listing; selected supported text/document files contribute bounded local text excerpts. The model can append an explicit `[[AU2M8_AI_NOTE: ...]]` directive to add a concise durable item to its own AI Notes panel. Folder/file references are local and can be removed from the panel. Recent conversation history is bounded to eight prior messages and 6,000 characters; optional AI Notes and Your Notes are each limited to 1,800 characters, and combined reference excerpts are limited to 3,000 characters. Hardline Instructions are preserved in full so the current question and permission rules are less likely to be crowded out of the small model's context.
- Chat context source controls: AI Notes, Your Notes and Hardline Instructions each have an include checkbox. Every selected folder/file reference has its own include checkbox and refresh schedule (every message, 1 minute, 5 minutes, 15 minutes, 1 hour, or manual only), plus a manual Refresh selected action. Refreshed content is supplied to the model on the next chat message; the timer does not run background model inference. Folder references read a bounded directory listing (up to depth 3) and supported text-file excerpts; individual file references support text/code plus Word `.docx`, PowerPoint `.pptx`, and Excel `.xlsx` text extraction, with size and expansion limits. Disabled sources are not added to the model prompt. Refresh checks run locally and do not watch or upload files.
- Permission Profiles window with Restricted, Desktop Assistant, File Assistant, Autonomous Assistant, and Advanced / Power User templates; custom named profiles can be created, duplicated, edited, activated, and deleted. Profiles separately govern screen, mouse, keyboard, file/folder/drive, application, script, and system-theme actions. The active profile and definitions are stored locally under `%LOCALAPPDATA%\\Au2M8`. Restricted starts with all AI capabilities denied. The central `AiPermissionBroker` evaluates each action as `Allowed`, `Denied`, or `ApprovalRequired`, checks file paths against configured folder scopes, rejects UNC paths and reparse-point path escapes, and appends local JSONL audit entries under `%LOCALAPPDATA%\\Au2M8\\PermissionAudit.jsonl`. The `AiActionExecutor` now exposes permission-gated screen reading/OCR, mouse movement/clicks/scrolling/dragging, Unicode keyboard input, an allowlist of navigation keys, and approved keyboard shortcuts, file read/create/edit/copy/move/delete, bounded folder listing, launching a local executable, running a local PowerShell script, and changing the current user's Windows light/dark theme. File creation/copy/move refuse overwrites; file edits require approval when configured and preserve the previous contents in a `.au2m8.bak` backup; file deletion does not delete folders. Script paths must be inside the allowed folder scope. High-impact operations can require a user approval dialog; the profile is rechecked after approval. The global AI action gate starts locked after every launch, can be explicitly enabled, and can be revoked immediately. AI action outcomes are recorded in local `AiActionAudit.jsonl`. The Permission Manager includes an **Open activity history** shortcut to the local folder containing both permission-decision and action-execution audit logs. Arbitrary shell commands are not exposed. PowerShell scripts can execute arbitrary code as the user and may access the network; only run scripts the user explicitly requested and trusts. The app itself does not make external network connections during normal use.

## Using local chat and the reference panels

The main window uses a two-column work area. **LOCAL AI CHAT** is in the left-hand column. The chat history is the large read-only box; type into the smaller message box directly beneath it.

1. Turn **AI MASTER SWITCH** ON in the top-right of the blue application header. It starts OFF each time Au2M8 launches. When it is OFF, the Send button is disabled and chat messages cannot be submitted.
2. Type your message in the box below the conversation.
3. Press **Enter** or click **Send** to submit. Press **Shift+Enter** to insert a line break without sending. Spellcheck is enabled in the chat input. The top-right AI switch has a soft static fog-like halo (no particles, bubbles, sparkles, or pulsing); OFFLINE MODE is glowing green while AI is OFF and black while AI is ON.
4. Click **Stop** to cancel an in-progress response. **Clear chat** clears the visible conversation but keeps saved local memory. **Delete memory** permanently deletes the saved chat-memory file after confirmation.
5. The separate **Enable AI action gate** control is not needed for ordinary chat. It is only needed, together with an appropriate Permission Profile, when you explicitly want the AI to perform supported desktop actions.

The **CHAT CONTEXT PANELS — numbered reference frames** section is directly below the chat controls in the same left-hand column. It is collapsed by default; expand it to access:

- **01 · AI NOTES** — persistent notes maintained by the assistant.
- **02 · YOUR NOTES** — notes you write and save.
- **03 · HARDLINE INSTRUCTIONS** — your additional instructions for the assistant.
- **04 · REFERENCE FOLDERS** — local folders selected as reference sources.
- **05 · INCLUDED FILES** — individual local files selected as reference sources.

The first three panels have individual Include checkboxes. Each folder and file reference also has its own Include checkbox and refresh schedule: every message, 1 minute, 5 minutes, 15 minutes, 1 hour, or manual only. **Refresh selected** refreshes selected sources on demand. A refresh schedule updates the locally read reference content; it does not make the model run in the background. Refreshed content is included with the next chat message. The separate **SYSTEM PROMPT · show / edit AI instructions** panel is above the conversation history and is also collapsed by default.

For ordinary conversation, you only need the AI master switch ON and the chat input/Send control. You do not need to open the context panels or enable the AI action gate.

## Build and distribution (Windows)

Install the .NET 8 SDK, then from this folder:

```powershell
dotnet build .\\Au2M8\\Au2M8.csproj -c Release
dotnet publish .\\Au2M8\\Au2M8.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The published app is self-contained. The build uses the .NET SDK and Windows desktop targeting packs; end-user execution does not require a separate .NET installation. GitHub Actions creates a release bundle containing a portable ZIP and a signed MSIX installer. Both include the bundled CPU AI runtime and model. The MSIX gives the WPF desktop app package identity for Windows OCR; its installer copies the model/runtime into `%LOCALAPPDATA%\\Au2M8`. The build uses a temporary self-signed certificate; the installer requests administrator approval, shows the certificate thumbprint, and requires the user to type `TRUST` before adding it to Local Machine\\Trusted People. This is a development signing certificate, not a verified commercial publisher identity.

For an existing MSIX installation, GitHub Actions also publishes a lightweight update containing a single `Au2M8-Updater.exe`. Extract the update, close Au2M8, and double-click the updater. After the normal Windows administrator prompt, it displays the included development certificate for review before trusting it and installing the embedded MSIX. It verifies the installed package version before reporting success. The updater contains the MSIX and certificate internally, so they are not duplicated as separate downloads. It updates the app package only and leaves the local AI model/runtime, recordings, chat memory, settings, and permission profiles in place.

## Current limitations

This is an evolving Windows desktop application. GitHub Actions packages a portable ZIP and signed MSIX installer; successful packaging does not replace interactive testing on the target PC. Pixel-based screen monitoring is separate from text reading: it detects sampled visual changes and stability, not meaning. UI Automation can only read content that an application exposes through Windows accessibility providers; some editors, canvases, remote desktops, custom-rendered controls, and graphics-only content may expose little or no text. The current reader inspects accessible scrollable controls at a set of horizontal/vertical positions, reads exposed descendant text at each viewport, and restores the prior scroll position, but this is not a guarantee that every off-screen item in every application was exposed. The portable ZIP does not have package identity and may not be able to use Windows.Media.Ocr; install the MSIX build for that feature. Windows OCR uses languages already installed on the PC. It does not download language packs. The bundled Qwen3-0.6B model is deliberately small and CPU-only; response quality and speed are limited compared with larger models and depend on the PC. The local model is not a substitute for a larger cloud assistant. Automatic text transfer is enabled by default after a monitored region becomes stable; Request Approval can be enabled to preview and approve each transfer. Transfer sends Unicode keyboard input to the selected destination window and requires the intended input field to retain focus. It does not use the clipboard. These features and the keyboard/mouse hooks still need interactive testing on a user's desktop. Mouse playback acts on the live desktop. After starting playback, use the three-second countdown to switch to the intended target app. New recordings are blocked if the foreground process does not match a process captured during recording; this process-name check is a guardrail, not exact window or control targeting.


## Automated Windows build

Every push to `main` starts a Windows CI build. The workflow compiles the WPF project, publishes a self-contained x64 build, downloads and hash-verifies the local AI runtime/model, creates the portable ZIP and signed MSIX, builds and verifies the self-contained one-click updater, and uploads both the full bundle and lightweight update as GitHub Actions artifacts. This gives us a real Windows compile and packaging check; it does not replace interactive testing of mouse/keyboard hooks or on-device model performance.


## Windows app icon

The sky-blue Au2M8 icon is generated locally by the checked-in PowerShell script using Windows' built-in System.Drawing APIs. Before building locally, run:

~~~powershell
.\Au2M8\make-icon.ps1
dotnet build .\Au2M8\Au2M8.csproj -c Release
~~~

The Windows Actions workflow generates the icon before build and publish, embedding it in the executable without a NuGet dependency or an online asset fetch.

## Developer diagnostics

Developer diagnostics are disabled by default and can be enabled from the main window. When enabled, Au2M8 writes local JSONL technical exception records to `%LOCALAPPDATA%\\Au2M8\\Diagnostics\\diagnostics.jsonl` (with one previous rotated log). Records include timestamps, app version, exception type, HRESULT, and stack trace. Exception messages are intentionally omitted because they can contain user paths or input. Logs never include screen contents, OCR/accessibility text, typed text, keyboard recordings, mouse recordings, chat prompts/responses, or file contents. No diagnostics are uploaded or transmitted. The user can open the folder from the app and manually delete logs. Existing AI permission/action audit logs are separate security records and remain local.
