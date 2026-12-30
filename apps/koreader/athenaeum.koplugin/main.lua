--[[
Athenaeum for KOReader: the shelves of the server and its books, and for the book that is open its place, its highlights and notes, the time it was read and its
stars, both ways. It speaks to /koreader/athenaeum on the server, with the name and the password of the account.
]]
local ConfirmBox = require("ui/widget/confirmbox")
local DataStorage = require("datastorage")
local Dispatcher = require("dispatcher")
local Event = require("ui/event")
local InfoMessage = require("ui/widget/infomessage")
local InputDialog = require("ui/widget/inputdialog")
local JSON = require("json")
local LuaSettings = require("luasettings")
local Menu = require("ui/widget/menu")
local MultiInputDialog = require("ui/widget/multiinputdialog")
local NetworkMgr = require("ui/network/manager")
local UIManager = require("ui/uimanager")
local WidgetContainer = require("ui/widget/container/widgetcontainer")
local http = require("socket.http")
local lfs = require("libs/libkoreader-lfs")
local logger = require("logger")
local ltn12 = require("ltn12")
local md5 = require("ffi/sha2").md5
local socket = require("socket")
local socketutil = require("socketutil")
local util = require("util")

local here = debug.getinfo(1, "S").source:match("^@(.*/)") or ""
local Core = dofile(here .. "core.lua")
local words = dofile(here .. "words.lua")
local tr = words((G_reader_settings and G_reader_settings:readSetting("language")) or "en")

local Athenaeum = WidgetContainer:extend{ name = "athenaeum", is_doc_only = false }

function Athenaeum:init()
    self.file = LuaSettings:open(DataStorage:getSettingsDir() .. "/athenaeum.lua")
    self.set = self.file:readSetting("server") or {}
    if not self.set.address then
        local ok, given = pcall(dofile, here .. "server.lua")
        if ok and type(given) == "table" then self.set.address, self.set.username = given.address, given.username end
    end
    if self.set.auto == nil then self.set.auto = true end
    self.ui.menu:registerToMainMenu(self)
    Dispatcher:registerAction("athenaeum_sync", { category = "none", event = "AthenaeumSync", title = "Athenaeum: " .. tr("Sync this book"), reader = true })
    Dispatcher:registerAction("athenaeum_books", { category = "none", event = "AthenaeumBooks", title = "Athenaeum: " .. tr("Books"), general = true })
end
function Athenaeum:keep() self.file:saveSetting("server", self.set); self.file:flush() end
function Athenaeum:ready() return self.set.address and self.set.username and self.set.key end
local function say(text, seconds) UIManager:show(InfoMessage:new{ text = text, timeout = seconds or 3 }) end

-- ------------------------------------------------------------------ the server

