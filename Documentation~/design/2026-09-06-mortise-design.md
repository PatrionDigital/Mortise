# Mortise — Neovim inside the Unity Editor

**Date:** 2026-09-06
**Written as:** Mortise (first design; the package has had no other name)
**Status:** **Shipped** in PR #1 (2026-09-06), 0 → 101 tests. Built as designed, with the
changes the build forced — see "What the build changed" at the end.
**Supersedes:** the shell-script bridge described in the handoff brief this design was
written from (an empty `~/.local/bin/unity-nvim.sh` and an unadded `unitydev` shell
function). Its socket-naming contract is kept; its terminal-spawning is replaced by the
window.

**Reading it:** written against Neovim **0.12.4**, Unity **6000.5.5f1** and Unity CLI
**1.0.0-beta.8** on macOS (Apple Silicon). "Gantry" refers to the sibling package
`com.patriondigital.gantry` at v0.3.0, whose process and window conventions this design
adopts; the files cited from it are at those paths on that version.


## Problem

The development loop for HASHIMOTO and NAGAYAMA is Claude Code editing C# inside the
Editor via Gantry, and a human reading the result. Reading currently means VS Code, a
1 GB application that is neither the editor the human prefers nor one that knows the Unity
project is where the session lives. The preferred editor is Neovim, a 40 MB binary with no
app bundle.

Neovim in a terminal beside Unity almost works, and the handoff brief documents how far
"almost" goes: Unity's External Script Editor can be pointed at a shell script that
forwards `+LINE FILE` to a listening Neovim over a per-project socket. What that setup cannot
do is put the editor *in* the Editor. A console error opens a file in a different
application, focus leaves Unity, and a tmux session has to exist before the first click or a
stray Terminal window appears instead.

Two packaged attempts made it worse. `apyra/nvim-unity` crashed Unity 6 whenever the
Settings window was drawn (its settings provider throws), and had to be removed by hand from
the manifest with the Editor closed. `walcht/neovim-unity` is a guide whose package lives in
a subfolder its git URL does not reach. The brief's conclusion was to install no package at
all. Mortise is a package, so it has to be one that cannot take the Editor down: nothing
runs on the repaint path that can throw, and nothing project-side is written except a
manifest entry.

Mortise is a Neovim host: a Unity Editor window that draws a real Neovim and forwards keys
to it, backed by a headless Neovim process that outlives domain reloads. v1 is a source
viewer and editor for the project's `.cs` files. A Markdown viewer/editor mode is intended
later and is out of scope here.


## Decisions

### Neovim's UI protocol, not a terminal emulator

Three ways exist to show Neovim in an `EditorWindow`:

1. **Be a Neovim GUI.** Attach to the server over msgpack-RPC with `nvim_ui_attach` and
   `ext_linegrid`, receive a grid of cells with highlight ids, draw the cells. This is what
   Neovide, Goneovim and every non-terminal Neovim front end does.
2. **Be a terminal.** Run `nvim` under a pseudo-terminal and parse the escape sequences
   its TUI emits. .NET on macOS has no pty API, so a helper binary or `script(1)` would be
   needed, plus a VT parser large enough to satisfy a modern TUI.
3. **Be a bridge.** The brief as written: no rendering, an external terminal.

Mortise is (1). It needs no pty and no VT parser, gets exact 24-bit colours and cursor
shapes from the protocol rather than by re-deriving them from escape codes, and — the
property that makes debugging possible — Neovim allows **several UIs on one server**, so a
terminal can attach to the same process the window is drawing with
`nvim --server <sock> --remote-ui`. The known cost is that when two UIs are attached the
global grid shrinks to the smaller of them; that is acceptable for a debug view and is
documented at the button.

### One headless server per project, adopted before spawned

The socket is `/tmp/nvim-<name>.sock`, where `<name>` is the basename of the Unity project
root with every character outside `[A-Za-z0-9_-]` replaced by `-`. This is **the brief's
contract, verbatim**, kept so that a Neovim started by hand in tmux (`unitydev`) and a Neovim
started by the Editor are the same server: whichever comes first, the other attaches to it.

On demand — window opened, or a file requested by the code-editor link — Mortise:

