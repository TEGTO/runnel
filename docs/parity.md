# Parity with Desktop Plus

Compared by `.claude/agents/parity-reviewer.md` at the end of every milestone, against Desktop Plus 4.0.2.

## Different on purpose

| Where | Runnel | Why |
|---|---|---|
| Title bar | A drop instead of the logo of Desktop Plus | Own logo |
| Tabs | No Compare | Not in v1 |
| Menus | No New window, zoom, developer tools, accounts, or anything else outside of v1 | PRD §2 |
| Menu File, button Add | "Add all repositories in a folder…" | FR-R3 |
| Repository list | Groups are named host/owner, for every host | FR-R6 |
| Repository list | No collapsible groups | The filter is faster |
| Repository list | "Recent" has the last opened first, not alphabetical | The one before is always at the top |
| Repository list | The filter looks for names with only the letters in order when no name has the text itself | Fewer rows to read |
| Repository list | The arrow keys start at the highlighted repository, not at the top | The highlight says where they start |
| Repository list | Names are sorted as in the language of Windows | "Ü" stands beside "U" |
| Repository list | Pinning is an item of its own, not a group | PRD FR-R6 |
| Removing the open repository | The one opened before it is opened, and the list stays closed | One step less |
| Create repository | The first branch is what Git is configured for, else `main` | As in the terminal |
| Create repository | Suggested folder: beside the open repository | New ones mostly go there |
| Removing a missing repository | Asks first | It takes a slip of the mouse only |
| Theme choice | As in Windows, Dark, Light | PRD §4.14 |
| Empty window | "Add all repositories in a folder…"; no drawing at the side | FR-R3 |
| Create repository | No choice of Git ignore and licence | Not in the PRD |
| Options | Three pages: Integrations, Git, Appearance. The options of the diff and the folder tree are only where they are used | One place for each |
| Options | "Shell" and "Editor" are lists; any program can be chosen as the editor, without arguments of its own | PRD §4.14 |
| Repository options | Only the editor | No remotes, ignored files or accounts in v1 |
| Repository list | The branch is always shown, as far as the name leaves room | PRD FR-R7 |
| Repository list | Changes and ahead/behind are read when the list opens; other repositories are never fetched in the background | PRD FR-R7 |
| Repository list | Pull all and Add stand above the filter, which has the whole width | More room to type |
| Pull all | Leaves repositories with local changes or commits of their own alone, and tells afterwards what it did; can be stopped | PRD FR-R8 |
| Fetching in the background | Only the open repository; never asks for a password, and a failure is only noted on the button | PRD FR-N5 |
| Full screen | The title bar stays | It has the menus |
| Above the list of changes | Only a filter by name, no button with more filters | PRD FR-C3 |
| Commit message | Co-authors are chosen from the authors in the history, or typed as "Name <address>" | PRD FR-A4, no accounts |
| Commit message | Co-authors can be added in every repository, not only in those on GitHub | They are plain text in the message |
| Commit message | Co-authors are gone after the commit instead of staying for the next one | Nobody is named by mistake |
| Commit message | Four rows of co-authors at most, then their number | The list of files stays |
| History | The message of a commit doesn't show the lines of its co-authors | They stand below it, with pictures |
| Pictures of authors | Initials on a colour when there is none, instead of a grey figure | PRD FR-A1 |
| Pictures of authors | From the host of the repository, also GitLab, and Gravatar | PRD FR-A2 |
| Commit message | Amending loads the last message and gives the typed one back afterwards | Nothing typed is lost |
| Undo | A message typed since the commit stays below the one that comes back | Nothing typed is lost |
| Undo | Not offered for merge commits | It would not say which side comes back |
| Undo | Doesn't ask when there are other changes, and leaves what comes back staged | The files are not touched, so nothing can be lost |
| Undo | Also with a detached HEAD | Works there too |
| Selecting a folder | Shows no diff, also not the one of the file before | The folder is what Space and Delete act on |
| Filter | Looks for the text itself, not for its letters in order | Fewer rows to read |
| Commit while the filter hides ticked files | Only the question, no bar before it | The button names the number |
| Menu of the header | No "Permanently discard all changes" | PRD FR-C6 |
| Menu of a file | Ignoring is disabled for files Git knows already | It would have no effect |
| Menu of a file | "Open with default program" shows programs and scripts in Explorer | They would run |
| Discarding | Files that can't go to the Recycle Bin are asked about once more | FR-Y1 |
| Discarding | Files with conflicts and folders with a repository of their own are left out | They have a window of their own |
| Discarding lines | Always asks | They can't go to the Recycle Bin |
| Editors | Visual Studio is in the list | Many have no other |
| Branch list | Branches of other remotes are left out | PRD FR-B1 |
| Branch list | The filter looks for names with only the letters in order when no name has the text itself | As in the repository list |
| Menu of a branch | Merge and rebase are in it; no duplicating, pulling or setting the default branch | One step less; not in the PRD |
| Update from the default branch | Uses the branch on the remote, not the one here, and the menu names it | The one here is usually behind |
| Button to pull or push | Shows its progress and has a cross that cancels | PRD FR-N2 |
| Button to pull or push | A forced push is offered while both sides have commits, "Reset and pull" too | One place for all of them |
| Button to pull or push | "Publish repository" asks for the address of an empty repository | No accounts |
| Rename branch | Can rename it on the remote too | PRD FR-B4 |
| Delete branch | Says how many commits would be lost | PRD FR-B4 |
| Rebase | Says beforehand that it will need a forced push | PRD FR-E4 |
| Merge | No "Squash and merge", and no arrow to change to rebase | PRD §13 |
| Conflicts | "Use the file as it is now" for files Git can't mark | They may be resolved already |
| Conflicts | Aborting always asks, and once more with their names when files without conflicts were edited since | Files may have been edited without Runnel knowing |
| Rebase | No second dialog about the forced push | It is said in the first one |
| Rename branch | The default branch can be renamed too | Git allows it |
| While a merge is unfinished | Branches can't be created, merged or rebased | Git would refuse or mix the two |
| Force push | No "Do not show this message again" | PRD FR-N4 |
| Create a branch | The corrected name stands below the field | What was typed stays as it is |
| Conflicts | Committing opens the window with the conflicts | Half of a merge can't be committed by accident |
| Switching with changes | When they don't fit, Abort goes back to the branch they came from | PRD FR-X3 |
| Clone | Its progress is in the dialog; no list of the repositories of an account | No accounts |
| History | No Compare | Not in v1 |
| History, search | Looks through the whole history, also for names of authors | Desktop Plus only searches in what it has loaded |
| Graph | One tick for all branches, instead of a tick for each branch and tag | PRD FR-H2 |
| Graph | A branch goes straight to the commit it began at | The main line stays on the left |
| Commit | Long messages open with an arrow, and scroll | No second layout |
| Commit | Several can only be selected below each other | Others have no combined diff |
| Commit | The files are always a list | The tree is for ticking folders |
| Menu of a commit | No "Checkout commit" | Not in the PRD |
| Create a tag | A message makes it an annotated one | PRD FR-T1 |
| Delete a tag | Can delete it on the remote too, and also when it was pushed | PRD FR-T1 |
| Amend | A line below the toolbar says so and stops it, instead of a note above the button | The place for all news |
| Amending a pushed commit | Cancel is the first button | As in every question that rewrites something |
| Commit | Its first file is highlighted | It is the one whose diff is shown |
| Create or view a request | Asks the remote for its number, without an account | PRD FR-N7 |
| Stashes | Several for each branch, with names; those of other branches can be shown | PRD FR-S1, FR-S2 |
| Stashes | "Apply" keeps the stash | PRD FR-S3 |
| Reset to a commit | Doesn't ask when there are other changes | The files are not touched, so nothing can be lost |
| Worktrees | Can't be renamed | Not in the PRD |
| Worktrees | One opened from the list is not added to the list of repositories | Its repository is there already |
| Bringing changes to another branch | A new file whose name the branch has already stays in the stash, and a line says so | Nothing is mixed into a file that has no conflict marks |
| Restore with conflicts | The stash is kept until it is discarded | Nothing can be lost |
| Opening another repository | Closes a dialog of the one before | It could only be answered for the wrong one |
| Changes in the way of a rewrite | Asks before Git refuses, without a list of the files | One question less in the middle |
| Cherry-pick | One target branch at a time | One result to look at, and one Undo |
| Squash by menu | Onto the oldest of the selected commits | Its place in the history stays |
| Worktrees | No "Open worktree in new window" | One window |
| Worktrees | A tree as the icon instead of a folder | The folder stands for repositories already |
| Diff, pictures | Only beside each other: no swipe, onion skin or difference | PRD FR-D6 |
| Diff | No minimap | Not in the PRD |
| Diff | Changes of line endings alone, of the file mode alone and of files in Git LFS are said in words, and binary files have their sizes | PRD FR-D7, FR-D9 |
| Diff | Long lines don't ask before they are shown, only large diffs do | They are fast here |
| Diff, keyboard | One stop for Tab instead of one for each number: the arrow keys go from change to change, Space chooses a line, Enter a block or more lines, Escape goes back | Ticking lines without passing through hundreds of stops |
| Diff, search | Says which match of how many is shown | Also that there is none |
| Diff, search | Marks what is found while typing | Nobody has to press Enter first |
| Diff | Clicking twice on a word selects only that, also across a changed part | As in an editor |
| Toolbar and lists | Tab reaches the switches, the toolbar and the buttons of the lists after the text fields | Everything can be done without a mouse |
| Errors of Git | In a box that can be copied with Ctrl+C or its menu | The text can't be selected |
| Questions of Git | One dialog for each, as Git asks | Works for every host and for SSH |

