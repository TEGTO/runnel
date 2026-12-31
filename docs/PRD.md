# Runnel — Product Requirements

Last updated: 2026-12-31

## 1. Overview

Runnel is a small, fast Git client for Windows. It looks and behaves like Desktop Plus (a fork of GitHub Desktop), but is one native exe with only the features that get used.

- Platform: Windows 10 1903+ / Windows 11, x64.
- Works through the Git that is installed. Hooks, LFS, credentials and configuration behave as in the terminal.
- No accounts or telemetry. The only network traffic is Git's own, that for pictures of authors (FR-A2) and that for updates (FR-U1); the last two can be turned off.
- Licence: MIT.

## 2. Goals and non-goals

### Goals (measurable)

The bar is the plain Git command line: Runnel should feel as fast as typing the command. Budgets are loosened only with numbers that justify it; M1 met them all (section 12). A release that misses one fails.

The reference repository is generated: 6,500 commits, 5,200 files, 100 branches.

| # | Goal | Budget |
|---|---|---|
| G1 | Launch → window drawn | < 100 ms |
| G2 | Launch → changed files visible | time of `git status` + 100 ms |
| G3 | Runnel's own time on top of the same Git command (status, log, diff), to the first rows | < 5 ms |
| G4 | Switching repository → its last known state visible | < 50 ms |
| G5 | Click or key → next frame, also while Git runs | < 16 ms |
| G6 | Scrolling history and diffs, 95% of frames | < 16 ms |
| G7 | Private memory with the reference repository | < 30 MB; Git's own processes are reported beside it |
| G8 | Idle CPU | ~0% (≤ 50 ms per 10 s) |
| G9 | Exe | < 10 MB |
| G10 | No operation loses work without saying so first | §4.13 |

Runnel must beat SourceGit and Desktop Plus on launch, memory and size. Results go in the README, including the ones Runnel loses.

### Non-goals (v1)

Merge request and pipeline status, sign-in to hosting services, a built-in merge editor, tabs, several windows, submodule management, SVG preview, commit message generation, spell checking, other platforms, localization (English only).

## 3. Technical constraints

- C# on .NET 10 with **Native AOT**. Raw Win32 through **CsWin32**, drawing with GDI. No WinForms, WPF or web view.
- No DI container, Generic Host or Microsoft.Extensions.Logging. Plain classes in feature folders, wired in `Program.cs`.
- Settings are JSON mapped by hand.
- **Git is a separate process**, never linked. Starting it is a large part of what a command costs on Windows, so:
  - as few processes as possible, one combined call where Git allows it;
  - one long-lived `git cat-file --batch` per open repository;
  - `.git/HEAD` is read directly for the repository list.
- If M1 shows that process start alone breaks a budget, Runnel may read refs, the index or the commit-graph itself for that one path. **Only Git ever writes to a repository.**
- One worker per open repository. Operations that change it run one after another; reads run beside each other and are cancelled when no longer needed. Fetch and push run beside both, because they touch neither files nor index. The UI thread never waits for either.
- Output is read as a stream: first rows appear while Git is still running.
- Arguments are passed as a list, never as a shell command. Branch names, paths and URLs can't be taken for options.
- Per-Monitor-V2 DPI awareness.

## 4. Functional requirements

### 4.1 Repositories

- FR-R1: The dropdown at the left of the toolbar lists all repositories, with a filter. Enter opens the first match.
- FR-R2: Add a local repository, by dialog, by dropping a folder on the window, or on the command line (`Runnel.exe <folder>`).
- FR-R3: **Add all repositories in a folder** searches a folder and its subfolders and lists what it found to choose from.
- FR-R4: Clone by URL, with progress and Cancel. A cancelled clone removes only the folder it created itself.
- FR-R5: Create a new repository.
- FR-R6: Repositories can be pinned and put into named groups. Without a group they stand under their owner on GitHub, or under "Other", as in Desktop Plus. "Recent" is above them when there are more than seven, with as many as wanted (§4.14). The list is as wide as the sidebar, and dragging its edge makes both wider.
- FR-R7: Each row shows the branch, whether files have changed (or how many) and whether there is something to pull or push; the tooltip has the numbers. This is read when the list opens, a few repositories at a time, from what is on disk, so "behind" is as old as the last fetch (FR-N5).
- FR-R8: **Pull all** fetches every repository and fast-forwards those without local changes or commits of their own. A summary lists what was pulled, skipped and why.
- FR-R9: Remove from the list, with the option to move the folder to the Recycle Bin. A repository that is no longer there offers Locate and Remove.
- FR-R10: Runnel starts with the repository that was open last. A second start hands its folder to the running window.

