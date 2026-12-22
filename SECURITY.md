# Security overview

This page sets out exactly what FileTagger does on a computer, what it trusts, and how it limits
the damage a bad input could cause. It's written for IT staff and anyone reasonably wary of
installing a home-grown tool. Every statement can be checked against the source code in this
repository, and file references are included so you can.

## What it does, in one paragraph

FileTagger renames files. When you commit a change, it renames the selected files, each
within its own folder, to add or remove tags in the name. It doesn't open, read, modify, move or
delete the contents of any file. The only thing it reads from your files is their name and
last-modified time.

**The only part of FileTagger that uses the network is the download of the two lists** (approved tags
and job numbers) from the addresses entered in Settings.

## What it touches

| Area | What FileTagger does | Where in the code |
|---|---|---|
| **Your files** | Renames them in the same folder (`File.Move` with `overwrite: false`). It never overwrites an existing file: if the new name is taken, that file is skipped. Nothing happens until you click **Commit** after reviewing a preview. **Undo** reverses the last commit. | `src/FileTagger.App/MainForm.cs`, `Commit()` and `UndoLast()` |
| **Network** | Two HTTPS GET requests: one for the tag list and one for the job-number list, at addresses you enter in Settings. Nothing is uploaded and nothing is sent about you or your files. The list host sees your IP address, as with any web request. | `src/FileTagger.App/ListSource.cs` (the only network code) |
| **Disk** | One folder for its own files: `%APPDATA%\FileTagger\` on Windows, `~/.config/FileTagger/` on Linux, `~/Library/Application Support/FileTagger/` on macOS. It holds `settings.json` (the two list addresses), `tags-cache.csv` and `jobs-cache.csv` (last good copy of each list), `history.txt` (your last 100 command-line entries), `rename-log.tsv` (a record of every rename, as a safety net), and, only if something goes wrong, `error-log.txt` (the error and where in FileTagger's code it happened, so you can send it in; nothing is sent automatically). | `AppSettings.cs`, `ListSource.cs`, `MainForm.cs`, `ErrorLog.cs` |
| **Registry, other programs, system settings** | None. The current version doesn't touch the Windows registry, talk to other programs, or change any system setting. (File-manager menu integration, when added, will be documented here.) | — |
| **Permissions** | Runs as the ordinary signed-in user. It never asks for administrator rights (on Windows: `asInvoker`). | `src/FileTagger.Windows/app.manifest` |
| **Telemetry** | None. No analytics, crash reporting or update checks. | — |

## Downloaded lists are treated as untrusted

The tag and job lists come from the internet, so FileTagger assumes they could be wrong or hostile.
A list is only ever used as text: it's never run, never interpreted as code, and never shown
as a web page. It's displayed only in the platform's standard controls. On top of that:

- **Plain CSV, read strictly.** The lists are read as comma-separated text by FileTagger's own short
  reader (`src/FileTagger.Core/Csv.cs`). Nothing in a cell is evaluated: no formulas, no macros, no
  type conversion. A cell that looks like a spreadsheet formula is just text, and fails the rules below.
- **HTTPS only.** Plain `http://` addresses are refused, so a list can't be swapped in transit, for
  example on public Wi-Fi. .NET also refuses to follow a redirect from HTTPS to HTTP.
- **Allow-list of characters, not a block-list.** Every entry must match exactly:
  - Tags: lowercase `a–z`, digits `0–9` and `_`, at most 40 characters. (A tag can't be exactly six
    digits, because that would look like a job number. Six-letter words like `motion` are fine.)
  - Job numbers: exactly six digits `0–9`.
  - Categories and show names: letters, digits, spaces and common punctuation (`& ' " . , ( ) / # + : ! ? -`),
    starting with a letter or digit, at most 30 / 80 characters. These are only ever displayed, never
    written into a file name, but control, invisible and text-direction characters are still refused.

  This shuts out path separators (so a tag can never move a file to another folder), characters
  Windows forbids in file names, look-alike letters from other alphabets (e.g. a Cyrillic `е` posing
  as `e`), invisible characters, and characters that reverse text direction to disguise a file's
  real extension. Anything else is ignored and listed in a tooltip.
- **Size limits.** A download over 1 MB is abandoned. A tag list with more than 200 entries or a
  job list with more than 20,000 is refused outright, because that points to the wrong file or tampering.
- **Last good copy.** A list that fails these checks is never saved, so the previous good copy stays in use.
- **Nothing happens automatically.** Even a valid but unwanted tag does nothing until a person
  picks it, sees the preview and clicks Commit, and Undo can reverse that.

The rules live in `src/FileTagger.Core/Vocabulary.cs`, and the tests in
`tests/FileTagger.Core.Tests/VocabularyTests.cs` check them against the tricks above.

## The code itself

- **Memory-safe language.** FileTagger is written in C# on .NET 10. Array bounds are checked and
  memory is managed automatically, so the buffer overflows that lead to arbitrary code execution in C and C++
  aren't possible in its code. FileTagger's own code contains no `unsafe` blocks and no direct calls into
  the operating system.
- **Commented, readable source.** Every file explains what it does and why. Start with
  `src/FileTagger.App/MainForm.cs` (the window) and `src/FileTagger.Core/` (the rules).
- **Tests.** The file-naming rules, command-line parsing and list checks have automated tests (`tests/`).
- **Third-party components.** FileTagger is built on these, all fetched from nuget.org at build time:

  | Component | Used for | License |
  |---|---|---|
  | .NET 10 runtime | Everything | MIT |
  | [Eto.Forms](https://github.com/picoe/Eto) | The cross-platform window layer, using each platform's native controls | BSD-3-Clause |
  | GtkSharp (Linux only) | Eto's bridge to GTK 3 | LGPL-2.0 |
  | MonoMac (macOS only, inside Eto) | Eto's bridge to Cocoa | MIT / Apache-2.0 |
  | Windows API Code Pack (Windows only, required by Eto) | Eto's folder-picker dialog and taskbar progress, which FileTagger doesn't use | Microsoft custom license (see note) |

  The Windows API Code Pack's license isn't an open-source license. FileTagger's license includes an
  [additional permission](LICENSE-EXCEPTION) that allows the Windows build to include it. FileTagger's own
  code stays GPL and fully open, and the Code Pack stays under Microsoft's terms.

## Checking the download

- Each release lists the **SHA-256** of every download. To check one:
  - Windows (PowerShell): `Get-FileHash .\FileTagger.exe -Algorithm SHA256`
  - macOS / Linux: `shasum -a 256 <file>`
- You can **build it yourself** from the source with the .NET 10 SDK (`./build.sh`) instead of using
  the released files.
- **Not yet code-signed**, so Windows SmartScreen and macOS Gatekeeper will warn on first run. Signing is planned.

## Removing it

Delete the program and its settings folder (listed under **Disk** above). Nothing else is left behind.

## Reporting a problem

Please report security concerns privately through this repository's
**Security → Report a vulnerability** page rather than in a public issue.
