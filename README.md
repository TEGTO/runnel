<p align="center">
  <img src="assets/logo.svg" alt="" width="128" height="128">
</p>

<h1 align="center">Runnel</h1>

A small, fast Git client for Windows that looks like [Desktop Plus](https://github.com/desktop-plus/desktop-plus). One native exe that works through the Git you have installed: no account, no telemetry.

**Status:** early development. So far it keeps a list of your repositories, commits changes down to single lines, fetches, pulls, pushes and clones, works with branches, helps to resolve conflicts, shows and searches the history, also as a graph, rewrites it, and knows stashes and worktrees. Side-by-side diffs and syntax colours come next. What it will do is in [docs/PRD.md](docs/PRD.md).

## Build it yourself

You need Windows x64, the [.NET SDK 10](https://dotnet.microsoft.com/download) or later, Git for Windows, and Visual Studio or its [Build Tools](https://visualstudio.microsoft.com/downloads/) with **Desktop development with C++**.

```bash
./publish.sh --version 0.1.0  # tests, exe, performance budgets, installer
```

The installer is then `artifacts/releases/Runnel-win-Setup.exe`. The tests open windows, so leave mouse and keyboard alone while they run, or add `--skip-tests`.

## License

[MIT](LICENSE). Runnel is not affiliated with or endorsed by GitHub or Desktop Plus.