### 4.2 Worktrees

- FR-W1: When a repository has more than one worktree, the toolbar shows a worktree dropdown; it opens any of them. By default it is always there; an option leaves it out for repositories with only one.
- FR-W2: Create a worktree for a new or existing branch, choosing the folder.
- FR-W3: Remove a worktree. With changes in it, Runnel lists them and always asks first.
- FR-W4: A branch that is checked out in another worktree says so, and choosing it opens that worktree.

### 4.3 Changes

- FR-C1: The list of changed files with their state (new, modified, deleted, renamed, conflicted) and a tick for each. A tick in the header takes all or none.
- FR-C2: List or **folder tree**. A folder can be ticked, unticked or discarded as a whole.
- FR-C3: Filter by name.
- FR-C4: Refreshed when the window gets the focus and after Runnel's own operations.
- FR-C5: **Single lines**: clicking or dragging over line numbers in the diff includes or excludes lines; the bar beside them does so for a block.
- FR-C6: Discard files, blocks or lines. Whole files go to the Recycle Bin; what can't go there asks first (FR-O4).
- FR-C7: Context menu: discard, ignore the file, folder or extension, copy the path, show in Explorer, open in the editor or with the default program.

### 4.4 Commit

- FR-M1: Summary and description below the list; Ctrl+Enter commits. The button names the branch and the number of files.
- FR-M2: The ticks decide what is committed. As in Desktop Plus, the index is rebuilt from them, so what was staged in a terminal does not matter.
- FR-M3: Amend the last commit, also only its message. Amending a pushed commit warns first. As in Desktop Plus it is chosen from the menu of the last commit in the history, so it comes with M5.
- FR-M4: The summary shows a hint beyond 72 characters.
- FR-M5: Commit hooks run. When one fails, its output is shown with **Commit without hooks** and Cancel; the message and ticks stay.
- FR-M6: Undo beside the last commit while it is not pushed. Its changes and message come back.
- FR-M7: A message that was typed but not committed is kept per repository, also after a restart.
- FR-M8: Without `user.name` or `user.email`, Runnel asks for them before the first commit.

### 4.5 Diff

- FR-D1: **Unified** or **side by side**, remembered.
- FR-D2: Changed words within a line are marked more strongly.
- FR-D3: **Syntax colours** for C#, TypeScript, JavaScript, TSX, JSON, SQL, XML (also project files), HTML, YAML, Terraform, Markdown, PowerShell, shell, Python, CSS, SCSS and TOML. The text appears first and gets its colours after.
- FR-D4: Unchanged lines between blocks can be shown step by step or all at once.
- FR-D5: Hide whitespace changes; wrap long lines.
- FR-D6: **Images** (PNG, JPEG, GIF, BMP, ICO): old and new beside each other with size and dimensions.
- FR-D7: A binary file shows its old and new size. A very large diff asks before showing.
- FR-D8: Select and copy text; Ctrl+F searches in the diff.
- FR-D9: Changes of line endings or of the file mode alone are named in words. LFS files show their size, not the pointer.

### 4.6 History

- FR-H1: Commits of the current branch with title, author, time, tags, and a mark on those not pushed. Loaded while scrolling. The mouse over picture, name or time shows who it was, with address and date.
- FR-H2: **Graph**: lines of branches and merges beside the commits, for the current or all branches.
- FR-H3: **Search** by title, message, tag, hash or author, in all of the history and not only in what is loaded.
- FR-H4: A selected commit shows its message, author, hash, files and their diffs. Several selected commits show their combined diff.
- FR-H5: Context menu: the operations of §4.7, create branch, create or delete tag, copy hash, open on the host.

### 4.7 Rewriting history

- FR-E1: **Undo** the last commit, **revert** any commit, **reset** to a commit.
- FR-E2: **Cherry-pick** one or more commits to another branch, by menu or by dragging them onto it.
- FR-E3: **Squash** and **reorder** by dragging in the list, or by menu. As in Desktop Plus a card of the commit goes with the mouse and says what letting go does.
- FR-E4: Rewriting pushed commits warns that a force push will be needed.
- FR-E5: After a cherry-pick, revert, reset, squash or reorder a notice offers **Undo**, which returns the branch to where it was, as long as nothing else changed it.

### 4.8 Branches

