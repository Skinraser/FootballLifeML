-- FL26 automatic pipeline (runs inside Cheat Engine; load with dofile from the bridge)
--  1. watches for the game process (a restart gives a new pid): attaches to it
--  2. 100 s after a new process appears (or right now for the running one) arms a ONE-SHOT execute breakpoint on the
--     game's AI routine 0x140A83030, which runs constantly during live play
--  3. on the first hit it takes the world object W from RDX, reads the 22 player pointers at W+0x40+i*8
--     and records those player objects (8 KB each) every 10 s for 60 s into FL26CE\rec2\
--  4. removes the breakpoint, detaches the debugger.   Progress is written to out.txt (lines starting with AUTO).
local DIR = [[C:\Games\spfl26\FL26CE\]]
local CMD, ALIVE = DIR .. 'cmd.lua', DIR .. 'alive.txt'
local REC = DIR .. 'rec2\\'
local ENT_SIZE, SNAP_COUNT, SNAP_EVERY_MS = 0x2000, 7, 10000
local function now() return os.date('%H:%M:%S') end

FL26_AUTO = FL26_AUTO or {pid = 0, t_new = 0, armed = false, done = false, busy = false}
local S = FL26_AUTO
os.execute('mkdir "' .. REC .. '" 2>nul')

local function arm()
  FL26_X = nil
  function debugger_onBreakpoint()
    if not FL26_X then
      local st = {}
      for k = 0, 7 do st[#st + 1] = string.format('%X', readQword(RSP + k * 8) or 0) end
      FL26_X = {RAX = RAX, RBX = RBX, RCX = RCX, RDX = RDX, RSI = RSI, RDI = RDI, RBP = RBP, R8 = R8, R9 = R9, R10 = R10, R11 = R11,
                R12 = R12, R13 = R13, R14 = R14, R15 = R15, RSP = RSP, stack = table.concat(st, ' ')}
      -- the RDX object is a short-lived per-call structure: copy the 22 player pointers and a head of every object NOW
      FL26_X.PTRS = {}; FL26_X.HEADS = {}
      for i = 0, 21 do
        local p = readQword(RDX + 0x40 + i * 8)
        FL26_X.PTRS[i] = p
        if p and p > 0x10000 then FL26_X.HEADS[i] = readBytes(p + 0x540, 0x40, true) end
      end
      FL26_X.MATCHOBJ = R8
      debug_removeBreakpoint(0x140A83030)
    end
    debug_continueFromBreakpoint(co_run)
    return 1
  end
  debugProcess(1)
  local ok = debug_setBreakpoint(0x140A83030)
  S.armed = true
  out('AUTO [' .. now() .. '] one-shot execute breakpoint armed at 140A83030:', tostring(ok), 'debugging:', tostring(debug_isDebugging()))
end

local function wr(path, b)
  local f = io.open(path, 'wb'); if not f then return end
  local i = 1
  while i <= #b do local j = math.min(i + 4095, #b); f:write(string.char(table.unpack(b, i, j))); i = j + 1 end
  f:close()
end

local function pipeline()
  S.busy = true
  local x = FL26_X
  local W = x.RDX
  out(string.format('AUTO [%s] HIT: world object W=%X  (RCX=%X R8=%X R9=%X R14=%X)', now(), W, x.RCX, x.R8, x.R9, x.R14))
  pcall(detachIfPossible)
  out(string.format('AUTO live match object (R8) = %X', x.MATCHOBJ or 0))
  local ptrs, ok = {}, 0
  for i = 0, 21 do
    local p = x.PTRS and x.PTRS[i]
    local good, desc = false, ''
    if p and p > 0x10000 and x.HEADS and x.HEADS[i] then
      -- a live player object keeps its pitch position as floats at +0x55C and +0x564 (heads start at +0x540)
      local h = x.HEADS[i]
      local function f32(o) local v = h[o + 1] + h[o + 2] * 256 + h[o + 3] * 65536 + h[o + 4] * 16777216; return v end
      local function asfloat(u) local s = string.pack('<I4', u); return string.unpack('<f', s) end
      local px, pz = asfloat(f32(0x1C)), asfloat(f32(0x24))
      good = (px == px and pz == pz and math.abs(px) < 100 and math.abs(pz) < 100)
      desc = string.format('x=%.1f z=%.1f', px, pz)
    end
    ptrs[i] = good and p or 0
    if good then ok = ok + 1 end
    out(string.format('AUTO   player %2d -> %X %s %s', i, p or 0, good and 'PLAYER-LIKE' or '', desc))
  end
  out('AUTO player-like objects:', ok)
  if ok >= 6 then
    local f = io.open(REC .. 'ptrs.txt', 'w'); for i = 0, 21 do f:write(string.format('%d %X\n', i, ptrs[i])) end; f:close()
    for t = 0, SNAP_COUNT - 1 do
      if t > 0 then sleep(SNAP_EVERY_MS) end
      local n = 0
      for i = 0, 21 do
        if ptrs[i] ~= 0 then
          local b = readBytes(ptrs[i], ENT_SIZE, true)
          if b then wr(string.format('%sent%02d_t%d.bin', REC, i, t), b); n = n + 1 end
        end
      end
      out(string.format('AUTO [%s] snapshot %d/%d saved (%d player objects)', now(), t + 1, SNAP_COUNT, n))
    end
    out('AUTO recording finished')
  else
    out('AUTO not enough readable pointers: RDX is probably not the world object; registers saved to auto_regs.txt')
    local f = io.open(DIR .. 'auto_regs.txt', 'w')
    for k, v in pairs(x) do f:write(k, ' = ', type(v) == 'number' and string.format('%X', v) or tostring(v), '\n') end
    f:close()
  end
  S.done = true; S.busy = false
end

if FL26_TIMER then FL26_TIMER.destroy(); FL26_TIMER = nil end
local ticks = 0
FL26_TIMER = createTimer(nil, false)
FL26_TIMER.Interval = 300
FL26_TIMER.OnTimer = function()
  ticks = ticks + 1
  if S.busy then return end
  local ok, err = pcall(function()
    -- process watcher
    local pid = getProcessIDFromProcessName('FL_2026.exe')
    if pid and pid ~= S.pid then
      S.pid = pid; S.t_new = os.clock(); S.armed = false; S.done = false; FL26_X = nil
      pcall(detachIfPossible)
      openProcess(pid)
      out('AUTO [' .. now() .. '] game process ' .. tostring(pid) .. ' attached; will arm in 100 s (or now if it was already running)')
      if S.first_run == nil then S.first_run = true; S.t_new = os.clock() - 100 end   -- the already running game: arm at once
    end
    if pid and not S.armed and not S.done and os.clock() - S.t_new >= 100 then arm() end
    if FL26_X and not S.done then pipeline() end
    if ticks % 7 == 1 then
      local f = io.open(ALIVE, 'w'); if f then f:write(now(), ' pid=', tostring(getOpenedProcessID()), ' auto armed=', tostring(S.armed), ' done=', tostring(S.done), '\n'); f:close() end
    end
    -- remote commands (cmd.lua), as in the bridge
    local f = io.open(CMD, 'r')
    if f then
      local code = f:read('a'); f:close(); os.remove(CMD)
      out('--- [' .. now() .. '] running cmd.lua (' .. #code .. ' bytes)')
      local fn, perr = load(code, 'cmd.lua', 't')
      if not fn then out('SYNTAX ERROR: ' .. tostring(perr)) else
        local ok2, e2 = xpcall(fn, debug.traceback)
        if not ok2 then out('ERROR: ' .. tostring(e2)) end
      end
      out('--- done')
    end
  end)
  if not ok then out('AUTO timer error: ' .. tostring(err)) end
end
FL26_TIMER.Enabled = true
out('AUTO [' .. now() .. '] automatic pipeline loaded')
print('FL26 auto pipeline loaded')