1. Checks the socket for a live server: connect, `nvim_get_api_info`, bounded wait. A
   socket file that does not answer is a crashed server's leftover and is removed. Existence
   of the file alone means nothing; the brief learned this and Gantry's `ProcessRecord`
   doc comments say why for pids.
2. If nothing answers, spawns one **the Gantry way**: writes `start-nvim.sh` under
   `<ProjectRoot>/Library/Mortise/` and runs `/bin/sh` on it, fire-and-forget. The shell
   launches `nvim --headless --listen <sock>` with stdout and stderr redirected to
   `nvim.out` / `nvim.err` **by the shell**, then records the child's pid and its
   `ps -o lstart=` start time to `nvim.pid`. Unity holds no pipe and no handle, which is
   the whole reason a domain reload cannot kill it (Gantry `README.md`, "One long-lived
   process"; `ClaudeCommand.BuildBrokerScript`).
3. Connects and attaches with the window's current cell dimensions.

Every interpolated value in the script passes through a POSIX single-quote quoter, copied
from Gantry's `ClaudeCommand.Quote`.

The user's own `~/.config/nvim` is used unmodified. Mortise sets nothing in the server's
config except the autocmds described under *Editor link*, which it installs at attach time
through the RPC channel and which are scoped to its channel id.

**Lifetime.** A server Mortise adopted is never killed by Mortise. A server Mortise spawned
is asked to `qa` when the Editor quits and from a Stop button in the settings panel. `qa`,
not `qa!`: if unsaved buffers make Neovim refuse, the process stays, the refusal is logged,
and the next Editor launch adopts it — which is the same persistence a tmux user expects and
the only behaviour that cannot lose an edit. Pid liveness for the Stop button and for the
`.pid` record is checked by `ps -p <pid> -o lstart=` against the recorded start time, not
by `Process.GetProcessById`, which on the Editor's Mono reports a killed process as alive
indefinitely (Gantry `ProcessRecord.cs`).

**Domain reloads.** `AssemblyReloadEvents.beforeAssemblyReload` closes the socket, which
detaches this UI from the server; nothing else happens to the server. Reconnecting is not
driven by `[InitializeOnLoadMethod]` — nothing spawns nvim on Editor launch without a host
open. Instead, the window's `OnEnable` (and the Gantry tab's `OnAttach`) calls `Ensure` on
the shared session, which reconnects and re-attaches with the current size, and Neovim
redraws the whole grid on attach. No `SessionState` is needed: the socket path is derived,
the pid record is on disk, and the grid is rebuilt from the server. This is deliberately
simpler than Gantry, whose turns are one-shot and whose transcript lives only in the
Editor; a Neovim server *is* the state.

### RPC and msgpack in-package

`System.Net.Sockets.Socket` over `UnixDomainSocketEndPoint`, one reader thread doing
blocking reads and msgpack decoding, one lock-free queue of notifications drained on
`EditorApplication.update`. Requests carry a message id and complete a `TaskCompletionSource`
when the matching response arrives; every request has a timeout so a dead server cannot hang
a caller. Nothing from the reader thread touches Unity state; the drain is the only place
Editor objects are mutated, for the reason Gantry's `ClaudeSession.cs` comment at the
`s_handover` field gives — mutating between the Layout and Repaint passes throws out of
`GUILayoutGroup.GetNext`.

The msgpack codec is written here rather than depended upon. Neovim's RPC uses a small
subset — nil, bool, int/uint, float64, str, bin, array, map, and ext for buffer/window/
tabpage handles — and MessagePack-CSharp would arrive as an unmanaged plugin with its own
resolver generation. The codec is a pure static class with round-trip tests and byte-level
fixtures captured from a real server.

Requests used in v1: `nvim_get_api_info`, `nvim_ui_attach`, `nvim_ui_try_resize`,
`nvim_input`, `nvim_input_mouse`, `nvim_paste`, `nvim_command`, `nvim_call_function`,
`nvim_exec_lua`. Notifications consumed: `redraw` and Mortise's own
`mortise_written` (below).

**Feasibility risk, spiked first.** `UnixDomainSocketEndPoint` is in .NET Standard 2.1 and
Mono; it has not been exercised in this Editor. The first plan task that touches the socket
(task 4, after the codec it needs) proves it with a real
`nvim_get_api_info` round-trip in an EditMode test. If it fails, the fallback is
`--listen 127.0.0.1:<port>`, which breaks the socket contract with `unitydev`; that outcome
is raised with the operator before anything else is built on it.