- FR-B1: The dropdown lists the default branch, recent branches and others, with a filter, and sorted by last change or name. Branches that exist only here have a mark. Remote branches are listed from the remote in use only, so a second one, such as the `glab-head` that GitLab's command line tool adds, does not show every branch twice.
- FR-B2: Create from the current branch, the default branch or a commit. Names with spaces are corrected while typing.
- FR-B3: Switching with changes asks whether to leave them in a stash or take them along.
- FR-B4: Rename and delete, also on the remote if asked to. Deleting a branch with commits found nowhere else says so first.
- FR-B5: **Merge** into the current branch and **rebase** the current branch; before starting, the number of commits is shown.
- FR-B6: **Update from the default branch**, by merge or rebase.

### 4.9 Stashes

- FR-S1: Stash all changes or the ticked files, at once and without a question. A name can be given afterwards.
- FR-S2: The stashes of the current branch are listed below the changes, as in Desktop Plus. Those of other branches show up there. Selecting one shows its files and diffs.
- FR-S3: Apply (keeps the stash), pop, rename, drop. Drop asks first (FR-O4).
- FR-S4: Stashes made in Desktop Plus or a terminal are shown as well.

### 4.10 Tags

- FR-T1: Create a tag on a commit, with an optional message. Delete it, also on the remote if asked to.
- FR-T2: Tags that were made in Runnel go with the next push, and are counted in its button until then. Which other tags the remote has is not known without asking it.

### 4.11 Remote

- FR-N1: One toolbar button that does what is next: publish the branch, fetch, pull or push, with the ahead/behind numbers and the time of the last fetch. Its arrow offers the others.
- FR-N2: Progress is shown in the button, whose icon turns. Cloning and Pull all can be cancelled.
- FR-N3: Pull follows the user's Git configuration. If nothing is configured and the branches have diverged, it merges.
- FR-N4: **Force push** only as `--force-with-lease`, offered after a rewrite, and asks first (FR-O4).
- FR-N5: **Background fetch** as in GitHub Desktop: on opening a repository, then every hour. Other repositories follow one after another every 15 minutes, so that the list knows which have something to pull. 5 minutes is the shortest interval; it can be switched off. A failure is only noted beside the button.
- FR-N6: Signing in is left to Git's credential helper or SSH agent. When Git asks for something itself, Runnel shows a small window and passes the answer on. Runnel stores no passwords.
- FR-N7: **Create or view the merge request / pull request** in the browser, for GitLab and GitHub, also self-hosted. Only `http` and `https` addresses open.

### 4.12 Conflicts

- FR-X1: When a merge, rebase, pull, cherry-pick or stash stops with conflicts, a window lists the files. For each: use ours, use theirs, or open in the editor. Both sides are named by branch.
- FR-X2: A file counts as resolved when no conflict markers are left. Continue is available when all are.
- FR-X3: Abort returns to the state before.
- FR-X4: An operation left unfinished, also by a terminal, is found when the repository opens.

### 4.13 Safety

- FR-Y1: These ask first and say what would be lost: discarding what can't go to the Recycle Bin, reset that drops changes, force push, dropping a stash, deleting a branch with unique commits, removing a worktree with changes.
- FR-Y2: The commit a branch pointed to is written to the log before every rewrite, so it can be found again.
- FR-Y3: Renaming a stash stores the new entry before the old one is dropped.
- FR-Y4: When another program holds `index.lock`, Runnel says so and offers to try again. It never deletes the lock.
- FR-Y5: Closing the window while an operation changes the repository asks first.

### 4.14 Options

| Setting | Default |
|---|---|
| Theme (Windows / dark / light) | Windows |
| Editor (found in the registry / default program / own path) | first one found |
| Shell (PowerShell / Command Prompt / Git Bash / Windows Terminal) | PowerShell |
| Background fetch (off / 5 min to 1 day) | 1 hour |
| Diff: side by side, hide whitespace, wrap lines | off, off, on |
| Changes as a folder tree | off |
| Update from the default branch by (merge / rebase) | merge |
| Sort branches by (last changed / name) | last changed |
| Pictures of authors (host and Gravatar / only the host / only initials) | host and Gravatar |
| Name and email for commits | from Git's configuration |
| Worktree button always there | on |
| Repository list: recent repositories (0 to 50) | 3 |
| Repository list: name of the branch (always / never / when it is not the default one) | always |
| Repository list: number of changed files instead of a dot | off |
| Confirmations, each on its own (FR-O4) | all on |
| Changes when switching branches (ask / bring / stash and leave) | ask |
| Warning for long summaries | on |
| New versions are installed automatically | on |