--- Returns what the server said, or nil and why. `file`: where to write it, for a book.
function Athenaeum:ask(method, path, body, file)
    local parts, headers, source = {}, { ["x-auth-user"] = self.set.username, ["x-auth-key"] = self.set.key, ["accept"] = "application/json" }, nil
    if body then
        local text = JSON.encode(body)
        headers["content-type"], headers["content-length"], source = "application/json", tostring(#text), ltn12.source.string(text)
    end
    local sink = ltn12.sink.table(parts)
    if file then
        local out, why = io.open(file, "wb"); if not out then return nil, why end
        sink = ltn12.sink.file(out)
    end
    socketutil:set_timeout(file and socketutil.FILE_BLOCK_TIMEOUT or 8, file and socketutil.FILE_TOTAL_TIMEOUT or 25)
    local code = socket.skip(1, http.request{ url = self.set.address:gsub("/+$", "") .. "/koreader/athenaeum" .. path, method = method, headers = headers, source = source, sink = sink })
    socketutil:reset_timeout()
    if code == 401 then return nil, tr("Wrong name or password. Save your password for KOReader in your Athenaeum profile, under Other apps.") end
    if code == 403 then return nil, tr("Your account may not download files.") end
    if code == 404 then return nil, tr("The server does not know this address, or other apps are turned off there.") end
    if code ~= 200 then logger.info("athenaeum: no answer", tostring(code)); return nil, tr("The server does not answer.") end
    if file then return true end
    local ok, answer = pcall(JSON.decode, table.concat(parts))
    if not ok then return nil, tr("The server does not answer.") end
    return answer
end

function Athenaeum:connect(after)
    local dialog
    dialog = MultiInputDialog:new{
        title = "Athenaeum",
        fields = {
            { description = tr("Address of the server"), text = self.set.address or "https://", hint = "https://books.example.com" },
            { description = tr("Name"), text = self.set.username or "" },
            { description = tr("Password"), text = "", text_type = "password" },
        },
        buttons = { {
            { text = tr("Cancel"), id = "close", callback = function() UIManager:close(dialog) end },
            { text = tr("Connect"), is_enter_default = true, callback = function()
                local f = dialog:getFields()
                NetworkMgr:runWhenOnline(function()
                    local before = { self.set.address, self.set.username, self.set.key }
                    self.set.address, self.set.username = util.trim(f[1]), util.trim(f[2])
                    -- The password itself is not kept, nor sent: only the digest that KOReader's own progress sync uses too.
                    if f[3] ~= "" then self.set.key = md5(f[3]) end
                    local hello, why = self:ask("GET", "")
                    if not hello then self.set.address, self.set.username, self.set.key = before[1], before[2], before[3]; say(why, 6); return end
                    UIManager:close(dialog); self:keep(); say(string.format(tr("Connected as %s."), hello.name))
                    if after then after() end
                end)
            end },
        } },
    }
    UIManager:show(dialog); dialog:onShowKeyboard()
end

-- ------------------------------------------------------------------ the book that is open

function Athenaeum:digest() return self.ui.doc_settings:readSetting("partial_md5_checksum") or util.partialMD5(self.ui.document.file) end

--- What the statistics of KOReader counted, page by page, since the last time.
function Athenaeum:pages(digest, since)
    local path = DataStorage:getSettingsDir() .. "/statistics.sqlite3"
    if not digest:match("^%x+$") or lfs.attributes(path, "mode") ~= "file" then return {} end
    local list = {}
    local ok, why = pcall(function()
        local db = require("lua-ljsqlite3/init").open(path, "ro")
        local r = db:exec(string.format("SELECT p.start_time, p.duration, p.page, p.total_pages FROM page_stat_data p JOIN book b ON b.id = p.id_book WHERE b.md5 = '%s' AND p.start_time > %d ORDER BY p.start_time LIMIT 5000", digest, since))
        db:close()
        if r then for i = 1, #r[1] do list[i] = { tonumber(r[1][i]), tonumber(r[2][i]), tonumber(r[3][i]), tonumber(r[4][i]) } end end
    end)
    if not ok then logger.info("athenaeum: no statistics", why) end
    return list
end

function Athenaeum:sync(quiet)
    if not self.ui.document or not self:ready() then if not quiet then self:connect(function() self:sync() end) end; return end
    local ds, doc, flows = self.ui.doc_settings, self.ui.document, self.ui.rolling ~= nil
    local mine, all = ds:readSetting("athenaeum") or {}, self.ui.annotation and self.ui.annotation.annotations or {}
    local summary, digest, at = ds:readSetting("summary") or {}, self:digest(), flows and self.ui.rolling or self.ui.paging
    local pages, marks, gone = self:pages(digest, mine.pages_at or 0), Core.marks(all, doc:getPageCount()), Core.gone(mine.known, all)
    local body = { document = digest, percent = at:getLastPercent(), progress = tostring(at:getLastProgress()), at = mine.moved or os.time(), device = require("device").model, status = summary.status, rating = summary.rating, review = summary.note }
    -- An empty list has no shape of its own: it is left out.
    if #pages > 0 then body.pages = pages end
    if #marks > 0 then body.marks = marks end
    if #gone > 0 then body.gone = gone end
    local answer, why = self:ask("POST", "/sync", body)
    if not answer then if not quiet then say(why, 5) end; return end
    if not answer.known then if not quiet then say(answer.looking and tr("The server is going through its books. Try again in a minute.") or tr("This book is not in your Athenaeum library."), 5) end; return end

    mine.known = Core.remember(all, answer.keys)
    if #pages > 0 then mine.pages_at = pages[#pages][1] end
    local added, changed, removed = 0, 0, 0
    if self.ui.annotation then
        added, changed, removed = Core.merge(all, mine.known, answer, flows and function(p) local ok, n = pcall(doc.getPageFromXPointer, doc, p); return ok and n or nil end or nil)
        for _, a in ipairs(all) do if a.athenaeum then mine.known[Core.id(a)] = a.athenaeum end end
        if added + changed + removed > 0 then
            if self.ui.view and self.ui.view.highlight then self.ui.view.highlight.visible_boxes = nil end
            self.ui:handleEvent(Event:new("AnnotationsModified", { nb_highlights_added = added - removed })); UIManager:setDirty(self.ui.dialog or "all", "ui")
        end
    end
    if answer.rating and not summary.rating then summary.rating = math.floor(answer.rating + .5); ds:saveSetting("summary", summary) end
    ds:saveSetting("athenaeum", mine)

    local place = answer.place
    if place and math.abs(place.percent - body.percent) > .003 then
        UIManager:show(ConfirmBox:new{
            text = string.format(tr("You read to %d %% somewhere else. Go there?"), math.floor(place.percent * 100 + .5)), ok_text = tr("Go there"), cancel_text = tr("Stay here"),
            ok_callback = function()
                if flows and place.progress and place.progress:find("^/body") then self.ui:handleEvent(Event:new("GotoXPointer", place.progress, place.progress))
                else self.ui:handleEvent(Event:new("GotoPercent", place.percent * 100)) end
            end,
        })
    elseif not quiet then
        local told = added + removed + changed > 0 and string.format(tr("%d highlights came, %d went away."), added + changed, removed) or tr("Everything is in step.")
        say(told)
    end
end

function Athenaeum:onAthenaeumSync() NetworkMgr:runWhenOnline(function() self:sync() end); return true end
function Athenaeum:onAthenaeumBooks() self:shelves(); return true end
function Athenaeum:onReaderReady() if self.set.auto and self:ready() then UIManager:scheduleIn(1, function() if self.ui.document and NetworkMgr:isConnected() then self:sync(true) end end) end end
function Athenaeum:onNetworkConnected() if self.set.auto and self:ready() and self.ui.document then UIManager:scheduleIn(2, function() if self.ui.document then self:sync(true) end end) end end
function Athenaeum:onPageUpdate() if self.ui.document and self.seen then local m = self.ui.doc_settings:readSetting("athenaeum") or {}; m.moved = os.time(); self.ui.doc_settings:saveSetting("athenaeum", m) end; self.seen = true end
function Athenaeum:onCloseDocument() if self.set.auto and self:ready() and NetworkMgr:isConnected() then self:sync(true) end end

-- ------------------------------------------------------------------ the shelves

function Athenaeum:list(title, items)
    local menu
    menu = Menu:new{ title = title, item_table = items, is_borderless = true, is_popout = false, title_bar_fm_style = true, covers_fullscreen = true, onMenuSelect = function(_, item) if item.run then item.run() end; return true end, close_callback = function() UIManager:close(menu) end }
    UIManager:show(menu); return menu
end

function Athenaeum:shelves()
    if not self:ready() then self:connect(function() self:shelves() end); return end
    NetworkMgr:runWhenOnline(function()
        local hello, why = self:ask("GET", ""); if not hello then say(why, 5); return end
        local items = {
            { text = tr("Reading"), mandatory = tostring(hello.reading), run = function() self:books(tr("Reading"), "shelf=reading") end }, { text = tr("To read"), mandatory = tostring(hello.want), run = function() self:books(tr("To read"), "shelf=want") end },
            { text = tr("Latest arrivals"), run = function() self:books(tr("Latest arrivals"), "shelf=recent") end }, { text = tr("Search…"), run = function() self:search() end },
        }
        for _, l in ipairs(hello.libraries or {}) do items[#items + 1] = { text = l.name, run = function() self:books(l.name, "shelf=lib:" .. l.id) end } end
        self:list(hello.site or "Athenaeum", items)
    end)
end

function Athenaeum:search()
    local dialog
    dialog = InputDialog:new{ title = tr("Search…"), buttons = { { { text = tr("Cancel"), id = "close", callback = function() UIManager:close(dialog) end }, { text = tr("Search…"), is_enter_default = true, callback = function() local q = dialog:getInputText(); UIManager:close(dialog); if q ~= "" then self:books(q, "q=" .. util.urlEncode(q)) end end } } } }
    UIManager:show(dialog); dialog:onShowKeyboard()
end

function Athenaeum:books(title, query, page)
    page = page or 1
    local r, why = self:ask("GET", "/books?" .. query .. "&page=" .. page); if not r then say(why, 5); return end
    if #(r.books or {}) == 0 then say(tr("Nothing here.")); return end
    local items = {}
    for _, b in ipairs(r.books) do
        items[#items + 1] = { text = (b.series and b.series ~= b.title and (b.series .. (b.number and " " .. tostring(b.number):gsub("%.0$", "") or "") .. " · ") or "") .. (b.title or "?") .. (b.authors and " — " .. b.authors or ""), mandatory = b.finished and "✓" or b.percent > 0 and math.floor(b.percent * 100 + .5) .. " %" or b.ext:upper(), run = function() self:book(b) end }
    end
    if page < r.pages then items[#items + 1] = { text = tr("More…"), mandatory = page .. " / " .. r.pages, run = function() self:books(title, query, page + 1) end } end
    self:list(title, items)
end

function Athenaeum:folder() return self.set.folder or G_reader_settings:readSetting("home_dir") or G_reader_settings:readSetting("lastdir") or DataStorage:getDataDir() end

function Athenaeum:book(b)
    local folder = self:folder(); local path = folder .. "/" .. util.getSafeFilename((b.authors and b.authors:match("^[^,]+") .. " - " or "") .. (b.title or "?"), folder, 180) .. "." .. b.ext
    local open = function() local ReaderUI = require("apps/reader/readerui"); UIManager:close(UIManager:getTopmostVisibleWidget()); ReaderUI:showReader(path) end
    if lfs.attributes(path, "mode") == "file" then UIManager:show(ConfirmBox:new{ text = tr("This book is on the device already."), ok_text = tr("Read"), ok_callback = open }); return end
    UIManager:show(ConfirmBox:new{
        text = (b.title or "?") .. "\n" .. (b.authors or "") .. "\n\n" .. (b.summary or ""):sub(1, 600), ok_text = tr("Download"),
        ok_callback = function()
            say(tr("Downloading…"), 1)
            UIManager:scheduleIn(.1, function()
                local ok, why = self:ask("GET", "/books/" .. b.id .. "/file", nil, path .. ".part")
                if not ok then os.remove(path .. ".part"); say(why, 5); return end
                os.rename(path .. ".part", path); UIManager:show(ConfirmBox:new{ text = tr("The book is here."), ok_text = tr("Read"), ok_callback = open })
            end)
        end,
    })
end

-- ------------------------------------------------------------------ the menu

function Athenaeum:addToMainMenu(items)
    items.athenaeum = {
        text = "Athenaeum", sorting_hint = "tools",
        sub_item_table = {
            { text = tr("Books"), callback = function() self:shelves() end },
            { text = tr("Sync this book"), enabled_func = function() return self.ui.document ~= nil end, callback = function() self:onAthenaeumSync() end, separator = true },
            { text = tr("Sync when a book opens and closes"), checked_func = function() return self.set.auto end, callback = function() self.set.auto = not self.set.auto; self:keep() end },
            { text_func = function() return tr("Folder for books") .. ": " .. self:folder() end, keep_menu_open = true, callback = function(menu)
                require("ui/downloadmgr"):new{ onConfirm = function(path) self.set.folder = path; self:keep(); if menu then menu:updateItems() end end }:chooseDir()
            end },
            { text_func = function() return self:ready() and string.format(tr("Connected as %s."), self.set.username) or tr("Connect…") end, keep_menu_open = true, callback = function() self:connect() end },
        },
    }
end

return Athenaeum