### A pure grid model

`NvimGrid` is a class with no Unity references. It holds one grid (`ext_multigrid` is not
requested, so grid 1 is the whole screen): cells of `(text, hlId)`, dimensions, cursor
position, the highlight table from `hl_attr_define` (fg, bg, special, bold, italic,
underline, undercurl, strikethrough, reverse), default colours, the mode table from
`mode_info_set` and the current mode. It applies the events Mortise honours —
`grid_resize`, `grid_clear`, `grid_line` (including `repeat`, the empty-string right half
of a double-width character, and `wrap`), `grid_scroll`, `grid_cursor_goto`,
`hl_attr_define`, `default_colors_set`, `mode_info_set`, `mode_change`, `busy_start`/`stop`,
`mouse_on`/`off`, `set_title`, `flush` — and ignores the rest by name. Unknown event names
are counted, not thrown on.

`flush` sets a dirty flag; the view repaints only when it is set. There is no per-frame
repaint ticker.

Tests feed the model `redraw` batches built in the exact shape the codec decodes and assert
on cell contents. Anything captured from a real server comes from a `--clean` session, never
from one with the operator's config, following Gantry's fixture rule.

### IMGUI rendering through a reusable view

The family is IMGUI; so is Mortise. `MortiseView` draws a grid into a rect it is given and
owns its input handling, so the standalone window and the optional Gantry tab are two hosts
of one view. Multiple views on one server show the same grid; that is correct and cheap.

The monospace font comes from Gantry's `MonospaceFont.cs` lifted whole: exact
case-insensitive match against `Font.GetOSInstalledFontNames()` before
`CreateDynamicFontFromOSFont` (which returns a fake Font for a missing name), created only
inside `OnGUI`, destroyed on `beforeAssemblyReload`. The cell size is measured from the
style once per font change; the grid dimensions are `floor(rect / cell)`, and a change sends
`nvim_ui_try_resize`.

A repaint walks each row and coalesces consecutive cells with the same highlight id into a
run: one `EditorGUI.DrawRect` for the background, one `GUI.Label` with a padding-free style
for the text, `fontStyle` set from bold/italic, a one-pixel rect for underline, colours
swapped for reverse. The cursor is drawn last from the mode table: a block in normal mode,
a vertical bar in insert, a horizontal bar in replace, with the cell's text redrawn in the
inverse colour when the shape is a block. The window background is painted with the
default background colour before the grid. Only Repaint-pass code draws; Layout-pass code
snapshots the state it needs, as everywhere in Gantry.

### Input

`KeyTranslator` is a pure function from a Unity `Event` to Neovim key notation:
printable characters as themselves with `<` escaped as `<lt>`; specials by name (`<Esc>`,
`<CR>`, `<BS>`, `<Tab>`, `<Del>`, `<Up>`…, `<F1>`…, `<Home>`, `<PageUp>`…); modifiers as
`<C-x>`, `<M-x>` for Alt, `<D-x>` for Cmd, `<S-x>` on specials only. It is table-tested.
The view captures keyboard focus with its own control id on click and calls `Event.Use()`
on every key it forwards.

Unity delivers Cmd+V, Cmd+C, Cmd+A and friends as `ExecuteCommand` events named `Paste`,
`Copy`, `SelectAll`; the view consumes them. `Paste` becomes `nvim_paste` with the system
clipboard. `Copy` is left to Neovim's own `"+y` through `clipboard=unnamedplus`, which the
operator's config already sets. Unity's global menu shortcuts (Cmd+S, Cmd+Z, Cmd+W…) are
dispatched before the window sees the key and are **not** intercepted; save is `:w`. This is
listed under Known limitations, not worked around.

Mouse: left/right/middle press, drag and release, and wheel, converted to cell coordinates
and sent through `nvim_input_mouse`. IME composition is not handled in v1; Japanese input
arrives as the composed string only if the OS commits it as key events, and otherwise not at
all. Listed as a limitation.

### Editor link: a minimal `IExternalCodeEditor`