- FR-O1: Editors are found as in Desktop Plus, through the installed programs in the registry: Zed, Visual Studio Code, Cursor, JetBrains Rider and others. Visual Studio is found too.
- FR-O2: The editor can be set per repository.
- FR-O3: Settings live in `%APPDATA%\runnel`. A corrupt file falls back to the defaults and logs a warning. Writes go to a temporary file that is then swapped in.
- FR-O4: These confirmations can be switched off in the options, and all but the first also in the question itself: removing a repository, discarding changes, discarding them for good, discarding a stash, force pushing, removing a worktree, committing changes hidden by the filter. Discarding everything at once and removing a worktree with changes in it always ask.

### 4.15 People

- FR-A1: Authors have a circle with a picture, or with their initials on a colour made from their name. Initials are there at once; pictures replace them in the background.
- FR-A2: Pictures are looked up by email without signing in: first where the repository is hosted (GitHub, GitLab, also self-hosted), then at Gravatar. No password or token is ever sent. Those found, and that there is none, are kept on disk for some days.
- FR-A3: A setting: all sources, only the host of the repository, or only initials. The README says what is sent and where.
- FR-A4: Co-authors can be added in a field below the commit message, which its button opens and which stays; they are suggested from the authors in the history, and any other name can be typed. A single word is taken for an account on GitHub when the repository is there; otherwise a name without an address stays without one. They become `Co-Authored-By` lines. The history shows them with their commit.

### 4.16 Updates

- FR-U1: An installed copy looks for a newer version in the releases on GitHub, 10 s after the start and every 4 hours. It sends nothing but the request, and nothing at all when the option is off.
- FR-U2: A newer version is downloaded in the background and compared with the checksum in the release. A damaged one is thrown away.
- FR-U3: A notice says that it is there and offers to restart. Otherwise it is installed when the window is closed. A running operation of Git is never interrupted for it (FR-Y5).
- FR-U4: When GitHub can't be reached, only the log says so.

## 5. UI

The look is that of Desktop Plus. Where this document says nothing, Desktop Plus decides.

- **Title bar** 28 px, dark in both themes, with the menus File, Edit, View, Repository, Branch, Help.
- **Toolbar** 50 px: repository, worktree, branch, fetch/pull/push.
- **Left side**, its width can be changed: tabs Changes and History (29 px), filter, list, and the commit fields at the bottom.
- **Right side**: the diff; in History the commit's details and files above it.
- Text 12 px Segoe UI, code Consolas, spacing 10 px, buttons 25 px.
- Never smaller than 960 x 660.
- Dark: background `#24292E`, toolbar `#1D2125`, text `#F6F8FA`, accent `#0366D6`. Light: background white, toolbar and text `#24292E`.
- Icons are drawn by Runnel. GitHub's logo is not used.
- Notices are one line below the toolbar. Dialogs are only for input and for questions that could lose work.
- Dialogs grow into their place in 0.25 s and shrink away in 0.1 s, unless animations are off in Windows. Everything else changes at once.
- A dialog about something in the list of repositories or branches leaves the list open below it. Creating, merging, rebasing and opening close it.
- Names of branches and tags, and paths, have a background of their own within a sentence.
- Everything can be reached with the keyboard.

## 6. Keyboard map

As in Desktop Plus.

