<p align="center">
  <img src="assets/logo.svg" alt="" width="128" height="128">
</p>

<h1 align="center">Runnel</h1>

A small, fast Git client for Windows, heavily inspired by [Desktop Plus](https://github.com/desktop-plus/desktop-plus). No Electron: one native exe that uses only the Windows API and the Git you have installed. No account, no telemetry.

**Windows only:** Windows 10 (version 1903 or later) or Windows 11, 64-bit (x64).

**Not everything from Desktop Plus is here.** Version 1.0.0 has only the features its author uses every day. Others may be added later, or never: use Desktop Plus for those.

**Built heavily with AI.** Not every feature has been fully tested by a human.

| | What you get |
|---|---|
| **Repositories** | All of them in one list, with groups and pins, showing which have changes or commits to push and pull; pull them all at once |
| **Changes** | Commit whole files, blocks or single lines; see diffs in one column or side by side, with syntax colours; stash, amend and undo |
| **History** | A list, or a graph of all branches, with search; squash, reorder, cherry-pick, revert and reset |
| **Worktrees** | Create, open and delete them, and switch between them from the toolbar |
| **Conflicts** | Merge and rebase with a guide through each conflict; you can abort at any point, even after a restart |

![Changed files with ticks beside them, and the diff of a C# file with the changed lines marked](docs/images/changes.png)

![The history in dark mode as a graph of all branches, with the files and the diff of one commit](docs/images/history.png)

![The list of repositories in groups, with arrows for commits to push and pull](docs/images/repositories.png)

![A stopped merge, with the conflicted file and the buttons to continue or abort](docs/images/conflicts.png)

## Install

You need Windows 10 or 11 (x64) and [Git for Windows](https://git-scm.com/download/win). Download `Runnel-win-Setup.exe` from the [latest release](https://github.com/TEGTO/runnel/releases/latest) and run it. It installs for your user only and needs no administrator. It is not signed, so Windows may warn you first.

## Compared with other clients

| | Runnel | SourceGit 2026.26 | Desktop Plus 4.0.2 |
|---|---|---|---|
| Start until everything is shown | **0.33 s** | 1.19 s | 2.87 s |
| Private memory | **16 MB** | 149 MB | 360 MB |
| CPU when idle, per second | 0 ms | 23 ms | 0 ms |
| Processes | 1 | 1 | 4 |
| On disk | **4.8 MB** | 70 MB | 639 MB |

<sub>Medians of 5 launches on one machine with a generated repository (6,500 commits, 5,200 files, 60 of them changed), measured by `tools/compare-clients.ps1`. An illustration, not a proper benchmark.</sub>

## Build it yourself

You need Windows x64, the [.NET SDK 10](https://dotnet.microsoft.com/download) or later, Git for Windows, and Visual Studio or its [Build Tools](https://visualstudio.microsoft.com/downloads/) with **Desktop development with C++**.

```bash
./publish.sh --version 0.1.0  # tests, exe, performance budgets, installer
```

The installer is then `artifacts/releases/Runnel-win-Setup.exe`. The tests open windows, so leave mouse and keyboard alone while they run, or add `--skip-tests`.

## License

[MIT](LICENSE). Runnel is not affiliated with or endorsed by GitHub or Desktop Plus.