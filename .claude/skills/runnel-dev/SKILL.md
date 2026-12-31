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
tools/desktop-plus.ps1            runs a separate copy of Desktop Plus and drives it
tools/runnel-window.ps1           drives Runnel and takes pictures of it
.claude/agents/parity-reviewer.md compares the two; its results are in docs/parity.md
```

## Rules

- The bar is the plain Git command line. Measure before and after anything on a hot path; budgets are not loosened to make a change pass.
- Only Git writes to a repository. Never test on the user's repositories.
- The UI thread never waits for Git. `RepositoryWorker` reads in the background, posts `WM_APP` and the window collects.
- Start Git only through `GitRunner`. `System.Diagnostics.Process` costs about 25 ms more per command, see `ChildProcess`. Paths go after `--` with `--literal-pathspecs`; reads use `--no-optional-locks`.
- `MainWindow.Redraw` draws everything, `RedrawDiff` only the diff. Anything that changes more than the diff needs `Redraw`.
- Desktop Plus on an empty profile imports the user's old repositories and account. Start it only through `tools/desktop-plus.ps1`: a patched copy with `.config-migrated` in its own `--user-data-dir`.
- Drawing is immediate: views draw on `Canvas` in units of 96 dpi (`Scaled`) and register what can be clicked (`Area`) in the same pass; the last frame's areas get the mouse. Shapes and icons go straight into the pixels, text through GDI, and `Canvas` flushes between the two.
- One `Popup` at a time (menu, repository list, `Dialog`) gets all input. Dialogs are described by `DialogField`s, not drawn one by one. Text is typed into a Windows edit box (`InlineEdit`).
- Everything that changes a repository goes through `MainWindow.Write` and `RepositoryWriter`: one at a time, in the background, with the errors that need an answer as exceptions of their own (`LockedException`, `HookException` …). Reads stay in `RepositoryReader`.
- Branches: `BranchReader` (one process, the rest from `GitFiles`), `BranchWriter` through `MainWindow.ChangeBranches`. Conflicts are an `Outcome`, not an exception.
- Everything that talks to a remote is in `RemoteClient` and runs through `MainWindow.StartSync`: beside commits, one per repository, can be cancelled. It must not touch files or the index; pull is a fetch followed by `git pull .`.
- Git and SSH ask through Runnel itself (`App/Questions`): they start the exe with the question, which goes through a pipe to the window. Nothing is stored or logged.
- The history: `HistoryReader` streams `git log` in parts; `CommitGraph` works out the lanes one commit after another; `HistoryView` is the counterpart of `ChangesView`. It is read again only when `BranchList.Fingerprint` or HEAD is another one.
- People: `Avatars` draws them through `Canvas.Pictures`; `Pictures` has what is in memory, `PictureFinder` asks the hosts and keeps files. No lookup before the host of the open repository is known. In tests nothing is looked up: `WindowServices.FindPicture` is null, and `RunnelProcess` turns it off. Never send a real address while testing.
- Window tests run without the manifest, so with the old edit box of Windows. How a text field scrolls can only be seen in `Runnel.exe`: check it with a picture.
- HTTP goes through `Native/Web` (WinHTTP); `HttpClient` would add several MB.
- Reads of which only the last one counts go through `Latest`: diffs, histories, the files of a commit.
- A diff arrives in two parts: `DiffRead` with the text, then `ContentsRead` with both versions of the file, for colours, for unchanged lines and as pictures. The first must never wait for the second.
- `DiffView` counts three things: lines of the `FileDiff` (what `LineChoice` and `Patch` know), rows with one or two of them (`DiffRows`), and visual rows, of which a wrapped line has several. All visual rows have the same height.
- `Syntax/Scanner` reads code in one pass and only knows what is worth a colour; a language is a line in `Languages`. Every new rule needs to stay linear: `Read_DeepOrLongCode_EndsSoon`.
- What a diff can do is tested in `DiffViewTests` on a frame without a window. Never copy in a test: the clipboard is the user's.
- What has stopped halfway is `MainWindow.Stopped`. While it is set, branches can't be changed, and committing opens the window with the conflicts.
- The line below the toolbar is `MainWindow.Notice`; `Tell` shows news for 5 seconds.
- Texts with names in bold: `RichText`, with `*` around the name.
- Which files and lines are ticked is in `FileChoices` and `LineChoice`; `Patch` turns lines into what Git applies.
- Text fields are windows of their own on top of the frame. While a popup is open, and in the first frame after it, `InlineEdit.Show` draws their text instead.
- Menus and all shortcuts are in `MainWindow.Commands.cs`. An item without an action is shown disabled: that is how features of later milestones appear.
- The list of repositories is `repositories.json` beside the settings. Whatever is needed of a repository that isn't open is read from its files (`RepositoryFiles`), without starting Git.
- Look at every change to the UI in a picture, in both themes; tests alone missed an empty window.
- Where the PRD says nothing, Desktop Plus decides. Its exact colours and sizes are in `renderer.css` of an installed copy.
- `Native/ContextMenu` is a menu of Windows whose rows Runnel draws, through `MainWindow.AskMenu`. Windows then knows no first letters, so `WM_MENUCHAR` answers them.
- Tab: text fields first, then every `Canvas.FocusStop` in the order it is drawn. One with keys of its own (`FocusStop(Func<int, bool>)`, the diff) gets all but Tab and Escape. In a `ListPopup` the filter keeps the keyboard and only the ring moves.
- What Git doesn't know about a stopped operation (where it came from, what is in the stash) is `Halfway`, saved in `repositories.json`, so that Abort works after a restart.
- Logs and pictures of authors are in `%LOCALAPPDATA%\runnel-data`, not in the folder of the installer, which every update empties.
- `TitleBar` computes its layout from sizes alone, for drawing and hit-testing alike. The window has no Windows title bar: `HitTest` in `MainWindow.Frame.cs` tells Windows which part is which.
- `App/SingleInstance`: a second copy hands its folders to the first and exits. `RUNNEL_HOME` gives a copy its own settings, logs and instance; anything that starts the exe in a test or script must set it (`RunnelProcess.Start` does).
- `MainWindow.Fetching`: `PlanFetch` decides when the open repository is fetched next. A quiet fetch is in `_quiet`; whatever else works with the remote waits for it. Tests that open a repository set `FetchMinutes = 0`, unless they are about it.
- `Git/RemoteClient` without a report is quiet: it fails instead of asking for a password. Anything that nobody clicked must use it that way.
- `Window/PageTabs` gives a `Dialog` several pages; `Dialog.Fields` are those of the open page. The options write the global configuration of Git, so set `GIT_CONFIG_GLOBAL` before saving them in a test or script.
- `App/InstallerHooks`: Velopack starts the exe with `--veloapp-*`; without its library.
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
dotnet test tests/Runnel.Integration.Tests          # window tests one run at a time: activating another window resets the keys they hold down
./coverage.sh                                        # fails below 80%

./publish.sh --version 0.1.0                         # tests, AOT publish, footprint budgets, installer in artifacts/releases
dotnet run -c Release --project tests/Runnel.Perf.Tests -- --filter '*'
powershell -File tools/compare-clients.ps1           # about 2 minutes, opens windows; look at artifacts/clients/pictures afterwards
```