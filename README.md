# FileTagger

A small tool for Windows, macOS and Linux that adds and removes tags in file names. It's built for people who'd rather click than write regular expressions, and
it has a command line with Tab completion for people who'd rather type.

> **Status: early test build.** Expect rough edges, and please report what you find.
> Wondering whether it's safe to run? See [SECURITY.md](SECURITY.md).

## Tag format

```
Venue walkthrough -- 2026-11-03 900636 render final.mp4
└── original name ┘    └─ date ─┘ └job┘ └── tags ──┘
```

- ` -- ` (space, two hyphens, space) separates the name from its tags.
- The **date** is optional and comes first: `YYYY-MM-DD`, taken from the file's last-modified time.
  If that's today, the time is included too: `2026-12-22T14-30`.
- The **job number** (six digits) is optional, one per file, and always comes right after the date.
- **Tags** follow in the order they were added. Tags are lowercase and use `_` instead of spaces.
- Tags and job numbers must be on the approved lists. Anything else is flagged as not approved.

## Install

Download the build for your system from the [Releases page](https://github.com/sparky-vision/filetagger-exe/releases)
(under **Assets**). Each is self-contained: nothing else needs installing.

| System | Download | Notes |
|---|---|---|
| Windows 10/11 | `FileTagger.exe` | Not code-signed yet: SmartScreen → **More info** → **Run anyway** |
| macOS (Apple Silicon / Intel) | `FileTagger-mac-arm64.zip` / `FileTagger-mac-x64.zip` | Not signed yet: right-click the app → **Open** the first time |
| Linux (x64) | `FileTagger` | Needs GTK 3 (on almost every desktop). `chmod +x FileTagger` |

Run it, open **Settings** and paste the two list addresses. To try it with the sample lists:
- Tags: `https://raw.githubusercontent.com/sparky-vision/filetagger-exe/main/samples/tags.csv`
- Job numbers: `https://raw.githubusercontent.com/sparky-vision/filetagger-exe/main/samples/jobs.csv`

Nothing needs admin rights. File-manager integration (right-click → **Edit tags…** in Explorer,
Finder and Dolphin) is coming. For now, add files with **Add files…**, by dragging them onto the
list, or by passing them on the command line: `FileTagger file1 file2 …`

## Use

Open FileTagger with the files you want to tag (see above).

- **Click tags** to change them. Each click moves a tag to the next step: *leave as is → add to all files → remove from all files*.
  `+ render` and `− draft` show pending changes, and `stage (2/5)` means 2 of the 5 files have it.
- **Or type** in the command line at the top:

  | Type | Does |
  |---|---|
  | `render` | add the tag (files that already have it are left alone) |
  | `-render` | remove the tag |
  | `900636` | set the job number |
  | `spring` then **Tab** | look up a show by name and fill in its job number |
  | `-@job` | remove the job number |
  | `@date` | add or update the date |
  | `-@date` | remove the date |

  **Tab** completes a word (press again to cycle through matches) · **Up/Down** recall
  earlier commands · **Esc** clears the line.
- The **Renamed** column previews every new name as you go. **Enter** previews, and **Enter** again
  commits. The line under the command box always says what Enter will do next.
- **Last operation** shows what was just done, and **Undo** puts the names back.
  Every rename is also logged to `%APPDATA%\FileTagger\rename-log.tsv`.

## The lists

Each list is a CSV file at a public `https://` address, so it can be kept in a spreadsheet and
saved or published as CSV. The first row names the columns; other columns are ignored, and blank
rows and rows starting with `#` are skipped. The tool keeps the last good downloaded copy, so it
still works offline.

**Tags list**: columns `tag` and, optionally, `category`. Tags appear grouped under their
category, in the order the categories first appear in the list; tags without one go under "Other".

```csv
tag,category
load_in,ops
render,graphics
client_approved,client status
```

**Job numbers list**: columns `job` and, optionally, `name` (the show name). The job box shows
both, and typing part of a show name in the command line and pressing **Tab** fills in its job number.

```csv
job,name
900636,Spring Gala
900641,"Smith, Jones & Co. Launch"
```

- **Tags:** lowercase `a–z`, `0–9` and `_` only, up to 40 characters, up to 200 tags.
- **Job numbers:** exactly six digits, e.g. `900636`.
- **Categories and show names** are only displayed, never put into file names: letters, digits,
  spaces and common punctuation, up to 30 characters (categories) or 80 (show names).

Entries that break these rules are ignored (the tool lists them in a tooltip). A category or show
name that breaks them is dropped, but its tag or job number is kept. See
[SECURITY.md](SECURITY.md) for why, and for exactly what FileTagger does and doesn't touch on a computer.

## Build

Needs the .NET 10 SDK. All platforms can be built from Windows, macOS or Linux:

```sh
./build.sh                 # tests, then dist/windows, dist/linux, dist/mac-arm64, dist/mac-x64
./build.sh linux           # just one platform
```

How the source is organised:

| Folder | What's in it |
|---|---|
| `src/FileTagger.Core` | The naming rules, command-line parser and list checks. No user interface; fully tested. |
| `src/FileTagger.App` | The window and dialogs, written once with [Eto.Forms](https://github.com/picoe/Eto), which uses each platform's own native controls. |
| `src/FileTagger.Windows`, `.Linux`, `.Mac` | Small launchers, one per platform. Windows adds touch-ups so every control is drawn by Windows itself. |
| `tests/` | Automated tests for `FileTagger.Core`. |

## License

FileTagger is free software, released under the [GNU General Public License v3.0 or later](LICENSE).
You may use, study, share and modify it under those terms. All of its source code is in this repository.

One [additional permission](LICENSE-EXCEPTION) (GPLv3 section 7) allows the Windows build to include
Microsoft's Windows API Code Pack, which the Eto.Forms window layer needs on Windows. It doesn't change
the license of FileTagger's own code.
