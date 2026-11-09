-- fl26career: the FL26 Career link (written by the career app; edits are overwritten on install)
--
-- Before your match the app writes SiderAddons\career\next_match.lua: the fixture, the two slot
-- clubs (Career Home v Career Away) and the competition's rules. This module checks the teams
-- you picked are those two, applies the match length, and at the final whistle writes
-- SiderAddons\career\results\<fixture>.json for the app to import (the result file contract in
-- docs/career-mode-plan.md).
--
-- Reading the result from the game is left to capture_result() below: it's the part that needs
-- the game's match data (the score from match.stats, and the players' stats from memory, S5).

local m = { version = "0.1" }

local dir, next_match, playing, written

local function log_line(text) log("fl26career: " .. text) end

local function load_next()
    next_match = nil
    local ok, t = pcall(dofile, dir .. "next_match.lua")
    if ok and type(t) == "table" then next_match = t end
end

-- a small JSON writer: tables with string keys are objects, the rest arrays
local function json(v)
    local t = type(v)
    if t == "nil" then return "null" end
    if t == "boolean" then return v and "true" or "false" end
    if t == "number" then return tostring(v) end
    if t == "string" then return '"' .. v:gsub('[%c"\\]', function(c) return string.format("\\u%04x", c:byte()) end) .. '"' end
    local is_array = #v > 0 or next(v) == nil
    local parts = {}
    if is_array then
        for _, x in ipairs(v) do parts[#parts + 1] = json(x) end
        return "[" .. table.concat(parts, ",") .. "]"
    end
    for k, x in pairs(v) do parts[#parts + 1] = json(tostring(k)) .. ":" .. json(x) end
    return "{" .. table.concat(parts, ",") .. "}"
end

local function write_result(result)
    local path = dir .. "results\\" .. next_match.fixture .. ".json"
    local f = io.open(path .. ".tmp", "w")
    if not f then return log_line("can't write " .. path) end
    f:write(json(result))
    f:close()
    os.remove(path)
    os.rename(path .. ".tmp", path)
    log_line("result written: " .. path)
end

-- THE GAME DATA STEP (to be filled in): return the finished match as the contract has it, or nil
-- while it isn't over. Only the score is required; players and events can stay empty.
--   { home_score = 2, away_score = 1, pk_home = nil, pk_away = nil, period_reached = 2,
--     players = { { player = <game id>, team = <game id>, started = true, minute_on = 0, minute_off = 90,
--                   goals = 1, assists = 0, yellow = 0, red = 0, injured = false, rating = 7.5 }, ... },
--     events = { { minute = 23, type = "goal", team = <id>, player = <id>, assist = <id> }, ... } }
local function capture_result(ctx)
    return nil
end

local function check(ctx)
    if not playing or written then return end
    local r = capture_result(ctx)
    if not r then return end
    written = true
    r.version = 1
    r.fixture = next_match.fixture
    r.home_team = next_match.home_team
    r.away_team = next_match.away_team
    r.finished_at = os.date("!%Y-%m-%dT%H:%M:%SZ")
    write_result(r)
end

function m.set_teams(ctx, home, away)
    load_next()
    written = false
    playing = next_match ~= nil and home == next_match.home_team and away == next_match.away_team
    if next_match and not playing then
        log_line(string.format("teams %s v %s aren't the career's (%s v %s); this match won't count",
            tostring(home), tostring(away), tostring(next_match.home_team), tostring(next_match.away_team)))
    elseif playing then
        log_line("career match " .. next_match.fixture .. ": " .. next_match.home_name .. " v " .. next_match.away_name)
    end
end

function m.set_match_time(ctx, minutes)
    if playing and next_match.match_minutes then return next_match.match_minutes end
end

function m.overlay_on(ctx)
    check(ctx)
    if playing then return "FL26 Career: " .. next_match.home_name .. " v " .. next_match.away_name end
end

function m.init(ctx)
    dir = ctx.sider_dir .. "career\\"
    ctx.register("set_teams", m.set_teams)
    ctx.register("set_match_time", m.set_match_time)
    ctx.register("overlay_on", m.overlay_on)
    log_line("ready, reading " .. dir)
end

return m
