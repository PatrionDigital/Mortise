# Changelog

## [0.4.1] — 2026-12-19

216 EditMode tests, 0 failures.

### Fixed
- **Scenes, prefabs and other assets open in Unity again.** Unity offers every asset
  double-click to the External Script Editor first, and Mortise accepted all of them, so
  a `.unity` scene opened in Neovim instead of the Scene view. Mortise now opens only text
  files (scripts, shaders, JSON, asmdef, UXML/USS, Markdown, Ink, YAML, plain text and
  similar) plus any extension in Project Settings → Editor → "Additional extensions to
  include", and hands everything else back to Unity.

## [0.4.0] — 2026-11-23

214 EditMode tests, 0 failures.

### Added
- **Markdown Preview.** A header toggle, enabled on Markdown buffers, that shows the
  current buffer rendered in place of the grid — the same window, not a second pane. It is
  read-only: while it is showing the grid is not drawn, so no key reaches Neovim.
- **It previews the buffer, not the file.** The text comes from Neovim over RPC, so
  unsaved edits show. It follows a change of buffer, and turns itself off when the current
  buffer is not Markdown.
- **A renderer written for this package** against the GitHub Flavored Markdown spec
  (0.29-gfm); no parser's code was copied. Headings, emphasis, strikethrough, lists, task
  items, block quotes, fenced and indented code, tables, rules, links (inline, reference,
  autolinks, bare URLs) and YAML front matter.
- **Links.** Web and mail links open in the system; a relative link to an existing file
  opens it in Neovim.
- **File tabs.** A strip under the header with a tab per open file. It is a view of
  Neovim's buffer list and stores nothing: `:e`, `:bn` and `:bd` typed in the grid move
  the tabs, a click is `:buffer N`, and × or a middle click is `:bd N` — never forced, so
  an unsaved file (marked ●) refuses to close. Files sharing a name show their folder.
- **A Terminal button.** Shows or hides a shell in a split along the bottom of the grid.
  It is Neovim's own `:terminal`, drawn by the grid like everything else; `Ctrl-\ Ctrl-n`
  leaves Terminal mode. Hiding it does not end the shell, the same shell comes back, and
  one that has exited is replaced. It is not a file tab, and opening a file while it is
  focused leaves it in place.
- **A mode indicator in the header.** 📜 in Insert mode, 🧭 in Normal mode; a click sends
  the key you would press (`i` or `Esc`) to flip between them. Other modes show their name
  and are not clickable yet.
- When the session fails outright, the window says so with `(╯°□°）╯︵ ┻━┻` above the reason.

### Known limits
- Images are not drawn: each is a link labelled with its alt text.
- Inline code is tinted, not monospaced; long code lines wrap; HTML blocks show only
  their text and HTML comments are dropped.
- All of this is in Mortise's own window (**Tools → Mortise**).

## [0.3.0] — 2026-11-23

### Removed
- **The "Mortise" tab inside Gantry's window.** With `com.patriondigital.gantry` installed, Mortise
  used to add a tab to Gantry's window that drew the same Neovim session as Mortise's own
  window. It is gone: Mortise is its own pane of the Editor (**Tools → Mortise**), to dock
  beside Gantry or anywhere else. The optional `PatrionDigital.Mortise.GantryTab` assembly and
  its `MORTISE_HAS_GANTRY` define are removed with it, so Mortise no longer references Gantry
  at all, and the known limit about Gantry's `EveryTab_Scrolls` lint no longer applies.
- Nothing else changes. Mortise is still Unity's External Script Editor, so a file opened
  from Gantry, the Console or the Project window opens in it as before.

A minor: something an installed project could see is removed. Nothing on disk changes.

## [0.2.0] — 2026-11-23

107 EditMode tests, 0 failures.

### Added
- **A File menu in the window header.** New (`:enew`), Save (`:w`), Save All (`:wa`), Close
  (`:bd`) and Close Others, each shown with the command it runs. They are visual shortcuts
  and nothing more: no key is remapped, typing the command in the grid works as before,
  and a click does not change the mode you were in.
- **Nothing is forced.** No item appends `!`. When Neovim refuses — Close with unsaved
  changes, Save on a buffer with no file name — its own error appears on its message line.
- **Close is `:bd`, not `:q`.** Quitting the last window quits the server, and the session
  the window is drawing with it.
- The menu is in the standalone window only; the Gantry tab has no header to put it in.

## [0.1.0] — 2026-09-06

Initial release. Mortise hosts a headless per-project Neovim and draws it inside a Unity
Editor window as a real GUI client over Neovim's UI protocol, backed by a msgpack-RPC codec
and process-management code written for this package. 101 EditMode tests, 0 failures.

### Added
- **Neovim's UI protocol, not a terminal emulator.** `nvim_ui_attach` and `ext_linegrid`
  over msgpack-RPC, not a pty and a VT parser. .NET on macOS has no pty API, so the
  terminal route would need a helper binary or `script(1)` plus a VT parser large enough
  for a modern TUI; the protocol route needs neither, gets exact 24-bit colours and cursor
  shapes without re-deriving them from escape codes, and lets a Terminal UI attach
  *alongside* the window on the same server for debugging, at the cost that two attached
  UIs share the smaller grid.
- **Adopt-before-spawn, on the brief's socket contract verbatim.** `/tmp/nvim-<name>.sock`
  is checked for a live server before anything is spawned, so a Neovim started by hand in
  a `unitydev` tmux session and one the Editor starts are the same process — whichever
  comes first, the other attaches. A socket file that does not answer is a crashed
  server's leftover and is removed rather than trusted to mean the process is alive.
- **`qa`, not `qa!`, to stop a spawned server.** Unsaved buffers make Neovim refuse to
  quit; the process stays, the refusal is logged, and the next Editor launch adopts it —
  the same persistence a tmux user already expects, and the only behaviour that cannot
  lose an edit.
- **A minimal `OnGUI` on the code-editor registration.** `MortiseCodeEditor.OnGUI` draws
  one `HelpBox` sentence and nothing else. This is the exact method whose Settings-window
  draw call crashed Unity 6 in the `apyra/nvim-unity` package; Mortise's has nothing in it
  that can throw.
- **The four process-management files under `Editor/Server/` are copied from Gantry, not
  referenced.** Gantry keeps them internal, its turn-based session model doesn't fit a
  long-lived interactive process, and a package dependency for four small files would
  couple two release cadences. Their doc comments cite the Gantry defects the reasoning
  came from, so it travels with the code.
- Window (`Tools → Mortise`), the External Script Editor link ("Mortise (Neovim)"),
  refresh-on-write via a `BufWritePost` autocmd installed over RPC, the attach link
  (copies a `tmux new-session -A` one-liner, never executes it), the Terminal UI button,
  Debug mode's stderr tail, and an optional Gantry tab that shares the same session as the
  standalone window.
- Pure msgpack codec (nil, bool, int/uint, float64, str, bin, array, map, ext) with
  round-trip tests, an inline known-bytes check against a hand-verified encoding, and
  live-`nvim` tests that exercise the codec over a real `--clean` server's socket.
- `NvimGrid`, a pure grid model with no Unity references, applying `grid_resize`,
  `grid_clear`, `grid_line`, `grid_scroll`, `grid_cursor_goto`, `hl_attr_define`,
  `default_colors_set`, `mode_info_set`, `mode_change`, `busy_start`/`stop`,
  `mouse_on`/`off`, `set_title` and `flush`, and counting (not throwing on) unknown events.
- `KeyTranslator` and `MouseTranslator`, pure functions from Unity `Event`s to Neovim key
  notation and `nvim_input_mouse` calls, table-tested.
