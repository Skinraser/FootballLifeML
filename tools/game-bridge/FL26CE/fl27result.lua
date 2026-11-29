--[[
fl27result -- minimal, READ-ONLY result probe for the external match app (FL27 / Sider 7.x with match-stats.enabled = 1).
Logs the match context at team selection, samples match.stats() while a match runs and, when MatchEnd.json loads
(= full time), writes <SiderAddons>\bridge\result.json (always the latest) and bridge\result_MatchEnd_<mmss>.json.
No memory reads or writes, no scans, no key handlers: it only uses Sider's documented events and writes those files.
Format (same as the FL26 fl26bridge module):
  {"reason":"MatchEnd","context":{home,away,tournament_id,match_id,match_leg,match_info,stadium},
   "stats":{home_score,away_score,clock_minutes,clock_seconds,period,pk_home_score,pk_away_score},"team_records":null}
--]]

local m = {}
local last, ctxinfo, ticks = nil, {}, 0
local outdir

local function sample()
  -- no pcall in Sider's Lua sandbox; Sider logs any error from here itself
  local s = match.stats()
  if type(s) == "table" then last = s end
end

local function num(v) if type(v) == "number" then return tostring(v) end return "null" end

local function context_json()
  local keys = { "home", "away", "tournament_id", "match_id", "match_leg", "match_info", "stadium" }
  local parts = {}
  for _, k in ipairs(keys) do parts[#parts + 1] = string.format('"%s":%s', k, num(ctxinfo[k])) end
  return "{" .. table.concat(parts, ",") .. "}"
end

local function stats_json()
  if not last then return "null" end
  local keys = { "home_score", "away_score", "clock_minutes", "clock_seconds", "period", "pk_home_score", "pk_away_score" }
  local parts = {}
  for _, k in ipairs(keys) do parts[#parts + 1] = string.format('"%s":%s', k, num(last[k])) end
  return "{" .. table.concat(parts, ",") .. "}"
end

local function write_result(reason)
  sample()
  local body = string.format('{"reason":%q,"context":%s,"stats":%s,"team_records":null}\n', reason, context_json(), stats_json())
  local names = { outdir .. "result.json",
                  string.format("%sresult_%s_%02d%02d.json", outdir, reason,
                                last and last.clock_minutes or 0, last and last.clock_seconds or 0) }
  if reason == "Live" then names = { names[1] } end
  for _, name in ipairs(names) do
    local f, err = io.open(name, "w")
    if not f then log("fl27result: cannot write " .. name .. ": " .. tostring(err))
    else f:write(body); f:close() end
  end
  if reason ~= "Live" then log("fl27result: result written (" .. reason .. ")") end
end

function m.set_teams(ctx, home, away)
  ctxinfo = { home = home, away = away, tournament_id = ctx.tournament_id, match_id = ctx.match_id,
              match_leg = ctx.match_leg, match_info = ctx.match_info, stadium = ctx.stadium }
  log(string.format("fl27result: set_teams home=%s away=%s tournament=%s", tostring(home), tostring(away), tostring(ctx.tournament_id)))
end

local seen, nseen = {}, 0
local lastend = -100
local function note(kind, filename)
  if type(filename) == "string" and filename:lower():find("match", 1, true) and not seen[filename] and nseen < 400 then
    seen[filename] = true; nseen = nseen + 1
    log("fl27result: " .. kind .. " " .. filename)
  end
end

function m.make_key(ctx, filename)
  ticks = ticks + 1
  note("make_key", filename)
  if type(filename) == "string" and filename:lower():gsub("/", "\\"):find("flow\\match\\matchresult.json", 1, true) and os.clock() - lastend > 10 then
    lastend = os.clock()
    write_result("MatchEnd")
  end
  if ticks % 8 == 0 then sample() end     -- keeps `last` fresh while a match runs (ticks only come with file loads)
end

function m.data_ready(ctx, filename)
  note("data_ready", filename)
  if type(filename) == "string" and filename:lower():gsub("/", "\\"):find("flow\\match\\matchend", 1, true) then write_result("MatchEnd") end
end

local lastsig, lastt, dbg = nil, 0, 0
function m.gamepad(ctx, ...)
  local now = os.clock()
  if now - lastt < 0.5 then return end
  lastt = now
  dbg = dbg + 1
  sample()
  if dbg <= 3 or dbg % 40 == 0 then log("fl27result: gamepad tick " .. dbg .. " stats=" .. type(last)) end
  if not last then return end
  local sig = string.format("%s|%s|%s|%s|%s", tostring(last.home_score), tostring(last.away_score), tostring(last.period), tostring(last.clock_minutes), tostring(last.pk_home_score))
  if sig ~= lastsig then
    if not lastsig or lastsig:match("^[^|]*|[^|]*|([^|]*)") ~= sig:match("^[^|]*|[^|]*|([^|]*)") or (last.clock_minutes or 0) % 15 == 0 then
      log("fl27result: state score " .. tostring(last.home_score) .. ":" .. tostring(last.away_score) .. " period " .. tostring(last.period) .. " clock " .. tostring(last.clock_minutes) .. ":" .. tostring(last.clock_seconds))
    end
    lastsig = sig
    write_result("Live")
  end
end
function m.init(ctx)
  outdir = ctx.sider_dir:gsub("[/\\]+$", "") .. "\\bridge\\"
  ctx.register("set_teams", m.set_teams)
  ctx.register("livecpk_make_key", m.make_key)
  ctx.register("livecpk_data_ready", m.data_ready)
  ctx.register("gamepad_input", m.gamepad)
  ctx.register("key_down", m.gamepad)
  log("fl27result: loaded, output " .. outdir)
end

return m
