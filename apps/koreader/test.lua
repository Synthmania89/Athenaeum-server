--[[
Tries the plugin without KOReader: its screens are make-believe, its server is a real one.
  luajit apps/koreader/test.lua http://127.0.0.1:8310 name password file.epub
Needs lua-cjson and lua-socket.
]]
local address, name, password, file = arg[1], arg[2], arg[3], arg[4]
local json = require("cjson")
local function decode(t) local v = json.decode(t); local function clean(x) if type(x) ~= "table" then return x end for k, y in pairs(x) do if y == json.null then x[k] = nil else clean(y) end end return x end; return clean(v) end
local function shell(c) local p = io.popen(c); local r = p:read("*a"); p:close(); return r end
local shown, G = {}, {}
local function widget(kind) return { new = function(_, o) o = o or {}; o.kind = kind; o.onShowKeyboard = function() end; o.getFields = function(s) return s.answers end; return o end } end
local UIManager = { show = function(_, w) shown[#shown + 1] = w end, close = function() end, scheduleIn = function(_, _, f) f() end, setDirty = function() end, getTopmostVisibleWidget = function() end }
local fake = {
    ["ui/widget/confirmbox"] = widget("confirm"), ["ui/widget/infomessage"] = widget("say"), ["ui/widget/inputdialog"] = widget("input"), ["ui/widget/menu"] = widget("menu"), ["ui/widget/multiinputdialog"] = widget("fields"), ["ui/uimanager"] = UIManager,
    ["datastorage"] = { getSettingsDir = function() return "/tmp" end, getDataDir = function() return "/tmp" end }, ["dispatcher"] = { registerAction = function() end }, ["ui/event"] = { new = function(_, n, ...) return { name = n, args = { ... } } end },
    ["json"] = { encode = json.encode, decode = decode }, ["luasettings"] = { open = function() return { readSetting = function() end, saveSetting = function() end, flush = function() end } end }, ["ui/network/manager"] = { runWhenOnline = function(_, f) f() end, isConnected = function() return true end },
    ["ui/widget/container/widgetcontainer"] = { extend = function(_, o) o.__index = o; function o:new(x) return setmetatable(x, o) end; return o end }, ["libs/libkoreader-lfs"] = { attributes = function(p) local f = io.open(p); if f then f:close(); return "file" end end },
    ["logger"] = { info = print }, ["ffi/sha2"] = { md5 = function(s) local f = io.open("/tmp/ath-md5", "w"); f:write(s); f:close(); return shell("md5sum /tmp/ath-md5"):match("^%x+") end }, ["socketutil"] = { set_timeout = function() end, reset_timeout = function() end, FILE_BLOCK_TIMEOUT = 15, FILE_TOTAL_TIMEOUT = 60 },
    ["util"] = { trim = function(s) return (s:gsub("^%s+", ""):gsub("%s+$", "")) end, urlEncode = function(s) return (s:gsub("[^%w]", function(c) return string.format("%%%02X", c:byte()) end)) end, getSafeFilename = function(s) return (s:gsub("[/\\:]", "_")) end }, ["device"] = { model = "Test" },
}
for k, v in pairs(fake) do package.preload[k] = function() return v end end
G_reader_settings = { readSetting = function(_, k) return k == "home_dir" and "/tmp" or k == "language" and "en" or nil end }

-- The digest of KOReader: twelve pieces of the file.
local function digest(path) local f = io.open(path, "rb"); local o = io.open("/tmp/ath-pieces", "wb"); for i = -1, 10 do f:seek("set", i < 0 and 0 or 1024 * 4 ^ i); local s = f:read(1024); if not s then break end; o:write(s) end; f:close(); o:close(); return shell("md5sum /tmp/ath-pieces"):match("^%x+") end
local kept = { partial_md5_checksum = digest(file), summary = { status = "reading", rating = 4 } }
local place = { percent = .31, at = "/body/DocFragment[4]/body/p[2]/text().12" }
local notes = { { datetime = os.date("%Y-%m-%d %H:%M:%S"), drawer = "underscore", color = "blue", text = "nothing so very remarkable", note = "From KOReader", chapter = "Two", page = "/body/DocFragment[2]/body/p[3]/text().10", pos0 = "/body/DocFragment[2]/body/p[3]/text().10", pos1 = "/body/DocFragment[2]/body/p[3]/text().36", pageno = 12 } }
local events = {}
local ui = {
    menu = { registerToMainMenu = function() end }, document = { file = file, getPageCount = function() return 200 end, getPageFromXPointer = function(_, p) return tonumber(p:match("DocFragment%[(%d+)")) * 10 end }, doc_settings = { readSetting = function(_, k) return kept[k] end, saveSetting = function(_, k, v) kept[k] = v end },
    rolling = { getLastPercent = function() return place.percent end, getLastProgress = function() return place.at end }, annotation = { annotations = notes }, handleEvent = function(_, e) events[#events + 1] = e.name end,
}
local Plugin = dofile("apps/koreader/athenaeum.koplugin/main.lua"); local p = Plugin:new{ ui = ui }; p:init()
local said = function() local w = shown[#shown]; return w and (w.kind .. ": " .. tostring(w.text or w.title)) end

p.set.address, p.set.username = address, name
p:connect(); local d = shown[#shown]; d.answers = { address, name, password }; d.buttons[1][2].callback(); print("connect", said()); assert(p:ready())
p.set.key = "0"; p:sync(); print("wrong", said()); p.set.key = fake["ffi/sha2"].md5(password)
local since = os.time() - 4000; p.pages = function() return { { since, 60, 1, 200 }, { since + 60, 50, 2, 200 }, { since + 1500, 45, 3, 200 } } end
p:sync(); print("sync", said(), "notes", #notes, "stars", kept.summary.rating); for _, n in ipairs(notes) do print("  ", n.pageno, n.color, n.drawer, n.text, n.note or "", n.athenaeum or "own") end
p.pages = function() return {} end; local n = #notes; p:sync(); print("again", said(), #notes == n and "nothing twice" or "TWICE")
for i, a in ipairs(notes) do if not a.athenaeum then table.remove(notes, i); break end end
p:sync(); print("one taken away here", said(), #notes)
kept.athenaeum.moved = os.time() - 90000; place.percent = .02; p:sync(); print("read further elsewhere", said())
p:shelves(); local m = shown[#shown]; for _, i in ipairs(m.item_table) do io.write(i.text, " ", i.mandatory or "", " | ") end; print()
m.item_table[3].run(); m = shown[#shown]; print("books", #m.item_table, m.item_table[1].text, m.item_table[1].mandatory); p:books("alice", "q=alice"); m = shown[#shown]; print("search", #m.item_table, m.item_table[1].text)
m.item_table[1].run(); d = shown[#shown]; if d.ok_text == "Download" then d.ok_callback() end; print("download", said())
