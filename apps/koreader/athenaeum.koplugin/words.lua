--- The words of the plugin: English is their name.
local all = {
}
return function(language)
    local own = all[tostring(language):sub(1, 2)] or {}
    return function(text) return own[text] or text end
end
