-- The port's Code View preferences, on the editor. They apply as they change, to the
-- diff showing too. Only what `spec` has changes.

local M = {}

local MODES = { vim = true, modeless = true, helix = true }

-- Modeless chords for what a code view doesn't have: its one view is what it shows, and it
-- saves and opens nothing. `<C-w>` would close the view and leave the pane empty.
local FREED = { "<C-w>", "<D-w>", "<C-s>", "<D-s>", "<C-p>", "<D-p>", "<C-Tab>", "<C-S-Tab>" }

-- Upstream's go to line, on Ctrl+G (Cmd+G): what's showing says how far its lines go and
-- goes there. Each target is { line_range = fn() -> last line or nil, go_to_line = fn(n) ->
-- win, row }; the first with a range is the one showing. `init.lua` lists them.
M.targets = {}

-- What the prompt says, in the app's language: `apply({ labels = ... })`.
local labels = { go_to_line = "Go to Line", range = "Ln {0} - {1}" }

local ns_flash = btv.ns.create("sourcegit-goto-line")
local flash_timer

-- Upstream's flash: the accent at 35% over the line for 800 ms. A theme can set it itself.
local function flash_colour()
  local p = btv.hl.palette()
  btv.hl.fallback("SourceGitGotoLine", { bg = btv.hl.blend(p.blue, p.bg, 0.35) })
end

local function flash(win, row)
  local buf = btv.win.buf(win)
  if flash_timer then
    flash_timer:stop()
  end
  for _, other in ipairs(btv.buf.list()) do
    btv.buf.clear_namespace(other, ns_flash, 0, -1)
  end
  btv.buf.set_extmark(buf, ns_flash, row - 1, 0, {
    line_hl_group = "SourceGitGotoLine",
    priority = 200,
  })
  flash_timer = btv.timer(function()
    flash_timer = nil
    if btv.buf.is_valid(buf) then
      btv.buf.clear_namespace(buf, ns_flash, 0, -1)
    end
  end, 800)
end

-- Asks for a line, `Ln 1 - last`, and goes there on Return: past the last, to the last.
-- Escape, or what isn't a line number, goes nowhere. Also the app's call, for the diff's
-- toolbar.
function M.go_to_line()
  for _, target in ipairs(M.targets) do
    local last = target.line_range()
    if last and last > 0 then
      local range = labels.range:gsub("{0}", "1"):gsub("{1}", tostring(last))
      local asked = btv.ui.input({ prompt = labels.go_to_line .. " (" .. range .. "): " })
      return asked:next(function(text)
        local n = math.tointeger(tonumber(text and text:match("^%s*(.-)%s*$")))
        if n and n >= 1 then
          local win, row = target.go_to_line(math.min(n, last))
          if win then
            flash(win, row)
          end
        end
      end)
    end
  end
end

-- Centres `row` in `win` with the cursor on it, as upstream's scroll to a line: for targets.
function M.centre(win, row)
  -- The cursor first, as a cursor out of its view scrolls the view back to it.
  btv.win.set_cursor(win, row, 0)
  btv.win.set_topline(win, math.max(1, row - math.floor(btv.win.height(win) / 2)))
end

function M.setup()
  for _, key in ipairs(FREED) do
    btv.keymap.set("modeless", key, function() end, { desc = "sourcegit-settings: nothing here" })
  end
  -- Over modeless's find next, as upstream's views have it.
  for _, mode in ipairs({ "n", "helix", "modeless" }) do
    for _, key in ipairs({ "<C-g>", "<D-g>" }) do
      btv.keymap.set(mode, key, M.go_to_line, { desc = "sourcegit-settings: go to line" })
    end
  end
  flash_colour()
  btv.on("ColorScheme", flash_colour)
end

local function set_mode(mode)
  assert(MODES[mode], "sourcegit-settings: unknown mode: " .. tostring(mode))
  btv.helix.disable()
  btv.o.modeless = mode == "modeless"
  if mode == "helix" then
    btv.helix.enable()
  end
end

-- `size` goes in points, in halves too. No font: the platform's monospace one.
local function set_font(font, size)
  local family, current = font, btv.o.guifont:match(":h([%d.]+)$")
  if family == nil then
    family = btv.o.guifont:gsub(":h[%d.]+$", "")
  end
  size = size or tonumber(current)
  btv.o.guifont = family .. (size and string.format(":h%g", size) or "")
end

-- 'tabstop' is each buffer's: the global only reaches buffers made later.
local function set_tab_width(width)
  assert(
    math.type(width) == "integer" and width > 0,
    "sourcegit-settings: bad tab width: " .. tostring(width)
  )
  btv.o.tabstop = width
  btv.o.shiftwidth = width
  for _, buf in ipairs(btv.buf.list()) do
    btv.bo[buf].tabstop = width
    btv.bo[buf].shiftwidth = width
  end
end

-- 'relativenumber' is each window's, as 'tabstop' is each buffer's.
local function set_relative_numbers(on)
  assert(type(on) == "boolean", "sourcegit-settings: bad relative_numbers: " .. tostring(on))
  btv.o.relativenumber = on
  for _, win in ipairs(btv.win.list()) do
    btv.wo[win].relativenumber = on
  end
end

-- Applies `spec`: { mode, font, font_size, colorscheme, tab_width, relative_numbers,
-- labels = { go_to_line, range } }, each optional. `range` has `{0}` and `{1}` for the first
-- and last line.
function M.apply(spec)
  assert(type(spec) == "table", "sourcegit-settings: the settings aren't a table")
  if spec.mode ~= nil then
    set_mode(spec.mode)
  end
  if spec.font ~= nil or spec.font_size ~= nil then
    set_font(spec.font, spec.font_size)
  end
  if spec.tab_width ~= nil then
    set_tab_width(spec.tab_width)
  end
  if spec.relative_numbers ~= nil then
    set_relative_numbers(spec.relative_numbers)
  end
  if spec.colorscheme ~= nil then
    btv.cmd("colorscheme " .. spec.colorscheme)
  end
  if spec.labels ~= nil then
    assert(type(spec.labels) == "table", "sourcegit-settings: the labels aren't a table")
    for key, text in pairs(spec.labels) do
      assert(
        labels[key] and type(text) == "string",
        "sourcegit-settings: bad label: " .. tostring(key)
      )
      labels[key] = text
    end
  end
end

return M