| Key | Action |
|---|---|
| Ctrl+N / Ctrl+O / Ctrl+Shift+O | New / add local / clone repository |
| Ctrl+comma / Ctrl+Shift+comma | Options / repository options |
| Ctrl+1 / Ctrl+2 | Changes / History |
| Ctrl+T / Ctrl+B / Ctrl+Alt+W | Repository / branch / worktree list |
| Ctrl+G | Go to the commit summary |
| Ctrl+Enter | Commit |
| Ctrl+F / Ctrl+L | Find in the diff / filter changes, or search commits in the history |
| Ctrl+H | Show or hide stashes |
| Ctrl+P / Ctrl+Shift+P / Ctrl+Shift+T | Push / pull / fetch |
| Ctrl+Shift+N / Ctrl+Shift+R / Ctrl+Shift+D | New / rename / delete branch |
| Ctrl+Shift+U | Update from the default branch |
| Ctrl+Shift+M / Ctrl+Shift+E | Merge into / rebase the current branch |
| Ctrl+Shift+S | Stash all changes |
| Ctrl+Shift+Backspace | Discard all changes |
| Ctrl+R | Create or view merge request / pull request |
| Ctrl+Shift+G / Ctrl+Alt+B | Repository / branch on the host |
| Ctrl+Shift+W | New worktree |
| Ctrl+` / Ctrl+Shift+F / Ctrl+Shift+A | Open in shell / Explorer / editor |
| Ctrl+Backspace | Remove the repository from the list |
| F11 | Full screen |

## 7. Non-functional requirements

- NFR-1 Idle: no polling. The only timer is the one for the background fetch.
- NFR-2 Memory: lists keep only what is needed for the rows on screen. The drawing buffer is given back while the window is minimized.
- NFR-3 Untrusted content: file names, messages and remote addresses come from others. Control characters are shown, not interpreted, and sizes are checked before allocating.
- NFR-4 No admin rights to install or run.
- NFR-5 Logs: `%LOCALAPPDATA%\runnel-data\logs`, newest 10 launches, Warning and above in release builds, plus FR-Y2. No passwords, and no addresses that contain them.

## 8. Edge cases

| Case | Expected behaviour |
|---|---|
| Git missing or too old | Said in the window, with a link to the download. Oldest supported version: 2.38, for merge-tree --write-tree and rebase --update-refs; tested with 2.43 |
| Repository owned by another user (`safe.directory`) | Git's reason, and an offer to trust this folder |
| Empty repository, no commits yet | First commit works; History says there is nothing yet |
| Detached HEAD | The toolbar shows the hash; committing suggests a branch |
| Unrelated or shallow history | The graph ends where the history does |
| Names with spaces, Unicode, quotes, a leading dash or 260+ characters | Work everywhere |
| Names that differ only in case | Both shown; switching warns when Windows can't hold both |
| Tens of thousands of changed files | The list stays usable |
| File locked by another program | The operation says which file and leaves the rest as it was |
| No network, or the host does not answer | The window stays usable; the operation can be cancelled |
| Push rejected because the remote has new commits | Offers to fetch |
| Branch deleted on the remote | Shown as such; offers to publish again |
| Bare repository | Said when adding it |
| Submodules | A changed one is shown as one line and can be committed |

## 9. Quality and tests

- **Every warning is an error**: .NET analyzers, SonarAnalyzer.CSharp, code style and nullable checks. A disabled rule needs a reason in `.editorconfig`.
- NUnit 4 + Moq. `coverage.sh` requires **80%** line and branch coverage.

| Suite | Covers |
|---|---|
| Unit | Parsers for Git's output, patches for single lines, graph lanes, highlighter, layout, settings |
| Integration | Real Git on temporary repositories with local remotes and their own configuration, never the user's; windows; every operation including abort and failure |
| Perf | G1–G9 against the published exe, micro-benchmarks |

**Comparison** (`tools/compare-clients.ps1`, M1): the same repository in Runnel, Git on the command line, SourceGit and Desktop Plus. Repeated runs, medians, child processes counted, versions and machine stated.

**Parity review** (from M2, at the end of every milestone): a separate review agent, `.claude/agents/parity-reviewer.md`, that did not write the code.

- It opens the same generated repository in Desktop Plus and Runnel, in the same window size and theme, and does the same steps in both.
- It compares screenshots, the state Git reports afterwards, and the source of Desktop Plus: spacing, colours, hover, selection, disabled and empty states, menus, tooltips, shortcuts, wording, confirmations, focus, long names, 100–200% scaling and errors.
- Results are kept in `docs/parity.md`; each feature is the same, different on purpose, or a defect. It reports only; fixes are checked again in the next run.
- It never touches the user's repositories or the user's Desktop Plus profile.

## 10. Packaging

- Velopack as installer: per user, no admin, Start menu shortcut. Uninstalling leaves the settings.
- `./publish.sh --version X.Y.Z` tests, builds and packs. Releases come from GitHub Actions on push to `main`.
- Update = by itself (§4.16), or run a newer Setup.exe. Velopack's Update.exe replaces the files; its library is not in the exe, because it would double its size.
- The release carries the MIT text and the notices of Desktop Plus and .NET.

## 11. Milestones

| M | Scope | Done when |
|---|---|---|
| M0 | Repo, build, empty window, this PRD | PRD reviewed |
| M1 | Running Git, changed files and unified diff, read only; comparison | Budgets measured against Git, SourceGit and Desktop Plus |
| M2 | Look of Desktop Plus, repository list, themes, menus, parity agent | §4.1 except FR-R4, R7, R8 |
| M3 | Commit, undo, single lines, discard, folder tree | §4.3, §4.4 except FR-M3 |
| M4 | Fetch, pull, push, clone, signing in, branches, merge, rebase onto a branch, force push, conflicts, merge request link | §4.8, §4.11, §4.12; Runnel usable every day |
| M5 | History, graph, search, tags | §4.6, §4.10; G6 passes |
| M6 | Rewriting (undo, revert, reset, cherry-pick, squash, reorder), stashes, worktrees | §4.2, §4.7, §4.9; every operation tested with abort |
| M6b | Pictures of authors, co-authors | §4.15; no slower first frame of the history |
| M7 | Side by side, syntax colours, image diff | §4.5 |
| M8 | Status in the repository list, Pull all, background fetch, options | §4.1, §4.14; G8 passes |
| M9 | Installer, comparison, full parity run, README | All goals pass in `publish.sh`; no open parity defects |
| M10 | Feedback on 0.4.0: details of text, scrolling, dialogs, options and lists | Looks and feels like Desktop Plus, side by side in both themes |

If a budget can't be met, work stops until a different approach is agreed.

## 12. Measured in M1

Windows 11 and Git 2.43, repository of G7 with 60 changed files. Runnel shows only the file list and the diff so far, so these numbers are the start and not the final comparison.

| Goal | Measured |
|---|---|
| G1 | 59 ms, worst 76 ms |
| G2 | 110 ms; `git status` alone 61 ms |
| G3 | 0.1 ms, less than the measurement can tell |
| G4 | Needs the repository list: M2 |
| G5 | 14.5 ms for 95% of frames while selecting files as fast as possible: the tightest one, the file list is drawn anew each time |
| G6 | 6 ms for the diff; history in M5 |
| G7 | 13 MB |
| G8 | 0 ms in 10 s |
| G9 | 1.8 MB |

Medians of 5 runs of `tools/compare-clients.ps1`. Ready means that the window looks as it does in the end, and includes about 0.1 s for starting it from PowerShell:

| Client | Ready | Private memory | Processes | On disk |
|---|---|---|---|---|
| Runnel 0.0.2 | 0.22 s | 9 MB | 1 | 2 MB |
| SourceGit 2026.26 | 1.13 s | 149 MB | 1 | 70 MB |
| Desktop Plus 4.0.2 | 2.90 s | 356 MB | 4 | 639 MB |

SourceGit opens on the history, which is more to load than a list of changes.

What decided the speed:

- Git's real exe is started, not the launcher on the PATH: about 35 ms less per command.
- Git is started without any console instead of a hidden one: 23-40 ms less per command. Programs that Git starts open no window either.
- Scrolling a diff draws only the diff: 6 instead of 21 ms.

### M2

With the look of Desktop Plus, menus, dialogs and the repository list:

| Goal | Measured |
|---|---|
| G1 | 70 ms |
| G2 | 113 ms; `git status` alone 57 ms |
| G4 | 17 ms for 95% of the switches to a repository seen before |
| G5 | 13 ms for 95% of frames while selecting files |
| G6 | 6 ms for the diff |
| G7 | 13 MB |
| G9 | 2.3 MB |

- Frames are measured with the window in front. Windows moves the others to the slow cores of the processor, where a frame takes twice as long.
- Only one Git reads a diff at a time. Going through the files quickly started one for each, which slowed down everything else.

### M3

With ticks, line selection, folder tree and the commit message. From the release build:

| Goal | Measured |
|---|---|
| G1 | 66 ms |
| G2 | 120 ms; `git status` alone 56 ms |
| G4 | 28 ms for 95% of the switches, half of them within 14 ms |
| G5 | 13 ms for 95% of frames while selecting files |
| G6 | 8 ms for the diff |
| G7 | 16 MB |
| G9 | 2.7 MB |

- Icons are worked out once and then copied: a diff has a tick beside every line.
- The text fields of Windows take several milliseconds to appear, so the first frame after a menu or a switch shows a drawing of them.
- What is saved after a switch waits for the frame. Windows handles posted messages before it draws.

### M4

With remotes, branches and conflicts. From the release build, with faster hardware and Git 2.53. M3 was measured again with it, so the two columns can be compared with each other, but not with the tables above:

| Goal | M3 | M4 |
|---|---|---|
| G1 | 40 ms | 37 ms |
| G2 | 83 ms; `git status` alone 52 ms | 77 ms; `git status` alone 50 ms |
| G4 | 11 ms for 95% of the switches | 11 ms |
| G5 | 5 ms for 95% of frames while selecting files | 5 ms |
| G6 | 3 ms for the diff | 3 ms |
| G7 | 16 MB | 20 MB |
| G8 | 0 ms in 10 s | 0 ms in 10 s |
| G9 | 2.7 MB | 3.4 MB |

- All branches come from one Git process, which starts after the changed files are on screen. Recent branches, the last fetch, unfinished operations and what was left on a branch are read from Git's files.

### M5

With the history, its graph, search and tags. From the release build, with the hardware of M4:

| Goal | Measured |
|---|---|
| G1 | 37 ms |
| G2 | 75 ms; `git status` alone 48 ms |
| G3 | First commits on screen 45 ms after the click; `git log` alone 28 ms. Runnel's own part is mostly the frame |
| G4 | 10 ms for 95% of the switches |
| G5 | 5 ms for 95% of frames while selecting files |
| G6 | 6 ms for the history, 3 ms for the diff |
| G7 | 20 MB |
| G8 | 0 ms in 10 s |
| G9 | 3.5 MB |

- The first 60 commits are shown while Git is still writing the others.
- Commits are read in batches that double in size, because Git has to pass over those it has told already.

### M6

With stashes, worktrees and rewriting. From the release build, on slower hardware than M5: `git log` takes twice as long there. M5 measured again beside it:

| Goal | M6 | M5 |
|---|---|---|
| G1 | 76 ms | |
| G2 | 150 ms; `git status` alone 65 ms | |
| G3 | First commits 57 to 62 ms after the click, `git log` alone 52 to 56 ms | 66 to 71 ms |
| G4 | 24 ms for 95% of the switches | |
| G5 | 13 ms for 95% of frames while selecting files | |
| G6 | 13 ms for the history, 5 to 9 ms for the diff | 5 to 7 ms for the diff |
| G7 | 18 MB | |
| G8 | 0 ms in 10 s | |
| G9 | 3.7 MB | 3.5 MB |

- The history shows its first rows about 5 ms earlier than in M5: `git log` starts before the Git that finds out what is not pushed.
- The test for G3 looked for the rows with `PrintWindow`, which waits for the screen and rounded every time up. It reads what is painted now; M5 was measured again with it.

### M6b

With pictures of authors and co-authors, on faster hardware than M6, whose build was measured again beside it, in turns:

| Goal | M6b | M6 |
|---|---|---|
| G1 | 44 ms | |
| G2 | 83 ms; `git status` alone 59 ms | |
| G3 | First commits 35 to 36 ms after the click in turns with M6, 31 to 39 ms in all runs; `git log` alone 31 to 34 ms | 33 to 37 ms |
| G4 | 12 to 21 ms for 95% of the switches | |
| G5 | 6 ms for 95% of frames while selecting files | |
| G6 | 9 ms for the history, 3 ms for the diff | |
| G7 | 19 MB, after scrolling through a history where everybody has a picture | |
| G8 | 16 ms in 10 s, the smallest step that Windows counts | |
| G9 | 3.9 MB | 3.8 MB |

- Pictures come from disk while measuring, so neither the network nor its delay is in the numbers.
- WinHTTP and the decoder of Windows are used: the client of .NET would add several MB.

### M7

With both versions of a file, colours and changed words, on the hardware of M6b:

| Goal | M7 | M6b |
|---|---|---|
| G1 | 40 to 43 ms | 44 ms |
| G2 | 80 to 97 ms; `git status` alone 61 to 63 ms | 83 ms; 59 ms |
| G3 | First commits 34 to 36 ms after the click; `git log` alone 33 to 35 ms | 35 to 36 ms |
| G4 | 16 to 23 ms for 95% of the switches | 12 to 21 ms |
| G5 | 6 to 8 ms for 95% of frames while selecting files | 6 ms |
| G6 | 8 to 10 ms for the history, 3 to 4 ms for the diff, 4 to 6 ms for code side by side | 9 ms, 3 ms |
| G7 | 17 to 21 MB | 19 MB |
| G8 | 0 ms in 10 s | 16 ms |
| G9 | 4.1 MB | 3.9 MB |

- The two builds were not measured in turns this time, so small differences mean nothing.
- "Code side by side" is a new test with the most there is to draw: 4000 lines of C#, every other one with changed words.
- The diff is shown before the whole file is read; colours follow.

### M8

The computer was slower than on the day of M7, so both builds were measured in turns with the same repository, ten times each. The rest was measured once, only with M8.

| Goal | M8 | M7, same day |
|---|---|---|
| G1 | 77 to 87 ms, median 86 ms | 74 to 88 ms, median 79 ms |
| G2 | 114 to 137 ms, median 125 ms; `git status` alone 59 ms | 125 to 137 ms, median 128 ms; 59 ms |
| G4 | 21 ms for 95% of the switches | |
| G5 | 14 ms for 95% of frames while selecting files | |
| G6 | 9 ms for the history, 5 ms for the diff, 7 ms for code side by side | |
| G7 | 17 MB | |
| G8 | 0 ms in 10 s | |
| G9 | 4.3 MB | 4.1 MB |

- The window may be drawn a few milliseconds later than in M7; the ranges overlap too much to be sure. The files are visible as early as before.
- Waiting for the next fetch is a timer of Windows, so it costs nothing in between.

### M9

Measured while nothing else was running, so smaller numbers than in M8 don't mean that Runnel got faster.

| Goal | M9 |
|---|---|
| G1 | 29 ms, worst 31 ms |
| G2 | 89 ms; `git status` alone 59 ms |
| G3 | 0.2 ms; first commits 36 ms after the click, `git log` alone 33 ms |
| G4 | 12 ms for 95% of the switches |
| G5 | 6 ms for 95% of frames while selecting files |
| G6 | 6 ms for the history, 3 ms for the diff, 4 ms for code side by side |
| G7 | 17 MB |
| G8 | 0 ms in 10 s |
| G9 | 4.4 MB |

The final comparison, medians of 5 runs of `tools/compare-clients.ps1`, `git status` alone 34 ms:

| Client | Ready | Range | Private memory | Idle CPU per second | Processes | On disk |
|---|---|---|---|---|---|---|
| Runnel | 0.10 s | 0.09 to 0.10 s | 14 MB | 0 ms | 1 | 4.5 MB |
| SourceGit 2026.26 | 0.64 s | 0.56 to 0.76 s | 148 MB | 47 ms | 1 | 70 MB |
| Desktop Plus 4.0.2 | 1.73 s | 1.67 to 1.82 s | 369 MB | 16 ms | 4 | 639 MB |

- Runnel beats both on launch, memory and size. What they can do and Runnel can't is in the README.
- The installer was tested with the released versions 0.2.0 and 0.3.0: install, start, update while Runnel is open, uninstall. Every update emptied the folder with the logs and the pictures of authors, so they moved to `runnel-data`.

### M10

0.4.0 was built again and measured in turns with M10, twice each, because the computer was slower than on the day of M9.

| Goal | M10 | 0.4.0, same day |
|---|---|---|
| G1 | 36 to 40 ms | 46 to 59 ms |
| G3 | first commits 37 ms after the click, `git log` alone 31 ms | 35 ms, 36 ms |
| G4 | 20 to 24 ms for 95% of the switches | 11 to 19 ms |
| G6 | 8 to 12 ms for the history | 7 to 8 ms |
| G7 | 19 MB | 19 MB |
| G8 | 0 ms in 10 s | 0 to 16 ms |
| G9 | 4.6 MB | 4.4 MB |

- Text is measured on a picture of the same kind as that of the window. Without one GDI gives other widths than it draws with.
- Lists glide in step with the screen instead of a timer, as Pagelet does: at once, and softly to the end. In the list of repositories only the list is drawn again: 5 ms for 95% of the frames instead of 11 ms.

## 13. Open questions

None.

### Decided

- Git CLI is the performance reference; SourceGit and Desktop Plus are the apps to beat.
- One window, one repository at a time, no tabs.
- Rebase is used often, so it comes with M4 and not with the rest of rewriting in M6.
- Other repositories are fetched in the background every 15 minutes, as in Desktop Plus. Until M10 they were not.
- No import of the repository list from Desktop Plus (FR-R3 instead).
- Staging in a terminal is overruled by the ticks (FR-M2).
- Not in v1: comparing with another branch, and "squash and merge" of a whole branch. Squashing commits before a merge request is FR-E3.
- Not in v1: managing several remotes. Runnel uses the branch's own remote, else `origin`.
- Not in v1: zoom inside the app, which Desktop Plus has. Runnel follows the scaling of Windows.