## Open

| Where | Difference |
|---|---|
| Repository list | Letters that match the filter are not bold; a heading has no button to pull its group, only a menu |
| Repository list | The field with the branch has darker text and stays darker in the selected row; that with the arrows is 17 px high instead of 13 |
| Pull all | When it ends while the list is open, the notice is behind the list |
| Closing during Pull all | The question stays when Pull all ends in the meantime |
| Options | Tabs are 40 px wider and closer to each other; no check mark on Save, and nothing says that a missing name keeps it disabled |
| Context menus | Corners are a little less round (square on Windows 10), and the highlight ends 3 px before the edges |
| Diff, colours | Names of variables, parameters and many types have no colour of their own; `self` in Python and `<?xml ?>` are red |
| Diff, colours | Keys in JSON have a colour |
| Diff, header | The gear is grey and gets brighter instead of the other way round; block headers are 20 px high per button instead of 23 |
| Diff, split | Block headers have a darker field behind the button; the strip in the middle goes away while whitespace is hidden |
| Diff | The compact diff after the whole file has no single gaps open any more |
| Diff | Letters that the code font doesn't have, such as Chinese ones, are smaller; emoji have one colour |
| Diff options | No arrow and no shadow; nothing has the focus until a key is pressed |
| Diff, whitespace hidden | The question about lines is a dialog, not a balloon |
| Diff, search | No cross to clear it |
| Pictures | Old and new stand in the middle of their halves; the difference in size has no colour |
| Dialogs | No shadow around the box |
| Pictures of authors | A single one in the graph is 7 px further left; dependabot and other bots have the pattern of GitHub instead of their logo |
| Commit message | The icon for co-authors is 2 px narrower; long names of co-authors end in "…" and have a tooltip instead of more lines |
| Create repository | The path it will get is above the line of the buttons, not below |
| Start | "Let's get started!" is 2% narrower: GDI has no sizes between two pixels |
| Tooltips | No arrow and no shadow; "Full name:" and "Path:" are not bold |
| Repository list, nothing found | No drawing, and the keys are not in boxes |
| Missing repository | "Check again." is on a line of its own, not behind the path |
| Bar about line endings | No link to the page of Git about them |
| A hook fails | The title does not name the hook; its output is only as high as its text |
| Discard dialog | File names are in a coloured box |
| A repository is locked | No icon |
| Branch list | Dates are dates after 7 days, not "last month" |
| Branch list, nothing found | No drawing and no tip about Ctrl+Shift+N |
| Merge, rebase | No icon above the result; matched letters are not bold; the chosen row is grey and as wide as the text |
| Merge, rebase, conflicts | The titles are not light |
| Conflicts | Two buttons instead of one for files without marks; no link to the command line; no green bar at the end |
| Newer commits on remote | No warning triangle |
| Commit | The lines of its message are 3 px closer; who committed for somebody else is not named |
| Empty repository | No drawing beside the empty history |
| Menu of a file in a commit | Another order, and no item for its page on the host |
| Dialogs, cards | Names of branches are bold instead of in a coloured box |
| Stashes without a name | All are called "Stashed changes", not after their files |
| Header of a stash | Smaller, with its buttons at the right |
| Stashes made in Runnel | Desktop Plus does not list the new files in them |
| Dragging commits | No card of the commit and no hints beside it |
| Cherry-pick, squash | Dialogs are laid out differently, and there is none with the progress |
| Squash | A commit in between that becomes empty is folded in, and its title is not in the message |
| Diff, keyboard | Where there is nothing to choose or open, nothing shows that the diff has the keyboard |
| Context menus | The arrow of a submenu is smaller and fainter, and its menu 232 px wide instead of 264 |
| Button to pull or push | After a failed fetch by hand it may still show the time of an earlier failure in the background |
| Menu Edit | Redo is never enabled; Ctrl+Z again brings back what it took away |
| Submodules | Shown as the lines Git writes for them, without a page of their own |

