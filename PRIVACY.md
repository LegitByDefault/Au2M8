# Au2M8 privacy contract

This project is intended to operate offline.

1. No telemetry, analytics, remote crash reporting, remote logging, cloud AI, sign-in, or automatic update checks. Optional developer diagnostics may be enabled by the user; they remain on this PC and are not transmitted.
2. No outbound network requests are permitted in the application.
3. Recordings are stored under the current Windows user's Documents folder. Chat memory is stored as plain text JSON under `%LOCALAPPDATA%\\Au2M8\\ChatMemory.json`; do not enter passwords or secrets. Use Delete memory to erase the saved context.
4. No recording content is uploaded or shared.
5. The bundled Qwen3 model runs through a local llama.cpp CPU process using files on disk. It does not start a server, make loopback HTTP requests, or connect to a cloud service. Chat prompts and saved memory stay on this PC. Screen contents, OCR text, keystrokes, and recordings are not sent to the model unless the user copies them into the chat.
6. Optional developer diagnostics are disabled by default. When enabled, they record only technical exception metadata (timestamp, app version, exception type, HRESULT, and stack trace) to a local JSONL file under `%LOCALAPPDATA%\\Au2M8\\Diagnostics`. Exception messages are omitted because they may contain private paths or input. Screen contents, OCR/accessibility text, typed text, keyboard/mouse recordings, chat prompts/responses, and file contents are excluded. Logs are never uploaded and can be manually deleted by the user. AI permission/action audit logs are separate local security records.\n7. Any future feature that would require network access must be excluded unless the user explicitly revises this policy and the behavior is clearly disclosed.

The release workflow downloads the AI runtime and model at build time and verifies their SHA-256 hashes before packaging. The application does not download model files at runtime. The project should be reviewed for these requirements before each release.
