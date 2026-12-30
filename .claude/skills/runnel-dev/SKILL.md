---
name: runnel-dev
description: Runnel repo layout, architecture constraints, conventions, build/test/perf commands. Trigger when writing, reviewing, building or testing Runnel code.
---

# Runnel development

Native AOT + raw Win32 Git client that looks like Desktop Plus. Requirements, budgets and milestones: `docs/PRD.md`.

## Layout

```
src/Runnel/                       the app (single WinExe project, feature folders)
tests/Runnel.Tests/               unit tests
tests/Runnel.Integration.Tests/   windows, the exe, real Git
tests/Runnel.Perf.Tests/          BenchmarkDotNet benchmarks + footprint budget tests
tests/Shared/                     TempFolder, RunnelProcess, GitCommand, ReferenceRepository
tools/make-icons.ps1              assets/icon.ico from assets/logo.svg
tools/compare-clients.ps1         Runnel, SourceGit and Desktop Plus on the same repository
```

## Rules

- The bar is the plain Git command line. Measure before and after anything on a hot path; budgets are loosened only by the owner.
- Only Git writes to a repository. Never test on the user's repositories.
- The UI thread never waits for Git. `RepositoryWorker` reads in the background, posts `WM_APP` and the window collects.
- Start Git only through `GitRunner`. `System.Diagnostics.Process` costs about 25 ms more per command, see `ChildProcess`. Paths go after `--` with `--literal-pathspecs`; reads use `--no-optional-locks`.
- `MainWindow.Redraw` draws everything, `RedrawDiff` only the diff. Anything that changes more than the diff needs `Redraw`.
- Desktop Plus on an empty profile imports the user's old repositories and account. Start it only the way `compare-clients.ps1` does: a patched copy with `.config-migrated` in its own `--user-data-dir`.
- Where the PRD says nothing, Desktop Plus decides. Its exact colours and sizes are in `renderer.css` of an installed copy.
- `TitleBar` computes its layout from sizes alone, for drawing and hit-testing alike. The window has no Windows title bar: `HitTest` in `MainWindow.Frame.cs` tells Windows which part is which.
- `App/SingleInstance`: a second copy hands its folders to the first and exits. `RUNNEL_HOME` gives a copy its own settings, logs and instance; anything that starts the exe in a test or script must set it (`RunnelProcess.Start` does).
- `App/InstallerHooks`: Velopack starts the exe with `--veloapp-*`; without its library.
- Much of the shell comes from Pagelet (`../pagelet`, same owner). Look there before writing window, list, menu, edit box or tooltip code. Never copy from its `native/`: that is AGPL through MuPDF.
- `NativeAotVersion` in `Directory.Build.targets` pins the compiler and runtime that go into the exe. A push to `main` with `feat`, `fix` or `perf` commits publishes a release.
- No DI container, Generic Host or Microsoft.Extensions.Logging. Win32 through CsWin32 (`NativeMethods.txt`).
- Every analyzer recommendation is an error. Turning a rule off needs a reason in `.editorconfig`.
- Tests: NUnit 4 + Moq, `<Subject>Tests`, `Method_Condition_Result`, `Assert.EnterMultipleScope()`. Tests that open a window have the category `Window`; CI skips them.
- The test host is not DPI aware: Windows cuts test windows down to the scaled screen, so keep them near 1000 x 700.
- Comments explain *why*, never *what*.

## Commands

```bash
dotnet build Runnel.slnx                             # must be zero warnings
dotnet run --project src/Runnel
dotnet test tests/Runnel.Tests
dotnet test tests/Runnel.Integration.Tests          # window tests want the foreground: one run at a time
./coverage.sh                                        # fails below 80%

./publish.sh --version 0.1.0                         # tests, AOT publish, footprint budgets, installer in artifacts/releases
dotnet run -c Release --project tests/Runnel.Perf.Tests -- --filter '*'
powershell -File tools/compare-clients.ps1           # about 2 minutes, opens windows; look at artifacts/clients/pictures afterwards
```