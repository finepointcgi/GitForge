# GitForge Roadmap: MVP to V1.0

Status key: ✅ implemented and tested in this repository · 🟡 partially implemented · ⬜ planned.

## Phase 1 — Foundation and MVP (current state)

| Area | Item | Status |
|---|---|---|
| Platform | Layered solution (Core / Git / Platform / Hosting / UI / hosts), central package management, analyzers at zero warnings | ✅ |
| Platform | WPF desktop host (WebView2) and loopback-only dev host | ✅ (desktop app launch and render verified) |
| Git engine | libgit2 reads on a per-repo actor thread; git CLI for writes and network; debounced file watcher | ✅ |
| History | Streaming `git log`, incremental lane layout, virtualized 26 px rows, ref badges | ✅ |
| History | Instant filter: text, SHA, `author:`, `path:`, `since:`, `until:` | ✅ |
| History | Commit context menu: checkout, branch/tag here, cherry-pick, revert, reset soft/mixed/hard, copy SHA | ✅ |
| Staging | Staged/unstaged/conflicted lists; stage, unstage, discard (with confirmation) | ✅ |
| Staging | Hunk- and line-level stage/unstage/discard via generated patches (CRLF-safe) | ✅ |
| Diff | Virtualized inline and side-by-side views, ignore-whitespace toggle, large-diff guard | ✅ |
| Commit | Message box, amend, sign-off, push-after-commit, Ctrl+Enter | ✅ |
| Branches | Create, checkout, track remote, rename, delete/force, merge, rebase, upstream ahead/behind | ✅ |
| Remotes | Fetch (all, prune, tags), pull (merge/rebase), push (set upstream, force-with-lease), delete remote branch, auto-fetch | ✅ |
| Stash | Save (message, untracked, keep-index, staged-only), apply, pop, drop, conflict safety check | ✅ |
| Rebase | Interactive rebase dialog: reorder (drag or Alt+↑/↓), pick/reword/edit/squash/fixup/drop; continue/skip/abort banner | ✅ |
| Recovery | Reflog browser; dangling-commit scan (`git fsck`); one-click recovery branch | ✅ |
| Conflicts | Use ours/theirs, external merge tool (`git mergetool`), mark resolved | ✅ |
| Hosting | GitHub, GitLab, Bitbucket Cloud, Azure DevOps (cloud and server) accounts; token validation; keyring storage | ✅ |
| Hosting | Browse and clone account repositories; list open PRs/MRs; "create PR" deep links | ✅ |
| UX | Keyboard-first (Ctrl shortcuts + vim keys), resizable panes, dark/light/system mode, five color themes (Forge forest green by default), custom accent color, app icon | ✅ |
| UX | Graph-centric 3-pane layout: refs panel, graph with WIP row and Branch/Tag column, commit panel (summary/description) | ✅ |
| UX | Offline author-initial avatars on graph nodes (no Gravatar or network lookups) | ✅ |
| UX | Command palette (Ctrl+P): actions, branch checkout, recent repositories | ✅ |
| UX | Hide/solo branches in the graph; branch folders; click a ref to jump to its commit | ✅ |
| Safety | Single-level undo/redo: commit, checkout, branch create/delete, reset, discard (tracked and untracked) | ✅ |
| Platform | `GitForge.exe <path>` opens a repository; `GITFORGE_SETTINGS` selects an alternate settings file | ✅ |
| Console | Integrated git command console bound to the active repository | 🟡 (argv console; full PTY terminal in Phase 3) |
| Submodules | Recursive status tree; automatic sync + `update --init --recursive` after HEAD moves (changed pins only, dirty submodules skipped); init on open; manual update (all or one) | ✅ |
| Submodules | Push check (`--recurse-submodules=check`) with "push submodules too" (pushes the branch holding each recorded commit); detached-HEAD warning; add/remove; update any depth; `--remote` updates; submodule pointer view | ✅ |
| Workflow | Worktrees (add, open, remove, prune); bisect (start, mark, skip, end, first bad commit); patches (format-patch, am, apply) and bundles (create, verify, fetch) | ✅ |
| UX | File right-click menu; terminal, Explorer, editor, and `git difftool` integration; palette commands for merge, rebase, cherry-pick, revert, tag, reset, and bisect | ✅ |

## Phase 2 — Power-user workflow (complete)

