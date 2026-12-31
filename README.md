<p align="center">
  <img src="assets/logo.svg" alt="" width="128" height="128">
</p>

<h1 align="center">Runnel</h1>

A small, fast Git client for Windows that looks like [Desktop Plus](https://github.com/desktop-plus/desktop-plus). One native exe that works through the Git you have installed: no account, no telemetry.

## What it does

- **Repositories:** a list with groups and pins that says how each one stands; pull all of them at once; they are fetched in the background.
- **Changes:** commit files, blocks or single lines; discard with the Recycle Bin behind it; amend, undo, co-authors.
- **Diffs:** in one column or side by side, with changed words, syntax colours, search and pictures.
- **History:** as a list or a graph of all branches, with a search through all of it.
- **Rewriting:** squash, reorder, cherry-pick, revert and reset, each with an Undo.
- **Branches:** switch with your changes, merge, rebase, several named stashes for each branch, tags, worktrees.
- **Remotes:** fetch, pull, push, clone, forced pushes that don't overwrite the work of others, and links to pull and merge requests.
- **Conflicts:** a guide through them that can always go back, also after a restart.
- Everything works with the keyboard, in a dark and a light theme.

What differs from Desktop Plus is in [docs/parity.md](docs/parity.md), and what Runnel is meant to be in [docs/PRD.md](docs/PRD.md).

## Install

You need Windows 10 or 11 (x64) and [Git for Windows](https://git-scm.com/download/win). Download `Runnel-win-Setup.exe` from the [latest release](https://github.com/TEGTO/runnel/releases/latest) and run it. It installs for your user only and needs no administrator. It is not signed, so Windows may warn you first.

Runnel looks for new versions on GitHub, downloads them in the background and installs them when you close it. This can be turned off in the options under Updates; then run a newer Setup.exe over it. Uninstalling keeps your settings in `%APPDATA%\runnel`.

## Compared

The same repository (6,500 commits, 5,200 files, 60 of them changed) opened in each client, medians of 5 runs with `tools/compare-clients.ps1` on one computer:

| | Runnel | SourceGit 2026.26 | Desktop Plus 4.0.2 |
|---|---|---|---|
| Start until everything is shown | **0.10 s** | 0.64 s | 1.73 s |
| Private memory | **14 MB** | 148 MB | 369 MB |
| CPU when idle, per second | **0 ms** | 47 ms | 16 ms |
| Processes | 1 | 1 | 4 |
| On disk | **4.5 MB** | 70 MB | 639 MB |

`git status` alone took 34 ms. SourceGit opens on the history, which is more to load than a list of changes.

Where the others are ahead:

- Both run on macOS and Linux, too. Runnel is for Windows only.
- Desktop Plus signs in to GitHub, GitLab, Bitbucket and others, lists your repositories there and shows the state of pull requests and their checks. Runnel has no accounts.
- Desktop Plus compares branches. Runnel does not.
- SourceGit manages submodules, Git LFS and several remotes, and shows blame and the history of a file. Runnel does not.

## Pictures of authors

Runnel shows a picture beside each author. To find it, it sends the email address of the author, but never a password, a token or a cookie:

- to the host of the repository. GitHub (`avatars.githubusercontent.com`) and GitLab, also your own, get the address as it is. They know it already if the commits were pushed there.
- to [Gravatar](https://gravatar.com) if the host has no picture. It gets only a SHA-256 hash of the address, from which an address can still be guessed.

What was found, and that there is nothing, is kept for 7 days in `%LOCALAPPDATA%\runnel-data\pictures`. **File > Options** limits this to the host of the repository, or turns it off: then there are only initials, and Runnel connects to nothing but your Git remotes.

## Build it yourself

You need Windows x64, the [.NET SDK 10](https://dotnet.microsoft.com/download) or later, Git for Windows, and Visual Studio or its [Build Tools](https://visualstudio.microsoft.com/downloads/) with **Desktop development with C++**.

```bash
./publish.sh --version 0.1.0  # tests, exe, performance budgets, installer
```

The installer is then `artifacts/releases/Runnel-win-Setup.exe`. The tests open windows, so leave mouse and keyboard alone while they run, or add `--skip-tests`.

## License

[MIT](LICENSE). Runnel is not affiliated with or endorsed by GitHub or Desktop Plus.