`MortiseCodeEditor` implements Unity's `IExternalCodeEditor` and registers in a static
constructor under `[InitializeOnLoad]`, so "Mortise" appears in Settings → External Tools →
External Script Editor. Choosing it there is the only project-side configuration; it lands in
the user's `kScriptsDefaultApp` pref, not in the project.

- `Installations` returns one entry whose `Path` is a stable marker string Mortise owns;
  `TryGetInstallationForPath` recognises exactly that marker.
- `OnGUI` draws one `HelpBox` sentence and nothing else. This is the method that crashed
  the apyra package; Mortise's has nothing in it that can throw.
- `OpenProject(path, line, column)`: an empty path (Unity's "open the project" call) opens
  the window; otherwise it ensures the server, sends `edit` with the file name escaped by
  `fnameescape()`, calls `cursor(line, column)` (column clamped to ≥1), and focuses the
  Mortise window. The double-click and the console-error click both arrive here.
- `SyncAll` and `SyncIfNeeded` are no-ops. No `.csproj` generation; LSP is out of scope.

**Refresh on write.** At attach Mortise installs, over RPC, an autocmd on `BufWritePost`
that calls `rpcnotify(<mortise channel>, 'mortise_written', expand('<afile>:p'))`. On that
notification the drain calls `AssetDatabase.Refresh()`, which is what saving in VS Code or
Rider causes through Unity's focus-driven refresh. The compile and domain reload that
follow do not touch the server. The autocmd lives in an augroup named for the channel id and
is cleared on every attach (not on detach — a crashed Editor never detaches), so a server
outliving several Editor sessions does not accumulate dead autocmds for channels that are
gone.

### Optional Gantry tab

> **Removed in 0.3.0 (2026-11-23).** The operator, using the two together, preferred Mortise as
> its own pane of the Editor beside Gantry. The tab, its assembly and its define are gone;
> what follows is the record of how it was built. Where this document says "the Gantry tab"
> elsewhere, read "the window" alone.

Gantry discovers tabs by attribute via `TypeCache`, so Mortise can appear inside Gantry's
window without Gantry knowing it. The tab lives in its own assembly definition,
`PatrionDigital.Mortise.GantryTab`, which references `PatrionDigital.Gantry.Editor` and
carries `defineConstraints: ["MORTISE_HAS_GANTRY"]` fed by a `versionDefines` entry on
`com.patriondigital.gantry` (≥ 0.3.0). When Gantry is absent the assembly is not compiled
at all, so the missing reference is never an error. The tab is a few lines: draw
`MortiseView` into the tab rect. Mortise's own window is the primary host; the tab is a
convenience for the docked-with-Gantry layout HASHIMOTO uses.

### Debug mode and terminal attachment

Two operator affordances, both macOS-only via `osascript` and Terminal.app, using the
`do script` builders from Gantry `ClaudeCommand.cs` (`BuildTerminalScript`,
`BuildTerminalArguments`) copied and tested here:

- **Debug mode** (EditorPrefs toggle, default off). When on, spawning a server also opens
  a Terminal window running `tail -n +1 -f <Library/Mortise/nvim.err>`, so anything the
  headless process writes to stderr — a broken init.lua, a plugin failing at startup —
  is visible as it happens. When off, the log is still written; the settings panel shows
  its path and a Reveal button.
- **Attach terminal UI** (button, always available while a server is up): opens a Terminal
  window running `nvim --server <sock> --remote-ui`. This is a full second UI on the same
  process, for seeing exactly what the grid model was sent. Its tooltip states that the
  shared grid shrinks to the smaller UI while it is attached.

Success for either launch is `Started && ExitCode == 0`, not `Started` — `osascript` starts
fine and exits 1 when macOS has not yet granted Unity Automation access, which is the state
of every machine the first time (Gantry `ClaudeSession.OpenInTerminal`). Failure is reported
in the window with the command to run by hand.

### The attach link in the header

The window header carries an **attach** button. Clicking it copies one shell line to the
clipboard:

```
tmux new-session -A -s 'nvim-<name>' "'<nvim>' --server '/tmp/nvim-<name>.sock' --remote-ui"
```

Pasted into any terminal on this machine it opens, or with `-A` re-joins, a tmux session
whose pane is a full terminal UI on the same headless server the window is drawing. It is a
copy, never an execution: Mortise runs nothing from that button. Local only in v1 — the
server listens on a Unix socket and nothing about this link changes that.

**Remote access is a deferred enhancement**, recorded in the plan with its constraints
fixed now: the server never listens on TCP or is forwarded; the remote form is an `ssh -t`
session that runs this same local command, so `sshd`'s authentication is the only boundary;
the link is shown only when Remote Login is on, which Mortise reads and never changes.

### Settings

`EditorPrefs` only, with Gantry's key scheme `PatrionDigital.Mortise.<projectHash>.<scope>.<name>`
(`projectHash` = first 12 hex chars of SHA-1 of `Application.dataPath`), a `Migratable`
table that every key must be added to from the first commit, and a `Stored()` that
distinguishes unset from empty. v1 keys:

| Key | Default | Purpose |
|---|---|---|
| `env.nvimPath` | resolved from `PATH` incl. `/opt/homebrew/bin` | The binary; validated by running `--version` (Gantry `ExecutablePathField`) |
| `ui.debugMode` | false | Spawn the stderr terminal |
| `ui.fontSize` | 0 (= the borrowed style's size) | Grid font point size |
| `ui.settingsOpen` | false | Whether the header's settings panel is showing |

Settings are a panel inside the window (a gear in the toolbar), not a `SettingsProvider`
in Project Settings.


## Package shape

```
Mortise/
  package.json                     com.patriondigital.mortise, unity 6000.0, Editor-only
  README.md  CHANGELOG.md  LICENSE.md  Third Party Notices.md      (+ .meta)
  Documentation~/README.md  design/  plans/
  Editor/
    PatrionDigital.Mortise.Editor.asmdef      refs: Unity.CodeEditor
    AssemblyInfo.cs                           InternalsVisibleTo tests + GantryTab
    Rpc/       MsgPack.cs  NvimClient.cs  NvimApi.cs
    Server/    NvimPaths.cs  NvimServer.cs  ProcessRecord.cs  ProcessRunner.cs
               ProcessResult.cs  ShellScripts.cs
    Grid/      NvimGrid.cs  Highlight.cs  ModeInfo.cs  RedrawApplier.cs
    View/      MortiseView.cs  GridRenderer.cs  KeyTranslator.cs  MouseTranslator.cs
               MonospaceFont.cs
    Window/    MortiseWindow.cs  MortiseSettings.cs  SettingsPanel.cs
    CodeEditor/MortiseCodeEditor.cs
    GantryTab/ PatrionDigital.Mortise.GantryTab.asmdef  MortiseGantryTab.cs
  Tests/Editor/
    PatrionDigital.Mortise.Editor.Tests.asmdef   UNITY_INCLUDE_TESTS
    Fixtures/                                    redraw batches, msgpack bytes
    ...Tests.cs  TestFixtures.cs  ShellHarness.cs  NvimHarness.cs
```

No `Runtime/` assembly: nothing ships in a build, and unlike Gantry there are no runtime
DTOs to share. Dependencies: none beyond Unity modules. `Newtonsoft.Json` is not needed;
the wire format is msgpack.

The four process files under `Server/` are **copied** from Gantry, not referenced.
Gantry keeps them `internal`, its turn-based session model does not fit a long-lived
interactive process, and a package dependency for four small files would couple two
release cadences. Their doc comments cite Gantry's defects so the reasoning travels with
them.


## Data flow

```
click in Console / double-click script
   └─ Unity → MortiseCodeEditor.OpenProject(path, line, col)
        └─ NvimServer.Ensure()  ── adopt live socket, else /bin/sh start-nvim.sh
             └─ NvimClient.Connect(sock) → nvim_get_api_info → nvim_ui_attach(cols, rows)
                  └─ install BufWritePost autocmd (augroup per channel)
        └─ nvim_command("edit <fnameescape(path)>"); call cursor(line,col); focus window

key / mouse in MortiseView
   └─ KeyTranslator / MouseTranslator → nvim_input / nvim_input_mouse

server → "redraw" notifications
   └─ reader thread: msgpack decode → queue
        └─ EditorApplication.update drain → NvimGrid.Apply(events)
             └─ on flush: window.Repaint() → GridRenderer draws runs + cursor

server → "mortise_written" (BufWritePost)
   └─ drain → AssetDatabase.Refresh()  → compile → domain reload
        └─ beforeAssemblyReload: close socket (UI detaches; server unaffected)
        └─ InitializeOnLoadMethod: reconnect, re-attach, full redraw arrives
```


## Error handling

- **No nvim binary / wrong path:** the settings field shows the validation failure; the
  view shows a one-line status and a Start button instead of a grid. Nothing throws.
- **Spawn succeeded, socket never answers** (bad init.lua that exits): after a bounded wait
  the view reports "server did not come up" with the path to `nvim.err`, and Debug mode's
  terminal has already shown why.
- **Socket drops mid-session:** the reader thread ends, state becomes Disconnected, the last
  grid is drawn dimmed, and the drain retries connection with backoff up to a limit before
  offering Start again. If the pid record says the process is gone, the stale socket is
  removed first.
- **Request timeout:** logged once with the method name; the view keeps working on the
  next notification. Timeouts are not retried automatically.
- **`osascript` failures:** reported with the exact command to paste into a terminal.
- **Repaint path:** everything drawn comes from `NvimGrid` state already applied on the
  drain; no RPC, no I/O, no allocation of fonts outside the guarded font helper.


## Testing

Tests are NUnit EditMode tests under `Tests/Editor/`, run from a host project that lists
`com.patriondigital.mortise` in `testables`, via the Test Runner or
`unity test --project-path <host> --platform EditMode`. The host is **MortiseDev**, a
throwaway 3D-template project created with
`unity projects create MortiseDev --path ~/Projects --editor-version 6000.5.5f1 --template com.unity.template.3d --no-cloud`
and consuming the package by `file:../../Mortise`, exactly as GantryDev consumes Gantry.
`unity test` exits 0 when the run aborts on a compile error and leaves the previous results
in place, so the convention is to watch the test count move.

Layers, from cheapest to most honest:

1. **Pure units, no Editor:** msgpack round-trips and fixture bytes; `NvimGrid` against
   recorded `redraw` batches; `KeyTranslator` and `MouseTranslator` tables;
   `NvimPaths.SocketFor(root)` against the brief's examples (`My Game` → `My-Game`);
   `ShellScripts` builders; `ProcessRecord` parsing; the settings `Migratable` completeness
   check (a source-level test that every `Stored(` scope/name pair in the Editor sources
   appears in the table, in Gantry's lint-test style).
2. **Shell harness** (POSIX-guarded): the generated `start-nvim.sh` is actually executed
   against a scratch `Library/` and the resulting `.pid` record is checked with `ps`, then
   the process is killed. Gantry's rule applies: any generated shell whose point is a
   process's behaviour gets one test that runs it.
3. **Nvim harness** (skipped with a message when no `nvim` is on `PATH`): spawns
   `nvim --clean --headless --listen <scratch sock>`, connects with `NvimClient`, and
   asserts `nvim_get_api_info` round-trips, `nvim_ui_attach` produces a `grid_resize`
   followed by a `flush`, and `nvim_input("ihello<Esc>")` yields a `grid_line` containing
   `hello`. This is the test that retires the Unix-socket risk, and it is task 1.
4. **In-engine, by hand, in MortiseDev:** open Tools → Mortise, select Mortise as the
   External Script Editor, double-click a script, click a console error, save with `:w`
   and watch the recompile, attach the terminal UI, toggle Debug mode and break `init.lua`
   on purpose.


## Known limitations (to be listed in README)

- macOS only for Debug mode and terminal attachment; the core is POSIX-agnostic but only
  macOS is exercised.
- Unity menu shortcuts take precedence over the grid while the window is focused.
- No IME composition; no `ext_popupmenu`/`ext_cmdline`/`ext_multigrid`; no LSP or DAP;
  no `.csproj` generation.
- Two attached UIs share the smaller grid size.
- Undercurl is drawn as underline; strikethrough is honoured; blend is ignored.


## Out of scope, deliberately

Markdown mode (a later design), a Neovim configuration shipped by the package, Windows and
Linux terminal spawning, and any change to Gantry. If Gantry later wants to share the
process files, that is a Gantry design.


## What the build changed

Built as designed. Nothing here reopens a decision; each item is a detail the design left
unresolved or stated imprecisely, settled by the code and its tests.

**Attach means "the first redraw arrived."** `nvim_ui_attach` is fire-and-forget — its
response proves the request was accepted, nothing about whether Neovim has drawn anything
yet. The session stays in `Connecting` after sending it until the grid actually has
dimensions, i.e. until Neovim's first `flush`, bounded by the same 15s deadline used for
the initial connect. Worst case, from `Ensure` to `Failed`, is 30s (15s to connect, 15s to
see a redraw) rather than the design's implied single bound.

**Reconnection after a domain reload is driven by the host, not `[InitializeOnLoadMethod]`.**
The design's "Domain reloads" paragraph said an `[InitializeOnLoadMethod]` reconnects and
re-attaches. It doesn't: `NvimSession.Boot()` (itself `[InitializeOnLoadMethod]`) only wires
up `EditorApplication.update` and the reload/quit hooks — it does not call `Ensure`.
Reconnection is driven by the window's `OnEnable` and the Gantry tab's `OnAttach`, both of
which call `Ensure` on the shared session. The practical effect: nothing spawns or
reconnects to nvim on Editor launch unless a Mortise host (the window or the Gantry tab) is
actually open. The design text is corrected above to match.

**The `BufWritePost` hook's augroups are cleared on every attach, not on detach.** The
design's "Refresh on write" paragraph said the augroup is cleared on detach. It isn't — a
crashed Editor never runs `Detach`, so a detach-time clear would leave the previous
session's augroup behind forever. The write-hook Lua instead deletes every
`MortiseChan*` augroup it can find before creating its own, each time `nvim_ui_attach` is
sent. The design text is corrected above to match.

**The reconnect ladder, precisely.** The design described automatic reconnection in
general terms; the built ladder is 1s / 2s / 4s delays, then `Stopped` with the message
"gave up reconnecting; press Start". A disconnect that happens while still `Connecting`
(not yet `Attached`) is detected and folded into the same ladder rather than left to hang.
Every fire-and-forget request (`nvim_input`, `nvim_ui_try_resize`, the write-hook
installation, and the rest) logs its fault, if any, as `[Mortise] <method>: …` — the one
place those errors can surface, since nothing awaits them.

**Debug-mode and Terminal UI launches queue their reports.** Both affordances launch
`osascript` asynchronously and report success or failure back into the window. Two
launches can be in flight at once — a double-click on "Terminal UI", or Debug mode's tail
plus a manual click — so `DebugTerminal` queues reports (`ConcurrentQueue`) rather than
keeping one slot, and drains them in order on `EditorApplication.update` so every launch's
outcome is reported, not just the last one to land.

**The socket spike is plan task 4, not task 1.** The design's Testing section says the
Unix-domain-socket feasibility test "is task 1"; its own Decisions section (under
"Feasibility risk, spiked first") already says task 4, after the codec the round-trip test
needs. The plan built it as task 4. `UnixDomainSocketEndPoint` works on the Editor's Mono
without the `--listen 127.0.0.1:<port>` fallback ever being needed.

**The Gantry tab reserves its own rect.** Gantry's `DrawActiveTabBody` calls `Draw(default)`
— the rect argument carries nothing — so `MortiseGantryTab` reserves its own layout space
with `GUILayoutUtility.GetRect`, caching the Repaint-pass rect for reuse on other passes
the same way `MortiseView` itself splits Layout-snapshot from Repaint-draw. It also
reimplements `RepaintAll` locally (`Resources.FindObjectsOfTypeAll<GantryWindow>()`)
because Gantry's own `GantryWindow.RepaintAll` is internal and Gantry's
`InternalsVisibleTo` does not extend to this assembly. And it does not use Gantry's scroll
idiom — the tab's content is one `MortiseView`, not a list that needs one.

**`Installations.Path` is the resolved `nvim` binary, matched by file name.**
`MortiseCodeEditor.Installations` returns `ProcessRunner.ResolveExecutable("nvim")` as the
installation path, and `TryGetInstallationForPath`/`IsMortisePath` recognise a stored path
by exact match *or* by `Path.GetFileName(editorPath) == "nvim"`. The file-name fallback is
what keeps the External Script Editor selection intact across a Homebrew prefix change (an
Apple Silicon reinstall, an Intel machine) that moves the resolved path but not the binary
name — the design specified a "stable marker string" without saying what it was; this is
what it is.
