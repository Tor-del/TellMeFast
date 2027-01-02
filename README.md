<p align="center">
  <img src="assets/icon.png" width="88" alt="">
</p>
<h1 align="center">Tell Me Fast</h1>
<p align="center">
  Read selected text and clipboard contents aloud with Microsoft Edge TTS.<br>
  Tell Me Fast runs in the Windows system tray. Start reading without switching apps.
</p>
<p align="center">
  <a href="https://github.com/Tor-del/TellMeFast/releases/latest"><img src="https://img.shields.io/github/v/release/Tor-del/TellMeFast?label=release&amp;color=2563eb" alt="Latest release"></a>
  <a href="https://github.com/Tor-del/TellMeFast/actions/workflows/windows.yml"><img src="https://github.com/Tor-del/TellMeFast/actions/workflows/windows.yml/badge.svg?branch=main" alt="Windows build and release"></a>
</p>
<p align="center">
  <strong><a href="https://github.com/Tor-del/TellMeFast/releases/latest">Download for Windows x64</a></strong> ·
  <strong>English</strong> · <a href="README.ru.md">Русский</a>
</p>
<p align="center">
  <img src="assets/voice-en.png" width="640" alt="Voice, speed, pitch and volume controls in the dark theme">
</p>

## Quick start

1. Open the [latest release](https://github.com/Tor-del/TellMeFast/releases/latest). Run **Setup x64** to install for your Windows account, or extract **Portable x64** and launch `TellMeFast.exe`. Both packages include .NET 10.
2. Double-click the tray icon. Under **Voice**, choose a voice for the language you want to hear. Try `en-US-AriaNeural` for English, or select **All voices** to load the full list. Click **Play sample**, then **Save**.
3. Select a sentence in a browser or text editor and press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd>. Release the keys to start reading.

> [!IMPORTANT]
> Speech requires an internet connection. Tell Me Fast sends the text to Microsoft Edge TTS. Keep confidential text out of the reader.

| Default shortcut | Action |
| --- | --- |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>S</kbd> | Copy the selection and read it aloud. This replaces the clipboard contents. |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>R</kbd> | Read text already on the clipboard. |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>X</kbd> | Stop playback. Starting a new reading also stops the previous one. |

The selection shortcut sends **Ctrl+C** to the active window. In a terminal this can interrupt a running process. In terminals and apps running as administrator, copy the text manually and use **Ctrl+Alt+R**.

<details>
<summary>Customize keyboard shortcuts, mouse buttons and double taps</summary>

Open **Hotkeys**, click an action, press the new key or mouse button inside the window, then click **Save**. **Esc** cancels capture. **Delete** disables the second or third action.

- **2×** triggers an action on two presses within 400 ms. Assign the **~ / Ё** key without Shift to enable this automatically. A single unmodified tap returns to the same active window after up to 400 ms. Other bindings reserve the first press too.
- Navigation keys, the numeric keypad, F1–F11, F13–F24 and Caps Lock work on their own. A bound Caps Lock press does not change case. Letters and top-row digits require Ctrl or Alt.
- Middle and side buttons work alone or with modifiers. Left and right clicks require Ctrl, Alt or Shift.

Shortcuts override their usual actions globally. Uncheck **Enable hotkeys** in the tray menu to release them all, even after a restart. The player and tray commands remain available.

</details>

## Make it yours

- **Playback** — Drag the floating player by its top edge. Pause, resume, skip 10 seconds in either direction or use the timeline. The ≈ symbol marks an estimate while audio is loading. The player hides the text and closes when playback ends.
- **Appearance** — Follow the Windows theme, choose light or dark mode, or hide the player. To launch the app at sign-in, enable **Start with Windows** in the sidebar.
- **Language** — Setup uses the language you select. On first launch, the portable app uses Russian on Russian-language Windows and English elsewhere. Older settings without a language keep Russian. To switch, go to **Настройки → Интерфейс → Язык интерфейса → English → Сохранить**. Changing **Appearance → Language** leaves the voice unchanged.

### Reading rules

By default, `## **Introduction**` sounds like “Introduction” and Markdown links are read by label. In **Rules**, disable **Read Markdown without formatting** to hear the source text, or skip plain web addresses separately.

After local Markdown and link cleanup, the pronunciation dictionary applies one replacement per line, from top to bottom. Matches are case-sensitive and can occur inside words. Leave the right side empty to remove a phrase.

```text
SQL => sequel
API => A P I
[ad] =>
```

### History and privacy

Open **History** from the tray or sidebar to replay any of the last 20 readings, delete an entry or clear the list. Replay starts from the beginning with the original voice, speed and pitch, using your current saved volume. It skips text processing.

- **Copy original text** copies the full text before Markdown cleanup, link removal and dictionary replacements. Older entries only have the spoken text.
- **Save as MP3** exports the whole reading with the original voice, speed and pitch, even if playback stopped early. Choose a file name and folder. Closing Settings cancels an unfinished export. Clearing history leaves exported files in place.

| Stored under `%LOCALAPPDATA%\TellMeFast` | Contents |
| --- | --- |
| `settings.json` | Settings and pronunciation dictionary |
| `history.dat` | Original and processed text, voice, speed, pitch and time, protected by Windows DPAPI for the current user |

The app saves each entry when the first audio chunk arrives. Samples, replays and requests that return no audio leave no entry. If saving fails, history stays in memory. The app caches up to 2 MB of audio per entry in memory. Replay and MP3 export send the processed text of missing audio chunks to Microsoft again. After a restart, this includes the entire reading.

Voice lists and synthesis use an unofficial Edge TTS interface that may change. The app connects to `speech.platform.bing.com` and `api.msedgeservices.com` over HTTPS and WSS on port 443.

## Downloads and updates

The installer and app are unsigned. To check a download, run `Get-FileHash -Algorithm SHA256 .\<filename>` in PowerShell with the actual file name and compare the hash with its entry in `SHA256SUMS.txt` from the same release.

Open **About** or choose **Check for updates** from the tray. Save any pending changes before confirming. You can cancel during the download. The app checks the size and SHA-256 against GitHub metadata, stops playback, applies the update and returns to the tray. Portable updates replace only the executable and require write access to its folder.

Since v1.2.0, the app checks GitHub Releases 15 seconds after startup, then daily, retrying after an hour on network errors. These checks omit your clipboard, history and settings. Uncheck **Check for updates automatically** in the tray to turn them off. For older versions, exit the app and install the latest release manually once.

## Build from source

On Windows x64, install the .NET 10 SDK, PowerShell 7 and Inno Setup 6.3 or later. Make sure `ISCC.exe` is on your `PATH`.

```powershell
./scripts/build.ps1
```

If the SDK reports `SourceRoot.RevisionId` is not a valid commit hash in a SHA-256 checkout, set `$env:EnableSourceControlManagerQueries = 'false'` in the current PowerShell session and retry.

The [build script](scripts/build.ps1) runs offline tests and writes the installer, portable ZIP and checksums to `artifacts/dist`. The optional `dotnet run -- --test network` sends a short test phrase to Edge TTS.

Open a pull request against `main`. [GitHub Actions](https://github.com/Tor-del/TellMeFast/actions/workflows/windows.yml) builds the app, tests both upgrade paths and uploads the packages. For a release, bump `<Version>` in `TellMeFast.csproj` to a new `X.Y.Z`. After a successful build on `main`, the workflow creates the tag and [release](https://github.com/Tor-del/TellMeFast/releases). Existing releases stay intact.

### Third-party components

- [Markdig](Markdig-LICENSE.txt) parses Markdown (BSD-2-Clause).
- [NAudio](NAudio-LICENSE.txt) plays audio (MIT).
- [ScreenReader.Edge and ScreenReader.Speech](Vendor/THIRD-PARTY-NOTICES.md) connect to Edge TTS. The vendored source includes pitch support and licensing notices.