## Fixed

| M | What |
|---|---|
| M2 | 36 of the 44 findings of the first review, among them: a bare repository inside another one opened the outer one; new repositories got no first commit; headings used an artificially thickened font; no tooltips; the start and missing-repository screens could not be used by keyboard; no offer to trust a repository of another user |
| M2 | Second review: a menu opened by mouse did not follow the arrow keys; clearing the filter highlighted the first repository, not the open one; "Create" noticed an existing repository only when it was pressed; about 15 details of dialogs, tooltips and links |
| M2 | Third review: a last repository that is gone from inside another one opened the other; text fields without the focus turned white in the dark theme |
| M3 | First review: no question before committing files with conflict marks, or files the filter hides; Enter in the dialog of a failed hook committed without it; Left and Right in the folder tree; a tooltip below a text field; long names lost their end; colours of the ticks; buttons that Tab did not reach |
| M3 | Second review: after committing with the keyboard, Undo had the focus; the menu of a folder could not open or close what is in it |
| M4 | First review: a rebase with changes only showed the error of Git; the time of the last fetch ran under the numbers; tooltips stayed after their list was gone; Escape in the question about aborting closed the conflicts too; cloning into a folder in use threw away what was typed |
| M5 | First review: a range of commits was lost when more were loaded, and showed the files of rewritten ones; long titles were cut; commits were marked as not pushed without a remote, but those with new tags were not; the empty history said nothing; branches of the remote had no names in the graph |
| M6 | First review: a new file was lost after bringing changes to a branch that has one with its name; a dialog stayed open for another repository and acted on that; Abort forgot where to go back to after another repository was open; the sides of a conflict in a reorder had each other's names; a switch that had worked was called a failure; diffs in the history stayed empty; the toolbar said "Detached HEAD" while commits were reordered; menus and the line below the toolbar could not be reached with the keyboard |
| M6 | Second review: new files that a file or folder was in the way of were lost after "Done"; "Done" and Abort took the stash of Runnel for one that was restored in a terminal; the way back was forgotten when another repository was opened before the operation had stopped |
| M6b | First review: co-authors after an indented block of code were lost for Git; a click beside the button for co-authors selected the whole description; a long title in a dialog was scrolled out of sight; many co-authors covered the list of files |
| M7 | First review: a changed emoji was cut into halves; selecting text beyond the edge scrolled only while the mouse moved; the bar for long lines covered the last line; the whole file was not kept for the next one; the buttons above the diff could not be reached with Tab |
| M8 | First review: updating by rebase changed a pushed branch without a warning; name and email were invisible after coming back to their page; Pull all could not be stopped while it waited for a fetch in the background, called branches deleted on the remote up to date, and a failure was not noted on the button; a repository could be moved to the Recycle Bin while Git worked in it; an editor that is gone did nothing |
| M9 | Full review: long errors of Git were cut off and could not be copied; short names of tags and branches had no badge in the history and hid the ones after them; Tab and the menu key did nothing in the lists of repositories and branches; toolbar, switches and the button to copy a SHA could not be reached with the keyboard; Home, End, Page Up and Page Down did not move the selection; after a failed fetch the button said "Last fetched just now"; Abort after a restart stayed on the other branch and left the changes in the stash; Enter on "Undo" in the conflicts went on instead; context menus looked like those of Windows; no keyboard in the diff, and a search said nothing when it found nothing |
| M9 | Second review: aborting a rebase, or a switch that had stopped with conflicts, threw away edits made since in other files without a word; aborting a cherry-pick to a new branch deleted it even when it had the only copy of a commit; Delete and the arrow keys still went to the list while a button had the keyboard; a long tag or branch name hid a short one after it; a long error said nothing about there being more; typing on "Choose…" replaced the path |