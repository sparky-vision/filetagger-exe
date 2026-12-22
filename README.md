# FileTagger

A small Windows tool for adding and removing tags in file names, opened from File Explorer's
right-click menu. It's built for people who'd rather click than write regular expressions, and
it has a command line with Tab completion for people who'd rather type.

> **Status: early test build.** Expect rough edges, and please report what you find.

## Tag format

```
Venue walkthrough -- 2026-11-03 24-117 render final.mp4
└── original name ┘    └─ date ─┘ └job┘ └── tags ──┘
```

- ` -- ` (space, two hyphens, space) separates the name from its tags.
- The **date** is optional and comes first: `YYYY-MM-DD`, taken from the file's last-modified time.
  If that's today, the time is included too: `2026-12-22T14-30`.
- The **job number** is optional (one per file) and always comes right after the date.
- **Tags** follow in the order they were added. Tags are lowercase and use `_` instead of spaces.
- Tags and job numbers must be on the approved lists. Anything else is flagged as not approved.

## Install

1. Download `FileTagger.exe` from the [Releases page](https://github.com/sparky-vision/filetagger-exe/releases) (under **Assets**).
   It's a single file, and nothing else needs installing.
2. Put it somewhere permanent, e.g. `%LOCALAPPDATA%\Programs\FileTagger\`.
3. Run it. It isn't code-signed yet, so Windows SmartScreen may warn you:
   click **More info** → **Run anyway**.
4. In **Settings**, paste the two list addresses and click **Add to menu**.
   To try it with the sample lists:
   - Tags: `https://raw.githubusercontent.com/sparky-vision/filetagger-exe/main/samples/tags.txt`
   - Job numbers: `https://raw.githubusercontent.com/sparky-vision/filetagger-exe/main/samples/jobs.txt`

Nothing needs admin rights. To remove it, use Settings → **Remove from menu**, then delete the exe.

## Use

Select one or more files in Explorer, right-click, then **Show more options** → **Edit tags…**

- **Click tags** to change them. Each click moves a tag to the next step: *leave as is → add to all files → remove from all files*.
  `+ render` and `− draft` show pending changes, and `stage (2/5)` means 2 of the 5 files have it.
- **Or type** in the command line at the top:

  | Type | Does |
  |---|---|
  | `render` | add the tag (files that already have it are left alone) |
  | `-render` | remove the tag |
  | `24-117` | set the job number |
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

Each list is a plain text file at a public web address, with one entry per line. Blank lines and
lines starting with `#` are ignored. The tool keeps the last downloaded copy, so it still works offline.

## Build

Needs the .NET 10 SDK. It builds on Windows, Linux or macOS:

```sh
./build.sh          # runs the tests, then writes dist/FileTagger.exe
```

The naming rules live in `src/FileTagger.Core` and are covered by the tests in `tests/`.
The app (`src/FileTagger`) uses only native Windows controls.
