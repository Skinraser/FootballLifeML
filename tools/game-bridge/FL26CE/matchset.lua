-- Set match settings (overrides game settings)
--
-- Kick Off matches (tournament id 65535) take extra time and penalties from the career app's last export: SiderAddons\career\squad.json,
-- "rules": {"extra_time": true|false, "penalties": true|false, ...}, when that export is no more than 3 hours old. Otherwise the fixed
-- values below apply (nil = the game's own choice). What was set goes to bridge\matchset.log.

local m = {}

-- difficulty: nil - game choice, 0 - beginner, 1 - amateur, ... 6 - Legend
m.difficulty = nil

-- extra time: nil - game choice, 0 - off, 1 - on
m.extra_time = nil

-- penalty shootout: nil - game choice, 0 - off, 1 - on
m.penalties = nil

local sider_dir

local function log(s)
    if not sider_dir then return end
    local f = io.open(sider_dir .. "bridge\\matchset.log", "a")
    if f then f:write(os.date("%Y-%m-%d %H:%M:%S "), s, "\n"); f:close() end
end

-- the career app's rules for the match about to be played: extra time, penalties (true/false), or nil when there is no fresh export
local function app_rules()
    if not sider_dir then return nil end
    local f = io.open(sider_dir .. "career\\squad.json", "r")
    if not f then return nil end
    local s = f:read("*a"); f:close()
    local y, mo, d, h, mi, se = s:match('"written_at"%s*:%s*"(%d+)%-(%d+)%-(%d+)T(%d+):(%d+):(%d+)')
    if not y then return nil end
    local t = os.time({ year = tonumber(y), month = tonumber(mo), day = tonumber(d), hour = tonumber(h), min = tonumber(mi), sec = tonumber(se) })
    if math.abs(os.time() - t) > 3 * 3600 then return nil end
    local r = s:match('"rules"%s*:%s*(%b{})')
    if not r then return nil end
    local et = r:match('"extra_time"%s*:%s*(%a+)')
    local pk = r:match('"penalties"%s*:%s*(%a+)')
    if not et or not pk then return nil end
    return et == "true", pk == "true"
end

function m.set_match_settings(ctx, options)
    if ctx.tournament_id == 65535 then
        options.difficulty = m.difficulty
        local et, pk = app_rules()
        if et ~= nil then
            options.extra_time = et and 1 or 0
            options.penalties = pk and 1 or 0
            log("career rules: extra_time=" .. tostring(options.extra_time) .. " penalties=" .. tostring(options.penalties))
        else
            options.extra_time = m.extra_time
            options.penalties = m.penalties
            log("no fresh career rules: extra_time=" .. tostring(options.extra_time) .. " penalties=" .. tostring(options.penalties))
        end
    else
        options.substitutions = nil
    end
    return options
end

function m.init(ctx)
    sider_dir = (ctx.sider_dir:gsub("[/\\]+$", "")) .. "\\"
    ctx.register("set_match_settings", m.set_match_settings)
end

return m
