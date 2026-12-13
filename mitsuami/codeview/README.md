# The code view

SourceGit's code view is an embedded [bemtvi](https://github.com/bemtvi/bemtvi). Its
features are Lua plugins here, so they live and change with the port.

- `editor/` is the editor's whole config (the editor's `configDir`). Plugins are under
  `editor/pack/sourcegit/start/`, and load by themselves. It runs in bemtvi's single-file lockdown with no file
  (`MIMI_EDITOR_CREATE_VIEWS_ONLY_BIT_BTV`): no user config or shada, no plugin manager, language
  servers or commands that run code, and no file opens. A plugin shows a view, with
  `view:mount({ here = true })`. The port copies it next to the app
  as `codeview-editor/`, without the specs.
- The editor is bemtvi's `MIMI_BTV_editor`, an extension of mitsuami's C API. An extension
  has to be in mitsuami's library, as two copies of mitsuami in one process would be two cores,
  so this crate (`src/lib.rs`) is the port's libmitsuami: the core, the platform's extensions,
  extras and the editor, listed together. It knows no feature and exports nothing of its own.
- `../Interop/MimiBtvEditor.g.cs` is the extension's raw C# layer, which mitsuamia's generator
  writes from bemtvi's registry fragment (see the port's README); `../Interop/Editor.cs` puts
  it on Mitsuamia's node, events and tasks.
- `../Views/CodeView.cs` is the code view: it runs a plugin as the editor's Lua
  (`require(module)[function](json)`) and hears what plugins `btv.host.send`; `CodeView.DiffJson` makes what `sourcegit-diff`
  takes.
- `fixtures/` has what the app sends, for the specs and the command below.

`init.lua` sets `cmdheight` to 0: the panes take the command line's idle row, and bemtvi draws
the line over them for a `:` command, a prompt (go to line) or a message.

## One editor per pane

