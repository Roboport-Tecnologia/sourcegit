local file = require("sourcegit-file")
local expect = btv.test.expect

local function shown(t, path, text)
  file.show({ path = path, text = text })
  t:wait_for(function()
    return btv.bo[0].buftype ~= "" and btv.wo[0].number
  end, { message = "the file never showed" })
end

btv.test.describe("sourcegit-file", function()
  btv.test.before_each(function()
    file.close()
    file.on_language = function(_) end
    btv.o.relativenumber = false
  end)

  btv.test.it("shows the text, line for line", function(t)
    shown(t, "a.txt", "one\n\nthree\n")
    expect(t:lines()).to_equal({ "one", "", "three" })
  end)

  btv.test.it("keeps a last line with no newline", function(t)
    shown(t, "a.txt", "one\ntwo")
    expect(t:lines()).to_equal({ "one", "two" })
  end)

  btv.test.it("shows a CRLF file without its carriage returns", function(t)
    shown(t, "a.txt", "one\r\ntwo\r\n")
    expect(t:lines()).to_equal({ "one", "two" })
  end)

  btv.test.it("shows an empty file", function(t)
    shown(t, "a.txt", "")
    expect(t:lines()).to_equal({ "" })
  end)

  btv.test.it("takes its language from its name", function(t)
    shown(t, "src/app.rs", "fn main() {}\n")
    t:wait_for(function()
      return btv.bo[0].filetype == "rust"
    end, { message = "no filetype" })
  end)

  btv.test.describe("with a place to remember", function()
    local text = {}
    for i = 1, 300 do
      text[i] = "line " .. i
    end
    text = table.concat(text, "\n") .. "\n"

    local function view()
      return btv.win.call(btv.win.current(), btv.win.saveview)
    end

    local function revision(t, key)
      local before = t:lines()[1]
      file.show({ path = "a.txt", text = key .. "\n" .. text, place = key })
      t:wait_for(function()
        return t:lines()[1] == key and t:lines()[1] ~= before and btv.wo[0].number
      end, { message = "it never showed: " .. key })
      t:sleep(20)
    end

    btv.test.before_each(function()
      file.forget_places()
    end)

    btv.test.it("starts at the top, and comes back where it was", function(t)
      revision(t, "a")
      btv.win.set_cursor(btv.win.current(), 100, 0)
      btv.win.set_topline(btv.win.current(), 90)
      t:wait_for(function()
        return view().topline == 90
      end, { message = "never scrolled" })
      revision(t, "b")
      t:wait_for(function()
        return btv.line(".") == 1 and view().topline == 1
      end, { message = "it kept the last one's place" })
      revision(t, "a")
      t:wait_for(function()
        return btv.line(".") == 100 and view().topline == 90
      end, { message = "it lost its place" })
    end)
  end)

  btv.test.it("is read-only", function(t)
    shown(t, "a.txt", "one\n")
    t:feed("ix<Esc>")
    expect(t:lines()).to_equal({ "one" })
  end)

  btv.test.it("numbers its lines, relative when asked", function(t)
    shown(t, "a.txt", "one\n")
    expect(btv.wo[0].number).to_be(true)
    expect(btv.wo[0].relativenumber).to_be(false)
    file.close()
    btv.o.relativenumber = true
    shown(t, "a.txt", "one\n")
    expect(btv.wo[0].relativenumber).to_be(true)
  end)

  btv.test.it("replaces the file showing, its language too, from the top", function(t)
    shown(t, "src/app.rs", "a\nb\nc\nd\n")
    t:feed("G")
    file.show({ path = "notes.nonesuch", text = "only\n" })
    t:wait_for(function()
      return t:lines()[1] == "only" and btv.bo[0].filetype == ""
    end, { message = "the last file's language stayed" })
    expect(t:cursor()[1]).to_be(1)
  end)

  btv.test.it("leaves no empty tab beside it", function(t)
    shown(t, "a.txt", "one\n")
    expect(#btv.tabpage.list()).to_be(1)
  end)

  btv.test.it("shows again after the user closed it", function(t)
    shown(t, "a.txt", "one\n")
    t:cmd("close")
    file.show({ path = "b.txt", text = "two\n" })
    t:wait_for(function()
      return t:lines()[1] == "two"
    end, { message = "the file never showed" })
  end)

  btv.test.it("tells who asked about the language, if it has one", function(t)
    local told = {}
    file.on_language = function(lang)
      told[#told + 1] = lang
    end
    shown(t, "src/app.rs", "x\n")
    file.show({ path = "notes.nonesuch", text = "y\n" })
    expect(told).to_equal({ "rust" })
  end)

  btv.test.it("refuses what it doesn't understand, naming it", function()
    expect(function()
      file.show({ path = "a" })
    end).to_error("no text")
    expect(function()
      file.show({ text = "a" })
    end).to_error("no path")
  end)
end)

btv.test.describe("sourcegit-file's go to line", function()
  btv.test.before_each(function()
    file.close()
    file.on_language = function(_) end
  end)

  local function numbered(n)
    local out = {}
    for i = 1, n do
      out[i] = "line " .. i
    end
    return table.concat(out, "\n") .. "\n"
  end

  -- Shown, and on screen with its cursor placed: what go to line waits for.
  local function on_screen(t, n)
    shown(t, "a.txt", numbered(n))
    t:wait_for(function()
      return file.line_range() == n
    end, { message = "go to line never had the file's lines" })
  end

  btv.test.it("says how many lines the file has while it shows, and none after", function(t)
    on_screen(t, 200)
    file.close()
    t:wait_for(function()
      return file.line_range() == nil
    end, { message = "a closed file still had lines" })
  end)

  btv.test.it("goes to the line, in the middle of the view", function(t)
    on_screen(t, 200)
    local win, row = file.go_to_line(150)
    expect(win).to_equal(btv.win.current())
    expect(row).to_equal(150)
    t:wait_for(function()
      return t:cursor()[1] == 150
    end, { message = "the cursor stayed on " .. t:cursor()[1] })
    local view = btv.win.call(win, btv.win.saveview)
    expect(view.topline).to_equal(150 - math.floor(btv.win.height(win) / 2))
    expect(t:lines()[t:cursor()[1]]).to_equal("line 150")
  end)

  btv.test.it("goes to the first line from far down", function(t)
    on_screen(t, 200)
    file.go_to_line(180)
    t:wait_for(function()
      return t:cursor()[1] == 180
    end)
    file.go_to_line(1)
    t:wait_for(function()
      return t:cursor()[1] == 1 and btv.win.call(btv.win.current(), btv.win.saveview).topline == 1
    end, { message = "not back at the top" })
  end)
end)