- ✅ Syntax highlighting in diffs and blame via TextMateSharp (VS Code grammars, Dark+/Light+; tokenizes only rendered rows; old/new sides tokenized separately).
- ✅ Built-in 3-way conflict editor (mine/base/theirs per conflict; mine, theirs, both, base, or hand edit; m/t/b/n/p/Ctrl+S) alongside external tools; modify/delete conflicts handled.
- ✅ Customizable key bindings: shortcut editor with conflict detection, per-command and full reset, saved in settings; tooltips, menus, and the command palette follow the user's keys.
- ✅ Drag a branch onto another (sidebar or graph label) to merge into it or rebase onto it, with a confirmation that explains both.
- ✅ File history (follows renames) and blame (working tree or any revision, age-shaded gutter).
- ✅ Branch changes view (Ctrl+4): commits and combined diff since the merge base with a chosen branch, optionally including uncommitted work.
- ✅ Resizable graph columns (drag header borders; double-click or header menu to reset; persisted).
- ✅ WIP row pinned to the top of the graph with a dashed connector to HEAD that never runs along another branch line.
- ✅ Plain-language "remote deleted" branches: explanation, push again, stop tracking, and safe bulk clean-up: merged, squash-merged, and rebase-merged branches are recognized against the default branch; branches held by clean worktrees can go with their worktree; undoable. Quick commands prune local branches no remote has (deleted or never pushed) and stale worktrees.
- ✅ Narrow windows: less-used toolbar buttons move into a **More** menu in three tiers; Pull, Push, Branch, search, and Settings stay.
- ✅ Multi-select commits (Ctrl+click, Shift+click, Shift+↓/↑): cherry-pick several, oldest first; compare any two commits or a commit with the working tree. A stalled multi-commit cherry-pick is detected and can be continued or aborted.
- ✅ Stash preview pane (tracked and untracked files with diffs; apply, pop, drop) and hunk/line stash (`git stash push --patch` equivalent via patches). Applying into files with other uncommitted edits falls back to an atomic patch.
- ✅ Line and hunk staging, unstaging, and discarding for new files (untracked or newly added), via partial new-file patches; text is normalized as `git add` would store it.
- ✅ Multi-repository tabs (Ctrl+Tab, Ctrl+W, middle-click close; restored on launch; background tabs catch up on activation).

## Phase 3 — Enterprise scale (target: +6 weeks)

- ✅ Git LFS: tracked patterns, LFS file badges, server locks (yours vs. others via `--verify`), lock/unlock/force-unlock.
- ⬜ Git LFS: track new patterns from the UI; pull/prune LFS objects; lock-before-edit prompts for lockable files.
- ✅ Submodules: detached-HEAD warnings inside submodules; optional `--remote` tracking updates.
- ⬜ Huge monorepos: `git status --porcelain=v2 -z` path with fsmonitor/untracked cache; sparse checkout and partial clone support; history paging beyond 1M commits.
- ⬜ OAuth device-flow sign-in (GitHub, GitLab) and Microsoft Entra ID for Azure DevOps, alongside PATs.
- ⬜ Bitbucket Data Center REST API (`/rest/api/1.0`).
- ⬜ Embedded terminal: xterm.js front end over Windows ConPTY.
- ⬜ Commit-signing UX: show signature status; guide GPG, SSH, and X.509 (smart card) signing setup.
- ⬜ Policy controls: allow-list of hosting domains, disable force-push, require signed commits (enforced client-side, configured centrally).

## Phase 4 — Hardening and V1.0 release (target: +4 weeks)

- ⬜ Cross-platform hosts (Photino.Blazor or .NET MAUI) and macOS Keychain backend.
- ✅ Installers and updates: Velopack Setup.exe (per user) and MSI built by a tag-triggered release workflow; Authenticode signing when a certificate secret is configured; daily update checks with delta downloads, SHA-256 verification, and user-approved restart; GitHub, https-mirror, or folder/UNC feeds; machine policy to pin the feed or turn updates off ([RELEASING.md](RELEASING.md)).
- ⬜ MSIX package.
- ⬜ Accessibility audit to Section 508 / WCAG 2.1 AA (keyboard paths, screen-reader names, contrast).
- 🟡 Supply chain: release assets get SHA-256 checksums and a GitHub build provenance attestation, and workflow actions are pinned to commit SHAs. Open: CycloneDX SBOM per build, dependency vulnerability scanning, reproducible builds.
- ⬜ Security review and penetration test of process execution, IPC, and token handling.
- ⬜ Telemetry-free diagnostics: local, user-exportable logs only.

### V1.0 exit criteria

| Metric | Budget |
|---|---|
| Open a 100k-commit repository to first rendered history rows | < 2 s on a standard engineering laptop |
| History scroll | 60 fps, no frame > 50 ms |
| Render a 10,000-line diff | < 250 ms to first paint |
| Status refresh after a file save (50k-file working tree) | < 500 ms |
| Memory with a 100k-commit history loaded | < 400 MB working set |
| Automated tests | All green; graph, patch, and rebase paths covered by integration tests |

These budgets are targets; Phase 4 adds a benchmark suite to measure them in CI before release.