A pane (`CodePane`) keeps its editor from one file to the next, and hides it for what isn't
text (an image, a binary), so switching files doesn't start an editor each time. Windows
each have their own. An editor only hears of its own grammar installs, so `CodeView` passes
`grammar_ready` on to the others (`sourcegit-grammars`' `ready`).

## A file

`sourcegit-file` shows a revision's file (the commit's Files tab, a file's history): its
text in a view with its filetype, so the editor highlights it itself, with no copying.

## Blame

`sourcegit-blame` is a file's view with a hash, author and time heading each run of a
commit's lines, in `gutter_text`. That column isn't clickable, so a click selects the
line: every line of its commit lights up, the footer names it, and its buttons, or <CR> and
`gb`, go to the commit or blame the file there. Upstream's click and Ctrl-click on its
margin do those two.

## The diff

The port always asks git for the whole file as context (upstream's `UseFullTextDiff`,
forced on in `Program.cs`), so `sourcegit-diff` has both versions from one call, which
agrees with git's whitespace and CRLF options:

- **Layouts:** unified and side by side are two layouts of the same lines. Context lines
  and "show all" rebuild them with no call to git (`layout`).
- **Colours:** each version is parsed whole, off-buffer (`btv.treesitter.highlight`), and
  the spans are copied onto its lines. Hunks aren't code a grammar can read. bemtvi's
  parse has a 50 ms deadline, so a version past about 350 KB shows plain, and above
  `max_colored_bytes` it isn't tried. The changed characters show `DiffText` alone: bemtvi
  paints one group per cell.
- **Scroll lock:** panes have the same rows, with filler where one side has fewer.

Every change has a faint tint. The one the cursor is in has a stronger one, with a very subtle
grey on its empty rows, as the merge editor's current conflict does, since the toolbar's buttons
leave the editor with no cursor to show it. Going to a change puts it at the top of the panes, as
`zt`. A file's history passes a `place` with each revision, here and in `sourcegit-file`: each
comes back where it was left while the window lives, and a new one starts at the top of the file.

The diff view's toolbar is upstream's: first, previous, next and last change with where
the cursor is among them, context, all lines, syntax, word wrap (with one pane), hidden
symbols, side by side, ignoring whitespace and the merge tool. Only ignoring whitespace asks
git again. Upstream's shortcuts for them (Ctrl+Alt+Up…) aren't ported.

A local change's Stage, Unstage and Discard are in the editor's right-click menu
(`btv.contextmenu`), and on `gs`, `gu` and `gx`. They act on what's selected, or the run of
changes under the cursor. The app says which it can do (`actions`, with its labels, so
they're translated), the plugin says which lines (`chunk`), and
`DiffView.ApplyChunk` makes upstream's patch of them for `git apply`. The diff then shows
again with the same path, which keeps the cursor where it was.

The menu is hard to find, so a diff with `actions` shows a float at the top right saying so.
The first mouse click, anywhere, ends it for as long as that editor lives. It's a `btv.view`
float, not `btv.ui.float`, which has no top-right placement. Its sentences are English; the
labels in them are the app's.

## The merge editor

`sourcegit-conflict` shows a conflicted file's two sides over the result, in three panes of one
editor that line up row for row and scroll together. `MergeEditor.cs` owns the window and uses
upstream's `MergeConflictEditor` as is: it parses the file, holds what's chosen, and saves. Each
choice makes it give new lines, which `show` puts in the panes, keeping the cursor.

Upstream floats buttons over the chunk under the pointer. Nothing native may draw over the
editor, so the choices are native buttons above it, which act on the conflict the cursor is in
(`conflict_at`), the right-click menu, and keys: `gm` mine, `gt` theirs, `gb` and `gB` both,
`gu` undo, `]c` and `[c` to move. The result isn't edited by hand, as upstream's isn't.
Closing the window asks first once something's been chosen (its `Closing` event).

Mine's lines are signed `-` on a faint red and theirs `+` on a faint green. In the conflict the
cursor is in those are stronger, and its markers and empty rows have a very subtle grey: a click on
the toolbar leaves the editor with no cursor to show it. Other rows have no background.

Going to a conflict puts it at the top of the panes, as `zt`.

Each pane is parsed for colours as a file of its own, without the markers and filler. The
result with a conflict open holds both sides, so its colours there are only as good as the
grammar's recovery.

## The commit message

`sourcegit-message` edits a commit message, in the local changes' box and the interactive
rebase's sheet (`MessageEditor`). This editor is locked to one file (the views-only preset
given a `file`), an empty `COMMIT_EDITMSG` in a temporary directory of its own, as an editor
that edits needs a file. The app owns the
text: what's typed goes to it with each key, and its changes (a template, a commit clearing it)
replace the buffer. Each text the app sends has a revision, and what was typed on an older one
is dropped. So nothing reads the file, `<C-s>` stays freed, and the buffer is never modified,
so `:q` doesn't ask; it starts a new editor on the same text.

The buffer's filetype is `gitcommit`, set by the plugin, so `sourcegit-grammars` installs that
grammar if the preference is on, and the editor colours it. The editor takes every key, so the
page's shortcuts (commit, stage all…) are the plugin's maps, sent as `message_action`.

The box has no bars or numbers, whatever the preferences say (`dress`). Tab types a tab here,
so it doesn't move focus out of the box. The stash, tag and branch description fields are still
native text areas.

## Go to line

Upstream's Ctrl+G (Cmd+G on macOS), in every mode, over modeless's find next: `sourcegit-settings`
asks for a line in a `btv.ui.input` prompt with its range, as upstream's bar does, and goes there
on Return, the line in the middle of the view and flashed for 800 ms. Upstream's jumps as the
number is typed; `btv.ui.input` says nothing until Return. `init.lua` lists the plugins it goes
through, each with `line_range()` and `go_to_line(n)`: a file and blame go by the file's lines, a
diff by the new version's (to the next line showing if the context hides it), the merge editor by
the row, as the panes line up. A plugin has no range until its show has placed the cursor, which
would undo the jump. Upstream's diff toolbar button isn't ported: a click on a native button leaves
the keys on it, and mitsuamia can't give them to the editor.

## Preferences

Preferences' Code View page sets the mode (modeless, vim, helix), font, size, colorscheme,
tab width and relative line numbers. Modeless has no Normal mode, read-only buffers included, so the plugins bind their keys in its
`modeless` layer too. `sourcegit-settings` frees its chords for what a code view doesn't have
(`<C-w>` would close the view showing, and `<C-s>`, `<C-p>` and the buffer keys have nothing to
act on). `CodeView` sends them to `sourcegit-settings` as each editor starts and
as they change. In a diff, relative numbers go beside the file's old and new ones.

"Fetch and build syntax highlighting" is off by default, as it downloads code to build:
`sourcegit-grammars` then runs `:TSInstall` for a language with no grammar, as a diff in it
shows, and the diff takes its colours when the grammar is ready. Grammars go in bemtvi's data directory, shared with the user's own bemtvi. The first
install also downloads bemtvi's pinned Zig compiler. The app remembers what it tried, so
a failure isn't retried for every file until the next launch.

## Trying a plugin by hand

In a terminal, with no app around it:

```sh
BEMTVI_CONFIG=editor cargo run --manifest-path ../../../bemtvi/Cargo.toml -p bemtvi
:SourceGitDiff fixtures/edit.json
```

The whole port on this library: `./run-port.sh [repository]`.

## Tests

`./test.sh` runs them all, without opening a window on the desktop (Linux, with
`gtk4-broadwayd`):

- `editor/pack/sourcegit/start/<plugin>/test/*_spec.lua`, on a real editor
  (`bemtvi --test-plugin <plugin>`): what a plugin shows, and its keys;
- `../tests/`, the port's C# in the app, on a private Broadway display (GTK's in-memory one),
  with this library, the real editor and real git in temporary repositories, and temporary preferences: what `ApplyChunk` does
  to the index and the file; a change from git through `DiffJson`, the plugin and back to
  `git apply`; the toolbar; a pane keeping its editor; the blame window; the merge editor; the
  commit message. They press the app's buttons and close its windows through mitsuami's
  testing extension (`MIMI_ROP_testing`), as assistive technology and the user would. An
  argument to it runs the tests with that in their name.

## Adding a plugin

Add `editor/pack/sourcegit/start/<name>/`, with `lua/<name>/init.lua`, specs and a
fixture, and call it with `CodeView.CallPlugin` (`require(module)[function](json)`).

## What belongs in bemtvi

What a plugin or the editor's extension would have to work around goes in bemtvi instead
(the `../../../bemtvi` checkout, on its branch, not `main`), with its tests and docs: the views-only
lockdown, `mount{ here }`, Lua calls that answer what a promise settles to, and the editor as an
extension of mitsuami's C API (`MIMI_BTV_editor`) all came from here.

## Dependencies

`../mitsuami`, `../mitsuami-extras` and `../bemtvi` are sibling checkouts, as `edge.yml` makes
them, each on the branch its C API is on until it's released (mitsuami `c-api`, extras
`c-header`, bemtvi `mimi-editor-extension`). The `[patch]` sections in `Cargo.toml` are what
keep one mitsuami: bemtvi and extras take it from mitsuami's c-api branch, and both build
against the sibling here.
