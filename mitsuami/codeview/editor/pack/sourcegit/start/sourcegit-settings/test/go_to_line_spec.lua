local settings = require("sourcegit-settings")
local expect = btv.test.expect

settings.setup()

local ns = btv.ns.create("sourcegit-goto-line")
local LINES = {}
for i = 1, 30 do
  LINES[i] = "line " .. i
end

-- A view the go to line goes through, as the plugins are: `last` lines, or nil for none
-- showing. It goes nowhere itself, and says where it was asked to go.
local function target(last)
  local t = { asked = {} }
  t.line_range = function()
    return last
  end
  t.go_to_line = function(n)
    t.asked[#t.asked + 1] = n
    return btv.win.current(), n
  end
  return t
end

local function ready(t)
  btv.buf.set_lines(0, 0, -1, true, LINES)
  t:wait_for(function()
    return t:lines()[30] == "line 30"
  end)
end

-- The command line as drawn, without the space it's drawn with round it.
local function cmdline(t)
  return (t:cmdline() or ""):match("^%s*(.-)%s*$")
end

local function prompt(t, want)
  t:wait_for(function()
    return cmdline(t) == want:match("^%s*(.-)%s*$")
  end, { message = "the prompt was: " .. tostring(t:cmdline()) })
end

btv.test.describe("sourcegit-settings' go to line", function()
  btv.test.before_each(function()
    settings.apply({ mode = "vim", labels = { go_to_line = "Go to Line", range = "Ln {0} - {1}" } })
  end)

  -- Helix last: the reset after it can leave modeless off in the next test.
  for _, mode in ipairs({ "vim", "modeless", "helix" }) do
    btv.test.it("Ctrl+G asks for a line in " .. mode .. " mode, and goes there on Return", function(t)
      ready(t)
      local view = target(30)
      settings.targets = { view }
      settings.apply({ mode = mode })
      t:feed("<C-g>")
      prompt(t, "Go to Line (Ln 1 - 30): ")
      t:feed("12<CR>")
      t:wait_for(function()
        return view.asked[1] == 12
      end)
      expect(#view.asked).to_equal(1)
    end)
  end

  btv.test.it("Cmd+G asks too, as on a Mac", function(t)
    ready(t)
    local view = target(30)
    settings.targets = { view }
    t:feed("<D-g>")
    prompt(t, "Go to Line (Ln 1 - 30): ")
    t:feed("3<CR>")
    t:wait_for(function()
      return view.asked[1] == 3
    end)
  end)

  btv.test.it("goes to the last line for one past it", function(t)
    ready(t)
    local view = target(30)
    settings.targets = { view }
    t:feed("<C-g>")
    prompt(t, "Go to Line (Ln 1 - 30): ")
    t:feed("99<CR>")
    t:wait_for(function()
      return view.asked[1] == 30
    end)
  end)

  btv.test.it("goes nowhere on Escape, or for what isn't a line", function(t)
    ready(t)
    local view = target(30)
    settings.targets = { view }
    for _, keys in ipairs({ "5<Esc>", "abc<CR>", "0<CR>", "2.5<CR>", "<CR>" }) do
      t:feed("<C-g>")
      prompt(t, "Go to Line (Ln 1 - 30): ")
      t:feed(keys)
      t:wait_for(function()
        return not cmdline(t):find("Go to Line", 1, true)
      end)
    end
    -- One that does, so the ones before had their chance to.
    t:feed("<C-g>")
    prompt(t, "Go to Line (Ln 1 - 30): ")
    t:feed("7<CR>")
    t:wait_for(function()
      return #view.asked > 0
    end)
    expect(view.asked).to_equal({ 7 })
  end)

  btv.test.it("goes through the view showing, the first with lines", function(t)
    ready(t)
    local hidden, showing = target(nil), target(20)
    settings.targets = { hidden, showing }
    t:feed("<C-g>")
    prompt(t, "Go to Line (Ln 1 - 20): ")
    t:feed("4<CR>")
    t:wait_for(function()
      return showing.asked[1] == 4
    end)
    expect(#hidden.asked).to_equal(0)
  end)

  btv.test.it("asks nothing with nothing showing", function(t)
    ready(t)
    settings.targets = { target(nil), target(0) }
    t:feed("<C-g>")
    t:feed("5")
    expect(cmdline(t):find("Ln", 1, true)).to_be(nil)
    expect(t:lines()[1]).to_equal("line 1")
  end)

  btv.test.it("asks in the app's words", function(t)
    ready(t)
    settings.targets = { target(30) }
    settings.apply({ labels = { go_to_line = "Ir para a linha", range = "Linha {0} a {1}" } })
    t:feed("<C-g>")
    prompt(t, "Ir para a linha (Linha 1 a 30): ")
    t:feed("<Esc>")
  end)

  btv.test.it("refuses a label it doesn't know", function()
    expect(function()
      settings.apply({ labels = { title = "x" } })
    end).to_error("bad label: title")
  end)

  btv.test.it("flashes the line it went to, then not", function(t)
    ready(t)
    settings.targets = { target(30) }
    t:feed("<C-g>")
    prompt(t, "Go to Line (Ln 1 - 30): ")
    t:feed("9<CR>")
    local function flashed()
      local rows = {}
      for _, mark in ipairs(btv.buf.extmarks(0, ns, 0, -1)) do
        rows[#rows + 1] = mark[2]
      end
      return rows
    end
    t:wait_for(function()
      return #flashed() > 0
    end)
    expect(flashed()).to_equal({ 8 })
    t:wait_for(function()
      return #flashed() == 0
    end, { tries = 300, interval = 10, message = "the flash stayed" })
  end)
end)
