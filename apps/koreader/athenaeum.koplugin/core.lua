--[[
What goes to the server and what comes back, without a screen: the parts that can be tried outside of KOReader (apps/koreader/test.lua).
]]
local Core = {}

--- "2026-12-30 14:05:11", as KOReader writes it in local time, to seconds.
function Core.time(text)
    local y, m, d, h, min, s = tostring(text or ""):match("(%d+)-(%d+)-(%d+) (%d+):(%d+):(%d+)")
    if not y then return nil end
    return os.time{ year = tonumber(y), month = tonumber(m), day = tonumber(d), hour = tonumber(h), min = tonumber(min), sec = tonumber(s) }
end

--- A place as text: an xpointer stays as it is, a point of a page becomes "12,0.31,0.4".
function Core.place(pos)
    if type(pos) == "table" then return string.format("%s,%.2f,%.2f", tostring(pos.page), pos.x or 0, pos.y or 0) end
    return pos ~= nil and tostring(pos) or nil
end
function Core.id(a) return (a.datetime or "") .. "|" .. (Core.place(a.pos0 or a.page) or "") end

--- The highlights and bookmarks of a book, for the server. `count`: its pages.
function Core.marks(annotations, count)
    local list = {}
    for _, a in ipairs(annotations or {}) do
        list[#list + 1] = {
            at = a.datetime, changed = Core.time(a.datetime_updated or a.datetime), key = a.athenaeum, pos0 = Core.place(a.pos0 or a.page), pos1 = a.drawer and Core.place(a.pos1) or nil, page = a.pageno,
            text = a.drawer and a.text or nil, note = a.note, chapter = a.chapter, color = a.color, drawer = a.drawer, percent = math.min(1, (a.pageno or 0) / math.max(1, count or 1)),
        }
    end
    return list
end

--- Those that were sent once and are not in the book any more: taken away on the device.
function Core.gone(known, annotations)
    local here, list = {}, {}
    for _, a in ipairs(annotations or {}) do here[Core.id(a)] = true end
    for id, key in pairs(known or {}) do if not here[id] then list[#list + 1] = key end end
    return list
end

--- After an answer: under which name the server keeps each one.
function Core.remember(annotations, keys)
    local known = {}
    for i, a in ipairs(annotations or {}) do if keys and keys[i] then known[Core.id(a)] = keys[i] end end
    return known
end

--- Puts in the book what was marked somewhere else, and takes away what was taken away there. Only for books whose text flows: a place on a printed page has no name.
-- `page_of`: the page of an xpointer. Returns how many were added, changed and taken away.
function Core.merge(annotations, known, answer, page_of)
    local by, added, changed, removed = {}, 0, 0, 0
    for _, a in ipairs(annotations) do local key = a.athenaeum or known[Core.id(a)]; if key then by[key] = a end; if a.pos0 then by[Core.place(a.pos0)] = by[Core.place(a.pos0)] or a end end
    for _, m in ipairs(answer.marks or {}) do
        local a = by[m.key] or m.pos0 and by[m.pos0]
        if a then
            if (m.at or 0) > (Core.time(a.datetime_updated or a.datetime) or 0) + 1 and ((m.note or "") ~= (a.note or "") or m.color ~= a.color) then
                a.note, a.color, a.datetime_updated = m.note, m.color, os.date("%Y-%m-%d %H:%M:%S", m.at); changed = changed + 1
            end
        elseif m.pos0 and m.pos1 and m.pos0:find("^/body") and m.pos1:find("^/body") then
            local page = page_of and page_of(m.pos0)
            if page then
                annotations[#annotations + 1] = { athenaeum = m.key, datetime = os.date("%Y-%m-%d %H:%M:%S", m.at), drawer = m.drawer or "lighten", color = m.color, text = m.text, note = m.note, chapter = m.chapter, pos0 = m.pos0, pos1 = m.pos1, page = m.pos0, pageno = page }
                added = added + 1
            end
        end
    end
    local out = {}
    for _, key in ipairs(answer.gone or {}) do out[key] = true end
    for i = #annotations, 1, -1 do
        local a = annotations[i]; local key = a.athenaeum or known[Core.id(a)]
        if key and out[key] then table.remove(annotations, i); removed = removed + 1 end
    end
    table.sort(annotations, function(x, y) if (x.pageno or 0) ~= (y.pageno or 0) then return (x.pageno or 0) < (y.pageno or 0) end; return (x.datetime or "") < (y.datetime or "") end)
    return added, changed, removed
end

return Core
