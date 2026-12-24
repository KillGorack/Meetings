# Meetings (C# / Avalonia)

Meeting agendas, protocols and actions, kept in one local SQLite file. A port of the Python/CustomTkinter
Meetings app (git tag `python-final`) to .NET 9 + Avalonia 12, in the Corporate Dystopia look
(`Design-Requirements/c#_Avalonia/Corporate-Dystopia`). Runs on Linux, Windows and macOS.

## Run
1. `cd ~/dev/csharp/Meetings`
2. `dotnet run -- --demo` opens sample data in a separate `demo.db`.
3. `dotnet run` opens your data.

Other options: `--db FILE`, `--theme light|dark`, `--page Topics|Protocol|Agenda|Settings`, `--open ID`,
`--selftest [DIR]` (database, demo data and PDFs; no window), `--snapshot DIR` (every page to PNG).

## Install or update
1. Close Meetings.
2. `~/dev/csharp/install.sh Meetings`

It installs to `~/.local/opt/meetings` with the `meetings` command and a menu entry, and builds the downloads
`~/dev/csharp/_binaries/meetings-<version>-linux-x86_64.tar.gz` and `...-win-x64.zip` (on Windows: unzip, run
`install.cmd`). `meetings --version` prints the installed version.

## Data
Same files as the Python app, so either app opens the same data:
- Linux: `~/.local/share/meetings/` (`meetings.db`, `demo.db`, `settings.json`)
- Windows: `%LOCALAPPDATA%\Meetings\`
- Topic files: `<db name>-files/TS-0003/pictures`, or the folder chosen in Settings.

## Differences from the Python app
- Launcher home screen with four tiles; the side nav replaces the left bar (no hide button).
- Topics list: the severity dot replaces the Severity column (name on hover); Project shows only for
  "All projects" and Status only for "All".
- No Ctrl +/- text size, no `--install-menu`.
- PDFs use QuestPDF (Community license: free for individuals and companies under 1M USD revenue) with its bundled Lato font.

## Layout
`Data/` Store (SQLite, same schema), Demo, Report grouping, Pdf, Settings · `Pages/` Topics, Detail, Report
(Protocol and Agenda), Settings · `Views/` field, dialogs, table columns · `Styles/` the Corporate Dystopia theme
as shipped, plus `App.axaml` for this app's additions · `Dev/` self-test and snapshot.
