-- FL26 <-> Cheat Engine bridge (Cheat Engine 7.7, Lua 5.3)
-- Load once in Cheat Engine:  Ctrl+Alt+L (Lua engine) -> paste ONE line:
--     dofile([[C:\Games\spfl26\FL26CE\fl26_ce_bridge.lua]])      -> Execute
-- Then Claude can run Lua in Cheat Engine by writing C:\Games\spfl26\FL26CE\cmd.lua ; the script runs it
-- (inside pcall), appends everything printed with out(...) to out.txt and deletes cmd.lua.
-- Nothing here writes to the game's memory: it only attaches to FL_2026.exe, scans and reads.

local DIR = [[C:\Games\spfl26\FL26CE\]]
local CMD = DIR .. 'cmd.lua'
local OUT = DIR .. 'out.txt'
local ALIVE = DIR .. 'alive.txt'

local function now() return os.date('%H:%M:%S') end

function out(...)
  local parts = {}
  for i = 1, select('#', ...) do parts[#parts + 1] = tostring((select(i, ...))) end
  local f = io.open(OUT, 'a'); if f then f:write(table.concat(parts, ' '), '\n'); f:close() end
end

local function attach()
  local ok, err = pcall(function()
    local gpid = nil
    for _, n in ipairs({'FL_2027.exe', 'FL_2026.exe'}) do local p = getProcessIDFromProcessName(n); if p then gpid = p; break end end
    if gpid and getOpenedProcessID() ~= gpid then openProcess(gpid) end
  end)
  if not ok then out('[' .. now() .. '] attach error: ' .. tostring(err)) end
  return getOpenedProcessID()
end

-- the loaded script replaces an older copy of itself
if FL26_TIMER then FL26_TIMER.destroy(); FL26_TIMER = nil end

local ticks = 0
FL26_TIMER = createTimer(nil, false)
FL26_TIMER.Interval = 300
FL26_TIMER.OnTimer = function()
  ticks = ticks + 1
  if ticks % 7 == 1 then
    local pid = attach()
    local f = io.open(ALIVE, 'w'); if f then f:write(now(), ' pid=', tostring(pid), ' ticks=', tostring(ticks), '\n'); f:close() end
  end
  local f = io.open(CMD, 'r')
  if not f then return end
  local code = f:read('a'); f:close()
  os.remove(CMD)
  out('--- [' .. now() .. '] running cmd.lua (' .. #code .. ' bytes)')
  local fn, perr = load(code, 'cmd.lua', 't')
  if not fn then out('SYNTAX ERROR: ' .. tostring(perr)); return end
  local ok, err = xpcall(fn, debug.traceback)
  if not ok then out('ERROR: ' .. tostring(err)) end
  out('--- done')
end
FL26_TIMER.Enabled = true

out('[' .. now() .. '] FL26 bridge loaded; process id ' .. tostring(attach()))
print('FL26 bridge loaded. Claude can now send commands.')
