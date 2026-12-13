-- The code view's editor: this directory is its whole config (`Config::Dir`), and
-- plugins under pack/*/start/ load with it. It reads nobody's own config.
--
-- Plain bemtvi runs it too, with no app around it, for trying a plugin in a terminal:
--   BEMTVI_CONFIG=mitsuami/codeview/editor bemtvi
--   :SourceGitDiff mitsuami/codeview/fixtures/edit.json
--   :lua require("sourcegit-settings").apply({ mode = "helix", tab_width = 2 })
-- The preferences' default, where the editor's own is on.
btv.o.relativenumber = false
-- No idle command row: the panes take it, and it comes back over them for a `:` command, a
-- prompt (go to line) or a message.
btv.o.cmdheight = 0
local diff = require("sourcegit-diff")
local file = require("sourcegit-file")
local blame = require("sourcegit-blame")
local message = require("sourcegit-message")
local conflict = require("sourcegit-conflict")
local grammars = require("sourcegit-grammars")
local settings = require("sourcegit-settings")
settings.setup()
diff.setup()
grammars.setup()
-- Plugins are tested alone, so they meet here.
diff.on_language = grammars.ensure
file.on_language = grammars.ensure
blame.on_language = grammars.ensure
message.on_language = grammars.ensure
conflict.on_language = grammars.ensure
-- What Ctrl+G's go to line goes through, the one showing first.
settings.targets = { diff, file, blame, conflict }
grammars.on_ready = function(language)
  diff.recolor(language)
  conflict.recolor(language)
end
