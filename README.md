# Mortise

Neovim inside the Unity Editor.

Mortise is a headless-per-project Neovim, adopted or spawned on demand, drawn inside a
Unity Editor window as a real GUI client over Neovim's UI protocol — the same protocol
Neovide and Goneovim use, not a terminal emulator. It registers as Unity's External Script
Editor, so a double-click on a `.cs` file or a click on a console error opens the file at
the right line in the window instead of in a separate application. v1 is a source viewer
and editor for the project's `.cs` files.

## Features

- **Window** — `Tools → Mortise`. Draws the live grid, forwards keyboard and mouse to the
  session, and shows a Start button when nothing is attached.
- **External Script Editor link** — registers as "Mortise (Neovim)" in
  Settings → External Tools. Double-clicking a script or a console error opens it in the
  window at the right line and column; an empty path (Unity's "open the project" call)
  just opens the window.
- **Refresh on write** — saving in Neovim (`:w`) triggers `AssetDatabase.Refresh()`, the
  same way saving in VS Code or Rider does through Unity's focus-driven refresh.
- **Attach link** — a header button copies a `tmux new-session -A` command to the
  clipboard that opens a terminal UI on the same running server from any terminal on this
  machine. It is a copy, never an execution; Mortise runs nothing from that button.
- **Terminal UI** — a button that opens a second UI on the same server directly, in
  Terminal.app, for watching what the grid model is actually being sent.
- **Debug mode** — an EditorPrefs toggle that also opens a Terminal window tailing the
  headless process's stderr, so a broken `init.lua` or a plugin failing at startup is
  visible as it happens. The log is written either way; the settings panel shows its path
  and a Reveal button.
- **File tabs** — a tab per open file under the header, mirroring Neovim's buffer list.
  Click to switch, × or middle-click to close (`:bd`, never forced); ● marks unsaved.
- **Terminal** — a header button that shows or hides a shell in a split at the bottom of
  the grid (Neovim's `:terminal`; `Ctrl-\ Ctrl-n` leaves Terminal mode). Hiding it keeps
  the shell running.
- **Mode indicator** — 📜 in Insert mode, 🧭 in Normal mode; click to flip between them.
- **Markdown Preview** — a header toggle, enabled on Markdown buffers, that shows the
  buffer rendered in place of its source, unsaved edits included. Read-only; toggle it off
  to edit. Images appear as links, and a relative link to another file opens it in Neovim.

## Install

In the target project's `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.patriondigital.mortise": "https://github.com/PatrionDigital/Mortise.git#v0.4.0"
  }
}
```

Or **Window → Package Manager → + → Install package from git URL**.

The `nvim` binary needs to be on the machine — Homebrew's `/opt/homebrew/bin` is searched
automatically, and the Settings panel has a field to override the resolved path if `nvim`
lives somewhere else.

Then, in **Unity → Settings → External Tools → External Script Editor**, choose
**Mortise (Neovim)**. That preference lives in the user's `kScriptsDefaultApp` pref, not in
the project, so it is a per-machine choice like any other editor selection.

## Two things worth knowing

### One long-lived server per project

The socket is `/tmp/nvim-<name>.sock`, where `<name>` is the project folder's basename with
every character outside `[A-Za-z0-9_-]` replaced by `-`. This is the same contract a
`unitydev` tmux session uses, kept on purpose: whichever starts first — a Neovim launched
by hand in tmux, or one the Editor spawns — the other adopts it. Opening the window, or
opening a file through the editor link, checks the socket first and only spawns a new
server when nothing answers. A server Mortise adopted is never killed by Mortise; a server
Mortise spawned is asked to quit (`qa`, not `qa!`) when the Editor quits or Stop is
pressed, so unsaved buffers make it refuse and stay running rather than lose an edit.

### Unity's menu shortcuts win

Cmd+S, Cmd+Z, Cmd+W and the rest of Unity's global menu shortcuts are dispatched before the
window sees the key, and Mortise does not intercept them. Save inside the window is `:w`,
not Cmd+S. This is listed under Known limitations, not worked around.

The header's **File** menu offers the same commands by mouse — New (`:enew`), Save (`:w`),
Save All (`:wa`), Close (`:bd`) and Close Others. Each runs the plain command, never the
`!` form, so a refusal such as unsaved changes is Neovim's own error in the grid.

## Known limitations

- macOS only for Debug mode and the Terminal UI button; the core is POSIX-agnostic but
  only macOS is exercised.
- Unity's menu shortcuts take precedence over the grid while the window is focused.
- No IME composition; no `ext_popupmenu`/`ext_cmdline`/`ext_multigrid`; no LSP or DAP; no
  `.csproj` generation.
- Two attached UIs (the window plus a Terminal UI or a tmux attach) share the smaller grid
  size.
- Undercurl is drawn as underline; strikethrough is honoured; blend is ignored.
- The socket name is the project folder's basename only, so two projects with the same
  basename under different parents share one socket: `~/a/Game` and `~/b/Game` both resolve
  to `/tmp/nvim-Game.sock`, and whichever opens Mortise second adopts the first's server.
- A project name with no `[A-Za-z0-9_-]` characters at all (an all-non-ASCII name, for
  example) collapses to all dashes, so distinct such names can collide on the same socket
  too.

## Running the tests

Mortise's tests run from a host Unity project that lists the package in `testables`:

```json
{ "testables": ["com.patriondigital.mortise"] }
```

Then, via the Test Runner or:

```
unity test <host-project-path> --mode EditMode --output <results-file>
```

`unity test` exits **0** even when the run aborted on a compile error, leaving the
previous results file in place — so watch the test count in the output file move, don't
trust the exit code alone.

## License

MIT — see `LICENSE.md`.
