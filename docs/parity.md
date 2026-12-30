# Parity with Desktop Plus

Compared by `.claude/agents/parity-reviewer.md` at the end of every milestone, against Desktop Plus 4.0.2.

## Different on purpose

| Where | Runnel | Why |
|---|---|---|
| Title bar | A drop instead of the logo of Desktop Plus | Own logo |
| Tabs | No Compare | Not in v1 |
| Menus | No New window, zoom, developer tools, accounts, or anything else outside of v1 | PRD §2 |
| Menus | Items of later milestones are there, but disabled | Nothing moves when they start to work |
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
| Options | Only the theme so far | M8 |

## Comes later

| Where | Milestone |
|---|---|
| Ticks, line selection, filter, folder tree, commit fields, "@@" line above new files, warning about line endings | M3 |
| Branch list, fetch/pull/push button, clone | M4 |
| Suggestions under "No local changes"; "Show in Explorer" for binary files | M3 |
| History | M5 |
| Diff options, expanding unchanged lines | M7 |
| Changes and ahead/behind in the repository list, Pull all | M8 |

## Open

| Where | Difference |
|---|---|
| Dialogs | No shadow around the box |
| Create repository | The path it will get is above the line of the buttons, not below |
| Start | "Let's get started!" is 2% narrower: GDI has no sizes between two pixels |
| Tooltips | No arrow and no shadow; "Full name:" and "Path:" are not bold |
| Repository list, nothing found | No drawing, and the keys are not in boxes |
| Missing repository | "Check again." is on a line of its own, not behind the path |

## Fixed

| M | What |
|---|---|
| M2 | 36 of the 44 findings of the first review, among them: a bare repository inside another one opened the outer one; new repositories got no first commit; headings used an artificially thickened font; no tooltips; the start and missing-repository screens could not be used by keyboard; no offer to trust a repository of another user |
| M2 | Second review: a menu opened by mouse did not follow the arrow keys; clearing the filter highlighted the first repository, not the open one; "Create" noticed an existing repository only when it was pressed; about 15 details of dialogs, tooltips and links |
| M2 | Third review: a last repository that is gone from inside another one opened the other; text fields without the focus turned white in the dark theme |