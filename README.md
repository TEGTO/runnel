<p align="center">
  <img src="assets/logo.svg" alt="" width="128" height="128">
</p>

<h1 align="center">Runnel</h1>

A small, fast Git client for Windows that looks like [Desktop Plus](https://github.com/desktop-plus/desktop-plus). One native exe that works through the Git you have installed: no account, no telemetry.

**Status:** early development. So far it keeps a list of your repositories, commits changes down to single lines, fetches, pulls, pushes and clones, works with branches, helps to resolve conflicts, shows and searches the history, also as a graph, rewrites it, and knows stashes, worktrees and co-authors. Changes are shown in one column or side by side, with syntax colours and pictures. The list of repositories says how each of them stands, all can be pulled at once, and the open one is fetched in the background. What it will do is in [docs/PRD.md](docs/PRD.md).

## Pictures of authors

Runnel shows a picture beside each author. To find it, it sends the email address of the author, but never a password, a token or a cookie:

- to the host of the repository. GitHub (`avatars.githubusercontent.com`) and GitLab, also your own, get the address as it is. They know it already if the commits were pushed there.
- to [Gravatar](https://gravatar.com) if the host has no picture. It gets only a SHA-256 hash of the address, from which an address can still be guessed.

What was found, and that there is nothing, is kept for 7 days in `%LOCALAPPDATA%\runnel\pictures`. **File > Options** limits this to the host of the repository, or turns it off: then there are only initials, and Runnel connects to nothing but your Git remotes.

## Build it yourself

You need Windows x64, the [.NET SDK 10](https://dotnet.microsoft.com/download) or later, Git for Windows, and Visual Studio or its [Build Tools](https://visualstudio.microsoft.com/downloads/) with **Desktop development with C++**.

```bash
./publish.sh --version 0.1.0  # tests, exe, performance budgets, installer
```

The installer is then `artifacts/releases/Runnel-win-Setup.exe`. The tests open windows, so leave mouse and keyboard alone while they run, or add `--skip-tests`.

## License

[MIT](LICENSE). Runnel is not affiliated with or endorsed by GitHub or Desktop Plus.