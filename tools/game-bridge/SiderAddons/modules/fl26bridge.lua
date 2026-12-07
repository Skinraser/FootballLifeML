--[[
fl26bridge -- read-only probe for the external match app.
Logs the match context at team selection, samples match.stats() while a match runs, and when
MatchEnd.json loads writes bridge\result.json (last known score/clock). F9 dumps the current state.
Writes nothing to the game; only log() and bridge\result.json.
--]]

local m = {}
local last, ctxinfo, ticks = nil, {}, 0
local outdir
local vq   -- our own VirtualQuery binding (looked up by address, so no clash with other declarations)

local function sample()
  -- no pcall in Sider's Lua sandbox; Sider logs any error from here itself
  local s = match.stats()
  if type(s) == "table" then last = s end
  return type(s) == "table", s
end

local function dump_table(t)
  local keys = {}
  for k in pairs(t) do keys[#keys + 1] = tostring(k) end
  table.sort(keys)
  local parts = {}
  for _, k in ipairs(keys) do
    local v = t[k]
    if type(v) ~= "number" then v = string.format("%q", tostring(v)) end   -- e.g. stats.ptr is userdata
    parts[#parts + 1] = string.format("%q:%s", k, tostring(v))
  end
  return "{" .. table.concat(parts, ",") .. "}"
end

-- raw copy of the memory stats.ptr points at, to find where the other match data sits
local DUMP_LEN = 0x1000
-- ReadProcessMemory on ourselves: returns nil on an unmapped address instead of crashing the game
local function safe_read(addr, len)
  local buf = ffi.new("uint8_t[?]", len)
  local got = ffi.new("size_t[1]")
  if ffi.C.ReadProcessMemory(ffi.C.GetCurrentProcess(), ffi.cast("const void*", addr), buf, len, got) == 0 then return nil end
  return ffi.string(buf, tonumber(got[0]))
end

local DUMP_BINS = false   -- raw .bin snapshots are off; set true only while reverse-engineering
local function dump_ptr(tag)
  if not DUMP_BINS then return end
  if not last or not last.ptr or not ffi then log("fl26bridge: dump_ptr: no stats.ptr / ffi"); return end
  local addr = tonumber(ffi.cast("uintptr_t", last.ptr))
  local bytes = safe_read(addr, DUMP_LEN)
  if not bytes then log(string.format("fl26bridge: dump_ptr: 0x%X unreadable", addr)); return end
  local stamp = string.format("%s_%02d%02d", tag, last.clock_minutes or 0, last.clock_seconds or 0)
  local name = outdir .. "ptr_" .. stamp .. ".bin"
  local f = io.open(name, "wb")
  if f then f:write(bytes); f:close() end

  -- window around ptr: the exe's stats checks read score bytes at base+0x25FAC and player stats
  -- at base+0x25E18 (CheckMatchStatisticsVariousDataScore/Player), so the player data should be
  -- close to ptr. Page by page, unreadable pages become zeros so offsets stay aligned.
  local WIN_BEFORE, WIN_LEN = 0x4000, 0x8000
  local wstart = addr - WIN_BEFORE
  local wf = io.open(string.format("%swin_%s_at_%X.bin", outdir, stamp, wstart), "wb")
  if wf then
    local zero = string.rep("\0", 0x1000)
    for off = 0, WIN_LEN - 1, 0x1000 do
      wf:write(safe_read(wstart + off, 0x1000) or zero)
    end
    wf:close()
  end

  -- level 1: every pointer-looking qword in the block, with 0x400 bytes behind it.
  -- records: u32 offset-in-block, u32 length, u64 address, data
  local n = math.floor(#bytes / 8)
  local arr = ffi.new("uint64_t[?]", n)
  ffi.copy(arr, bytes, n * 8)
  local f1 = io.open(outdir .. "ptr1_" .. stamp .. ".bin", "wb")
  local seen, count = {}, 0
  for i = 0, n - 1 do
    local v = tonumber(arr[i])
    if v >= 0x10000 and v < 0x7FFFFFFFFFFF and v % 8 == 0 and not seen[v]
       and (v < addr or v >= addr + #bytes) and count < 200 then
      seen[v] = true
      local blk = safe_read(v, 0x400)
      if blk and f1 then
        local hdr = ffi.new("uint32_t[2]", i * 8, #blk)
        local ad = ffi.new("uint64_t[1]", v)
        f1:write(ffi.string(hdr, 8), ffi.string(ad, 8), blk)
        count = count + 1
      end
    end
  end
  if f1 then f1:close() end
  log(string.format("fl26bridge: dumped %d bytes at 0x%X -> %s, %d pointer targets", #bytes, addr, name, count))
end

-- the match object found by m.find_match_object (strict match only); nil until found
local match_obj
local last_key_logged
local obj_region   -- base of the memory region the match object was found in (kept for the whole game session)

-- the two 0x68-byte team records of the stats object (obj+0x25E18+0xB4): raw hex, the 11-byte
-- per-slot array at rec+0x50 and five u16 at rec+0x3E (field names not mapped yet)
local function team_records_json()
  if not match_obj then return "null" end
  local rc = safe_read(match_obj - 8, 4)
  if not rc or ffi.cast("uint32_t*", ffi.cast("const char*", rc))[0] ~= 1 then return "null" end
  local rec = safe_read(match_obj + 0x25E18 + 0xB4, 0xD0)
  if not rec or #rec < 0xD0 then return "null" end
  local teams = {}
  for t = 0, 1 do
    local b = t * 0x68
    local raw, slots, u16 = {}, {}, {}
    for i = b + 1, b + 0x68 do raw[#raw + 1] = string.format("%02X", rec:byte(i)) end
    for i = b + 0x50 + 1, b + 0x50 + 11 do slots[#slots + 1] = tostring(rec:byte(i)) end
    for k = 0, 4 do local o = b + 0x3E + k * 2; u16[#u16 + 1] = tostring(rec:byte(o + 1) + rec:byte(o + 2) * 256) end
    teams[#teams + 1] = string.format('{"raw":"%s","slots":[%s],"u16x5":[%s]}', table.concat(raw), table.concat(slots, ","), table.concat(u16, ","))
  end
  return "[" .. table.concat(teams, ",") .. "]"
end

local function write_result(reason)
  sample()
  dump_ptr(reason)
  local body = string.format('{"reason":%q,"context":%s,"stats":%s,"team_records":%s}\n', reason, dump_table(ctxinfo),
                             last and dump_table(last) or "null", team_records_json())
  -- result.json is always the latest; result_<reason>_<mmss>.json keeps every trigger
  local names = { outdir .. "result.json",
                  string.format("%sresult_%s_%02d%02d.json", outdir, reason,
                                last and last.clock_minutes or 0, last and last.clock_seconds or 0) }
  for _, name in ipairs(names) do
    local f, err = io.open(name, "w")
    if not f then log("fl26bridge: cannot write " .. name .. ": " .. tostring(err))
    else f:write(body); f:close() end
  end
  log("fl26bridge: result written (" .. reason .. ")")
end

-- automatic snapshot every 30 game-seconds while a match runs (capped); needs file-load ticks
local next_at, auto_count, obj_done = 0, 0, false
local function auto_snapshot(s)
  if not s.period or s.period == 0 then next_at, auto_count = 0, 0; return end
  local t = (s.clock_minutes or 0) * 60 + (s.clock_seconds or 0)
  if t < next_at - 60 then next_at = 0; obj_done = false end    -- clock went back: new match
  -- once per match, a minute in: find the match object (stats block) and dump it
  if t >= 60 and not obj_done then obj_done = true; m.find_match_object("start") end
  if t >= next_at and auto_count < 60 then
    next_at = t + 30
    auto_count = auto_count + 1
    write_result("auto")
  end
end

function m.set_teams(ctx, home, away)
  ctxinfo = { home = home, away = away, tournament_id = ctx.tournament_id, match_id = ctx.match_id,
              match_leg = ctx.match_leg, match_info = ctx.match_info, stadium = ctx.stadium }
  obj_done = false
  match_obj = nil
  seen_files, screen_done = {}, false
  log("fl26bridge: set_teams " .. dump_table(ctxinfo))
  -- test hook: bridge\override.txt with "home=<id>" / "away=<id>" replaces the team ids for the match
  local f = io.open(outdir .. "override.txt", "r")
  if f then
    local c = f:read("*a") or ""
    f:close()
    local h, a = tonumber(c:match("home=(%d+)")), tonumber(c:match("away=(%d+)"))
    if h or a then
      log(string.format("fl26bridge: set_teams override %s,%s -> %s,%s", tostring(home), tostring(away), tostring(h or home), tostring(a or away)))
      return h or home, a or away
    end
  end
end

-- trigger file: when bridge\trigger.txt changes content, run the full match-object search once.
-- (key presses do not reach modules unless Sider's overlay is on, so no hotkey is needed)
local last_trigger
local function read_trigger()
  local f = io.open(outdir .. "trigger.txt", "r")
  if not f then return "" end
  local c = f:read("*a") or ""
  f:close()
  return c
end

-- ---- near-search: find where several known numbers (e.g. one player's stats read off a menu) sit
-- close together in the game's memory. bridge\near.txt holds the numbers on one line; changing
-- bridge\near_trigger.txt runs the search; the result goes to bridge\near_result.txt.
local function near_search_ints()   -- first version (integers only), kept unused; see near_search below
  local nf = io.open(outdir .. "near.txt", "r")
  if not nf then log("fl26bridge: near: no near.txt"); return end
  local line = nf:read("*l") or ""
  nf:close()
  local vals = {}
  for v in line:gmatch("%-?%d+") do vals[#vals + 1] = tonumber(v) end
  if #vals < 3 then log("fl26bridge: near: need at least 3 numbers in near.txt"); return end
  local anchor = vals[1]
  for _, v in ipairs(vals) do if v > anchor then anchor = v end end       -- rarest value = the largest
  local need = math.max(2, #vals - 3)                                     -- other values that must be nearby
  local W = 0x100
  local mbi = ffi.new("fl26b_mbi[1]")
  local results, nhit, nreg, addr = {}, 0, 0, 0
  local byte = string.byte
  local function check(base, size, a)
    local lo, hi = math.max(base, a - W), math.min(base + size, a + W)
    local s = ffi.string(ffi.cast("const char*", lo), hi - lo)        -- copy of the window
    local n = #s
    local found, desc = 0, {}
    for _, v in ipairs(vals) do
      local where
      if v >= 0 and v < 256 then
        for i = 1, n do if byte(s, i) == v then where = string.format("u8@%+d", lo + i - 1 - a); break end end
      end
      if not where and v >= 0 and v < 65536 then
        local b0, b1 = v % 256, math.floor(v / 256)
        for i = 1, n - 1 do if byte(s, i) == b0 and byte(s, i + 1) == b1 then where = string.format("u16@%+d", lo + i - 1 - a); break end end
      end
      if not where and v >= 0 then
        local b0, b1, b2, b3 = v % 256, math.floor(v / 256) % 256, math.floor(v / 65536) % 256, math.floor(v / 16777216) % 256
        for i = 1, n - 3 do
          if byte(s, i) == b0 and byte(s, i + 1) == b1 and byte(s, i + 2) == b2 and byte(s, i + 3) == b3 then
            where = string.format("u32@%+d", lo + i - 1 - a); break
          end
        end
      end
      if where then found = found + 1; desc[#desc + 1] = string.format("%d=%s", v, where) end
    end
    return found, desc
  end
  while addr < 0x7FFFFFFFFFFF do
    if cancelled() or vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then break end
    local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
    local prot = mbi[0].Protect
    if mbi[0].State == 0x1000 and mbi[0].Type == 0x20000 and math.floor(prot / 0x100) % 2 == 0 and prot % 0x100 == 0x04 and size <= 0x40000000 then
      nreg = nreg + 1
      local widths = {}
      if anchor < 256 then widths = { 1 } elseif anchor < 65536 then widths = { 2, 4 } else widths = { 4 } end
      for _, w in ipairs(widths) do
        local p
        if w == 1 then p = ffi.cast("uint8_t*", base) elseif w == 2 then p = ffi.cast("uint16_t*", base) else p = ffi.cast("int32_t*", base) end
        local n = math.floor(size / w)
        for i = 0, n - 1 do
          if p[i] == anchor then
            nhit = nhit + 1
            if nhit <= 20000 then      -- cap the (slow) neighbourhood checks; pick a rarer anchor if exceeded
              local a = base + i * w
              local found, desc = check(base, size, a)
              if found >= need then results[#results + 1] = { a = a, found = found, desc = desc, base = base, size = size } end
            end
          end
        end
      end
    end
    addr = base + size
  end
  table.sort(results, function(x, y) return x.found > y.found end)
  log(string.format("fl26bridge: near: values=%s anchor=%d; %d regions, %d anchor hits, %d result(s) with >=%d nearby values",
                    table.concat(vals, ","), anchor, nreg, nhit, #results, need))
  local rf = io.open(outdir .. "near_result.txt", "w")
  if not rf then return end
  rf:write(string.format("values %s ; anchor %d ; %d anchor hits ; need %d of %d\n", table.concat(vals, ","), anchor, nhit, need, #vals))
  for r = 1, math.min(#results, 40) do
    local x = results[r]
    rf:write(string.format("== 0x%X found %d/%d  region 0x%X+0x%X : %s\n", x.a, x.found, #vals, x.base, x.size, table.concat(x.desc, " ")))
    local lo = math.max(x.base, x.a - 0x40)
    local bytes = ffi.string(ffi.cast("const char*", lo), math.min(0x100, x.base + x.size - lo))
    for o = 1, #bytes, 16 do
      local row = {}
      for k = o, math.min(o + 15, #bytes) do row[#row + 1] = string.format("%02X", bytes:byte(k)) end
      rf:write(string.format("  %+04d: %s\n", lo + o - 1 - x.a, table.concat(row, " ")))
    end
  end
  rf:close()
end

-- cancel switch: while bridge\cancel.txt exists, every memory search stops at the next memory region
local function cancelled()
  local f = io.open(outdir .. "cancel.txt", "r")
  if f then f:close(); return true end
  return false
end

-- stride-search: one value per player at a fixed spacing (one record per player, or one array per stat).
-- near.txt line:  stride 9,11,12 25.4 29.4 3.5   (squad-list slot of each player, then his value)
-- The value of the first token is the scan anchor; for every hit the others must sit at
-- anchor + (slot_j - slot_1) * S for one common S (4..4096). Decimals are tried as float32 and x10/x100 ints.
local function stride_search(line)
  local rest = line:gsub("^%s*stride%s*", "")
  local sl, vs = rest:match("^([%d,]+)%s+(.+)$")
  if not sl then log("fl26bridge: stride: bad line"); return end
  local slots, vals = {}, {}
  for n in sl:gmatch("%d+") do slots[#slots + 1] = tonumber(n) end
  for t in vs:gmatch("%-?%d+%.?%d*") do vals[#vals + 1] = { text = t, v = tonumber(t), dec = t:find(".", 1, true) ~= nil } end
  if #slots ~= #vals or #vals < 3 then log("fl26bridge: stride: need >=3 slots and as many values"); return end
  local kinds
  if vals[1].dec then kinds = { { "f", 1 }, { "i", 10 }, { "i", 100 } } else kinds = { { "i", 1 } } end
  local mbi = ffi.new("fl26b_mbi[1]")
  local results, nhit, summary = {}, 0, {}
  for _, kd in ipairs(kinds) do
    local kind, mul = kd[1], kd[2]
    local function target(j) if kind == "f" then return vals[j].v end; return math.floor(vals[j].v * mul + 0.5) end
    local widths
    if kind == "f" then widths = { 4 } elseif target(1) < 65536 then widths = { 2 } else widths = { 4 } end
    for _, w in ipairs(widths) do
      local ctype = (kind == "f") and "const float*" or (w == 1 and "const uint8_t*" or (w == 2 and "const uint16_t*" or "const uint32_t*"))
      local nh = 0
      local addr = 0
      while addr < 0x7FFFFFFFFFFF do
        if cancelled() or vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then break end
        local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
        local prot = mbi[0].Protect
        if mbi[0].State == 0x1000 and mbi[0].Type == 0x20000 and math.floor(prot / 0x100) % 2 == 0 and prot % 0x100 == 0x04 and size <= 0x40000000 then
          local p = ffi.cast(ctype, base)
          local t1 = target(1)
          for i = 0, math.floor(size / w) - 1 do
            local x = p[i]
            local hit
            if kind == "f" then hit = x > t1 - 0.06 and x < t1 + 0.06 else hit = (x == t1) end
            if hit then
              nh = nh + 1
              if nh <= 4000 then
                local a = base + i * w
                for S = w, 4096, w do
                  local ok = true
                  for j = 2, #vals do
                    local a2 = a + (slots[j] - slots[1]) * S
                    if a2 < base or a2 + w > base + size then ok = false; break end
                    local y = p[(a2 - base) / w]          -- typed pointer indexed directly: JIT-compilable
                    local tj = target(j)
                    if kind == "f" then
                      if not (y > tj - 0.06 and y < tj + 0.06) then ok = false; break end
                    elseif y ~= tj then ok = false; break end
                  end
                  if ok then results[#results + 1] = { a = a, S = S, kind = kind, mul = mul, w = w, base = base, size = size } end
                end
              end
            end
          end
        end
        addr = base + size
      end
      summary[#summary + 1] = string.format("%s x%d w%d: %d anchor hits", kind, mul, w, nh)
    end
  end
  log(string.format("fl26bridge: stride: %s -> %d result(s) [%s]", line, #results, table.concat(summary, "; ")))
  local rf = io.open(outdir .. "stride_result.txt", "w")
  if not rf then return end
  rf:write(string.format("%s\n%d result(s); %s\n", line, #results, table.concat(summary, "; ")))
  for r = 1, math.min(#results, 60) do
    local x = results[r]
    rf:write(string.format("== anchor 0x%X stride 0x%X (%d) kind %s x%d width %d region 0x%X+0x%X\n", x.a, x.S, x.S, x.kind, x.mul, x.w, x.base, x.size))
    local lo = math.max(x.base, x.a - 0x40)
    local bytes = ffi.string(ffi.cast("const char*", lo), math.min(0x100, x.base + x.size - lo))
    for o = 1, #bytes, 16 do
      local row = {}
      for k = o, math.min(o + 15, #bytes) do row[#row + 1] = string.format("%02X", bytes:byte(k)) end
      rf:write(string.format("  %+04d: %s\n", lo + o - 1 - x.a, table.concat(row, " ")))
    end
  end
  rf:close()
end

-- ui-model dump: the game's "playerStats" script command (code at 0x1404D43E0) reads G = *(0x143705E10),
-- U = *(G+0x50), and moves a row counter at U+0x3F330 (0..22). U should be the stats screen's data model.
-- near.txt line:  uimodel [tag]   -> bridge\ui_model_<tag>.bin (U .. U+0x50000, unreadable pages as zeros)
local function ui_dump(line)
  local tag = line:match("^%s*uimodel%s+(%S+)") or "a"
  local gp = safe_read(0x143705E10, 8)
  if not gp then log("fl26bridge: uimodel: cannot read the global"); return end
  local G = tonumber(ffi.cast("uint64_t*", ffi.cast("const char*", gp))[0])
  local up = G ~= 0 and safe_read(G + 0x50, 8)
  if not up then log(string.format("fl26bridge: uimodel: G=0x%X, cannot read G+0x50", G)); return end
  local U = tonumber(ffi.cast("uint64_t*", ffi.cast("const char*", up))[0])
  local sel = U ~= 0 and safe_read(U + 0x3F330, 4)
  local selv = sel and ffi.cast("uint32_t*", ffi.cast("const char*", sel))[0] or -1
  log(string.format("fl26bridge: uimodel: G=0x%X U=0x%X selected row (U+0x3F330) = %s", G, U, tostring(selv)))
  if U == 0 then return end
  local f = io.open(string.format("%sui_model_%s.bin", outdir, tag), "wb")
  if not f then return end
  local zero = string.rep("\0", 0x1000)
  for off = 0, 0x50000 - 1, 0x1000 do f:write(safe_read(U + off, 0x1000) or zero) end
  f:close()
  local info = io.open(outdir .. "ui_model_" .. tag .. ".txt", "w")
  if info then info:write(string.format("G=0x%X\nU=0x%X\nselected=%s\n", G, U, tostring(selv))); info:close() end
  log("fl26bridge: uimodel: wrote ui_model_" .. tag .. ".bin")
end

-- text-search: the numbers the screen shows (e.g. "14.1" speed, "13.0" distance) may exist in memory as text,
-- ASCII or UTF-16. near.txt line:  text 14.1 13.0 ...   -> places where the first token is found and at least
-- all-but-one of the others appear within 300 bytes, in the same encoding. Uses Lua string search on 4 MB chunks.
local function text_search(line)
  local toks = {}
  for t in (line:gsub("^%s*text%s*", "")):gmatch("%S+") do toks[#toks + 1] = t end
  if #toks < 2 then log("fl26bridge: text: need at least 2 tokens"); return end
  local encs = { { name = "ascii", f = function(s) return s end },
                 { name = "utf16", f = function(s) return (s:gsub(".", "%0\0")) end } }
  local mbi = ffi.new("fl26b_mbi[1]")
  local results, CH = {}, 4 * 1024 * 1024
  for _, enc in ipairs(encs) do
    local pats = {}
    for i, t in ipairs(toks) do pats[i] = enc.f(t) end
    local addr = 0
    while addr < 0x7FFFFFFFFFFF and #results < 300 do
      if cancelled() or vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then break end
      local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
      local prot = mbi[0].Protect
      if mbi[0].State == 0x1000 and mbi[0].Type == 0x20000 and math.floor(prot / 0x100) % 2 == 0 and prot % 0x100 == 0x04 and size <= 0x40000000 then
        local off = 0
        while off < size do
          local len = math.min(CH + 600, size - off)
          local s = ffi.string(ffi.cast("const char*", base + off), len)
          local init = 1
          while true do
            local a = s:find(pats[1], init, true)
            if not a or a > CH then break end
            local win = s:sub(math.max(1, a - 300), math.min(#s, a + 300))
            local found = 1
            for k = 2, #pats do if win:find(pats[k], 1, true) then found = found + 1 end end
            if found >= math.max(2, #toks - 1) then results[#results + 1] = { addr = base + off + a - 1, enc = enc.name, found = found } end
            init = a + 1
          end
          off = off + CH
        end
      end
      addr = base + size
    end
  end
  table.sort(results, function(x, y) return x.found > y.found end)
  log(string.format("fl26bridge: text: '%s' -> %d result(s)", table.concat(toks, " "), #results))
  local rf = io.open(outdir .. "text_result.txt", "w")
  if not rf then return end
  rf:write(string.format("%s\n%d result(s)\n", line, #results))
  for r = 1, math.min(#results, 30) do
    local x = results[r]
    rf:write(string.format("== 0x%X %s found %d/%d\n", x.addr, x.enc, x.found, #toks))
    local bytes = ffi.string(ffi.cast("const char*", x.addr - 0x40), 0x180)
    for o = 1, #bytes, 16 do
      local row, txt = {}, {}
      for k = o, math.min(o + 15, #bytes) do local c = bytes:byte(k); row[#row + 1] = string.format("%02X", c); txt[#txt + 1] = (c >= 32 and c < 127) and string.char(c) or "." end
      rf:write(string.format("  %+04d: %-48s %s\n", o - 1 - 0x40, table.concat(row, " "), table.concat(txt)))
    end
  end
  rf:close()
end

-- heat-search: the stats screen draws each player's heat map as a 15 x 10 grid. If the game stores it as
-- one number per zone, the grid's zero / non-zero shape is a very distinctive 150-element signature.
-- near.txt line:  heat <width 1|2|4> <150 chars of 0/1, 15 rows of 10, top to bottom>
-- All 8 orientations (row/column major, each flipped) are tried; a few mismatches are allowed because the
-- display rounds small values down to level 0.
local function heat_search(line)
  local ws, bits = line:match("^%s*heat%s+(%d+)%s+([01]+)")
  local w = tonumber(ws)
  if not w or (w ~= 1 and w ~= 2 and w ~= 4) or not bits or #bits ~= 150 then log("fl26bridge: heat: need 'heat <1|2|4> <150 chars of 0/1>'"); return end
  local grid = {}                      -- grid[r][c] = nonzero?
  for r = 0, 14 do grid[r] = {}; for c = 0, 9 do grid[r][c] = bits:sub(r * 10 + c + 1, r * 10 + c + 1) == "1" end end
  local nzTotal = 0
  for r = 0, 14 do for c = 0, 9 do if grid[r][c] then nzTotal = nzTotal + 1 end end end
  if nzTotal < 12 then log("fl26bridge: heat: only " .. nzTotal .. " non-zero zones; select a player with a bigger heat map"); return end
  -- the 8 memory layouts: mask[offset] = nonzero?
  local variants = {}
  for _, transposed in ipairs({ false, true }) do
    for _, fh in ipairs({ false, true }) do
      for _, fv in ipairs({ false, true }) do
        local mask = {}
        for r = 0, 14 do for c = 0, 9 do
          local rr, cc = fv and (14 - r) or r, fh and (9 - c) or c
          local off = transposed and (cc * 15 + rr) or (rr * 10 + cc)
          mask[off] = grid[r][c]
        end end
        variants[#variants + 1] = { mask = mask, name = string.format("%s%s%s", transposed and "colmajor" or "rowmajor", fh and "+flipH" or "", fv and "+flipV" or "") }
      end
    end
  end
  local allowed = 6
  local ctype = (w == 1 and "const uint8_t*") or (w == 2 and "const uint16_t*") or "const uint32_t*"
  local mbi = ffi.new("fl26b_mbi[1]")
  local results = {}
  for _, vr in ipairs(variants) do
    local nzIdx, zIdx = {}, {}
    for off = 0, 149 do if vr.mask[off] then nzIdx[#nzIdx + 1] = off else zIdx[#zIdx + 1] = off end end
    local head = {}                    -- the first 8 non-zero offsets: quick reject
    for k = 1, math.min(8, #nzIdx) do head[k] = nzIdx[math.floor((k - 1) * #nzIdx / math.min(8, #nzIdx)) + 1] end
    local addr = 0
    while addr < 0x7FFFFFFFFFFF do
      if cancelled() or vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then break end
      local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
      local prot = mbi[0].Protect
      if mbi[0].State == 0x1000 and mbi[0].Type == 0x20000 and math.floor(prot / 0x100) % 2 == 0 and prot % 0x100 == 0x04 and size <= 0x40000000 then
        local p = ffi.cast(ctype, base)
        for i = 0, math.floor(size / w) - 150 do
          local quick = 0
          for k = 1, #head do if p[i + head[k]] == 0 then quick = quick + 1; if quick > 2 then break end end end
          if quick <= 2 then
            local miss = quick
            for k = 1, #nzIdx do if p[i + nzIdx[k]] == 0 then miss = miss + 1 end end
            if miss <= allowed then
              for k = 1, #zIdx do if p[i + zIdx[k]] ~= 0 then miss = miss + 1; if miss > allowed + 20 then break end end end
              if miss <= allowed + 20 then results[#results + 1] = { a = base + i * w, miss = miss, variant = vr.name, base = base, size = size } end
            end
          end
          if #results >= 100 then break end
        end
      end
      addr = base + size
      if #results >= 100 then break end
    end
  end
  table.sort(results, function(x, y) return x.miss < y.miss end)
  log(string.format("fl26bridge: heat: width %d, %d non-zero zones -> %d result(s)", w, nzTotal, #results))
  local rf = io.open(outdir .. "heat_result.txt", "w")
  if not rf then return end
  rf:write(string.format("%s\n%d result(s)\n", line, #results))
  for r = 1, math.min(#results, 20) do
    local x = results[r]
    rf:write(string.format("== 0x%X variant %s mismatches %d region 0x%X+0x%X\n", x.a, x.variant, x.miss, x.base, x.size))
    local lo = math.max(x.base, x.a - 0x100)
    local bytes = ffi.string(ffi.cast("const char*", lo), math.min(0x600, x.base + x.size - lo))
    for o = 1, #bytes, 16 do
      local row = {}
      for k = o, math.min(o + 15, #bytes) do row[#row + 1] = string.format("%02X", bytes:byte(k)) end
      rf:write(string.format("  %+05d: %s\n", lo + o - 1 - x.a, table.concat(row, " ")))
    end
  end
  rf:close()
end

-- seq-search: one player's stats stored as a run of equal-width integers in screen order.
-- near.txt line:  seq <width 1|2|4> v1 v2 ... vN   -> positions where all but 4 of the N values match in order.
local function seq_search(line)
  local ws, rest = line:match("^%s*seq%s+(%d+)%s+(.+)$")
  local w = tonumber(ws)
  if not w or (w ~= 1 and w ~= 2 and w ~= 4) then log("fl26bridge: seq: bad width"); return end
  local vals = {}
  for n in rest:gmatch("%-?%d+") do vals[#vals + 1] = tonumber(n) end
  local N = #vals
  if N < 8 then log("fl26bridge: seq: need >= 8 values"); return end
  local allowed = 4
  local ctype = (w == 1 and "const uint8_t*") or (w == 2 and "const uint16_t*") or "const uint32_t*"
  local mbi = ffi.new("fl26b_mbi[1]")
  local results, nreg, addr = {}, 0, 0
  while addr < 0x7FFFFFFFFFFF do
    if cancelled() or vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then break end
    local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
    local prot = mbi[0].Protect
    if mbi[0].State == 0x1000 and mbi[0].Type == 0x20000 and math.floor(prot / 0x100) % 2 == 0 and prot % 0x100 == 0x04 and size <= 0x40000000 then
      nreg = nreg + 1
      local p = ffi.cast(ctype, base)
      for i = 0, math.floor(size / w) - N do
        local miss = 0
        for k = 1, N do
          if p[i + k - 1] ~= vals[k] then
            miss = miss + 1
            if miss > allowed then break end
          end
        end
        if miss <= allowed then
          results[#results + 1] = { a = base + i * w, miss = miss, base = base, size = size }
          if #results >= 200 then break end
        end
      end
    end
    addr = base + size
    if #results >= 200 then break end
  end
  table.sort(results, function(x, y) return x.miss < y.miss end)
  log(string.format("fl26bridge: seq: width %d, %d values, %d region(s) -> %d result(s) (<= %d misses)", w, N, nreg, #results, allowed))
  local rf = io.open(outdir .. "seq_result.txt", "w")
  if not rf then return end
  rf:write(string.format("%s\n%d result(s)\n", line, #results))
  for r = 1, math.min(#results, 40) do
    local x = results[r]
    rf:write(string.format("== 0x%X misses %d region 0x%X+0x%X\n", x.a, x.miss, x.base, x.size))
    local lo = math.max(x.base, x.a - 0x60)
    local bytes = ffi.string(ffi.cast("const char*", lo), math.min(0x200, x.base + x.size - lo))
    for o = 1, #bytes, 16 do
      local row = {}
      for k = o, math.min(o + 15, #bytes) do row[#row + 1] = string.format("%02X", bytes:byte(k)) end
      rf:write(string.format("  %+04d: %s\n", lo + o - 1 - x.a, table.concat(row, " ")))
    end
  end
  rf:close()
end

-- near-search v2: tokens with a decimal point (25.4) are searched as float32 (+-0.06), as value*10 and
-- value*100 integers; plain integers as u8/u16/u32. The rarest token is the scan anchor; if the first
-- anchor finds nothing the next one is tried. A result needs all but one token within +-0x100 bytes.
local function near_search()
  local nf = io.open(outdir .. "near.txt", "r")
  if not nf then log("fl26bridge: near: no near.txt"); return end
  local line = nf:read("*l") or ""
  nf:close()
  if line:match("^%s*stride") then return stride_search(line) end
  if line:match("^%s*seq") then return seq_search(line) end
  if line:match("^%s*heat") then return heat_search(line) end
  if line:match("^%s*text") then return text_search(line) end
  if line:match("^%s*uimodel") then return ui_dump(line) end
  local toks = {}
  for t in line:gmatch("%-?%d+%.?%d*") do toks[#toks + 1] = { text = t, v = tonumber(t), dec = t:find(".", 1, true) ~= nil } end
  if #toks < 3 then log("fl26bridge: near: need at least 3 numbers in near.txt"); return end
  for _, t in ipairs(toks) do
    if t.dec then t.reps = { { "f", t.v }, { "i", math.floor(t.v * 10 + 0.5) }, { "i", math.floor(t.v * 100 + 0.5) } }
    else t.reps = { { "i", t.v } } end
  end
  local need = math.max(2, #toks - 1)
  local anchors = {}
  for _, t in ipairs(toks) do if t.dec then anchors[#anchors + 1] = { "f", t.v, t.text .. " as float" } end end
  for _, t in ipairs(toks) do if t.dec then anchors[#anchors + 1] = { "i", math.floor(t.v * 10 + 0.5), t.text .. " x10 as integer" } end end
  local big
  for _, t in ipairs(toks) do if not t.dec and (not big or t.v > big.v) then big = t end end
  if big then anchors[#anchors + 1] = { "i", big.v, big.text .. " as integer" } end

  local W = 0x100
  local mbi = ffi.new("fl26b_mbi[1]")
  local byte = string.byte
  local function check(base, size, a)
    local lo, hi = math.max(base, a - W), math.min(base + size, a + W)
    local s = ffi.string(ffi.cast("const char*", lo), hi - lo)
    local n = #s
    local found, desc = 0, {}
    for _, t in ipairs(toks) do
      local where
      for _, r in ipairs(t.reps) do
        local v = r[2]
        if r[1] == "i" then
          if v >= 0 and v < 256 then
            for i = 1, n do if byte(s, i) == v then where = string.format("u8@%+d", lo + i - 1 - a); break end end
          end
          if not where and v >= 0 and v < 65536 then
            local b0, b1 = v % 256, math.floor(v / 256)
            for i = 1, n - 1 do if byte(s, i) == b0 and byte(s, i + 1) == b1 then where = string.format("u16@%+d", lo + i - 1 - a); break end end
          end
          if not where and v >= 0 then
            local b0, b1, b2, b3 = v % 256, math.floor(v / 256) % 256, math.floor(v / 65536) % 256, math.floor(v / 16777216) % 256
            for i = 1, n - 3 do
              if byte(s, i) == b0 and byte(s, i + 1) == b1 and byte(s, i + 2) == b2 and byte(s, i + 3) == b3 then
                where = string.format("u32@%+d", lo + i - 1 - a); break
              end
            end
          end
        else
          local start = lo + ((4 - lo % 4) % 4)
          for k = start, hi - 4, 4 do
            local fv = ffi.cast("const float*", k)[0]
            if fv > v - 0.06 and fv < v + 0.06 then where = string.format("f32@%+d(%.2f)", k - a, fv); break end
          end
        end
        if where then break end
      end
      if where then found = found + 1; desc[#desc + 1] = t.text .. "=" .. where end
    end
    return found, desc
  end

  local results, nhit, nreg, used = {}, 0, 0, "-"
  for _, an in ipairs(anchors) do
    results, nhit, nreg, used = {}, 0, 0, an[3]
    local kind, av = an[1], an[2]
    local addr = 0
    while addr < 0x7FFFFFFFFFFF do
      if cancelled() or vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then break end
      local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
      local prot = mbi[0].Protect
      if mbi[0].State == 0x1000 and mbi[0].Type == 0x20000 and math.floor(prot / 0x100) % 2 == 0 and prot % 0x100 == 0x04 and size <= 0x40000000 then
        nreg = nreg + 1
        local widths
        if kind == "f" then widths = { 4 } elseif av < 256 then widths = { 1 } elseif av < 65536 then widths = { 2, 4 } else widths = { 4 } end
        for _, w in ipairs(widths) do
          local p
          if kind == "f" then p = ffi.cast("const float*", base)
          elseif w == 1 then p = ffi.cast("const uint8_t*", base)
          elseif w == 2 then p = ffi.cast("const uint16_t*", base)
          else p = ffi.cast("const int32_t*", base) end
          for i = 0, math.floor(size / w) - 1 do
            local x = p[i]
            local hit
            if kind == "f" then hit = x > av - 0.06 and x < av + 0.06 else hit = (x == av) end
            if hit then
              nhit = nhit + 1
              if nhit <= 20000 then
                local a = base + i * w
                local found, desc = check(base, size, a)
                if found >= need then results[#results + 1] = { a = a, found = found, desc = desc, base = base, size = size } end
              end
            end
          end
        end
      end
      addr = base + size
    end
    if #results > 0 then break end
  end
  table.sort(results, function(x, y) return x.found > y.found end)
  log(string.format("fl26bridge: near: %d tokens, anchor '%s': %d regions, %d anchor hits, %d result(s) with >=%d tokens nearby",
                    #toks, used, nreg, nhit, #results, need))
  local rf = io.open(outdir .. "near_result.txt", "w")
  if not rf then return end
  rf:write(string.format("tokens %s ; anchor '%s' ; %d anchor hits ; need %d of %d\n", line, used, nhit, need, #toks))
  for r = 1, math.min(#results, 40) do
    local x = results[r]
    rf:write(string.format("== 0x%X found %d/%d  region 0x%X+0x%X : %s\n", x.a, x.found, #toks, x.base, x.size, table.concat(x.desc, " ")))
    local lo = math.max(x.base, x.a - 0x80)
    local bytes = ffi.string(ffi.cast("const char*", lo), math.min(0x200, x.base + x.size - lo))
    for o = 1, #bytes, 16 do
      local row = {}
      for k = o, math.min(o + 15, #bytes) do row[#row + 1] = string.format("%02X", bytes:byte(k)) end
      rf:write(string.format("  %+04d: %s\n", lo + o - 1 - x.a, table.concat(row, " ")))
    end
  end
  rf:close()
end

local last_near_trigger
local scorewrite_done
function m.make_key(ctx, filename)
  ticks = ticks + 1
  do   -- near-search trigger, checked on every tick (menus load few files)
    local nt = ""
    local nfh = io.open(outdir .. "near_trigger.txt", "r")
    if nfh then nt = nfh:read("*a") or ""; nfh:close() end
    if last_near_trigger == nil then last_near_trigger = nt end
    if nt ~= last_near_trigger then
      last_near_trigger = nt
      log("fl26bridge: near_trigger.txt changed -> near search")
      near_search()
    end
    -- the match-object search trigger is also checked on every tick (menus load few files)
    local trig = read_trigger()
    if last_trigger == nil then last_trigger = trig end
    if trig ~= last_trigger then
      last_trigger = trig
      log("fl26bridge: trigger.txt changed -> full match object search")
      m.find_match_object("f7")
    end
  end
  if ticks % 8 == 0 then
    local trig = read_trigger()
    if last_trigger == nil then last_trigger = trig end          -- ignore whatever was there at load
    if trig ~= last_trigger then
      last_trigger = trig
      log("fl26bridge: trigger.txt changed -> full match object search")
      m.find_match_object("f7")
    end
    local ok, s = sample()
    if ok then auto_snapshot(s) end
    -- TEST HOOK (inert without bridge\scorewrite.txt): overwrite the live score once the clock reaches `minute`
    if ok and s and s.ptr and s.period and s.period > 0 then
      local wf = io.open(outdir .. "scorewrite.txt", "r")
      if wf then
        local c = wf:read("*a") or ""; wf:close()
        local h, a = tonumber(c:match("home=(%d+)")), tonumber(c:match("away=(%d+)"))
        local mn = tonumber(c:match("minute=(%d+)")) or 80
        local clk = s.clock_minutes or 0
        if h and a and clk >= mn and clk < 120 and scorewrite_done ~= c then
          local addr = tonumber(ffi.cast("uintptr_t", s.ptr))
          local vt = safe_read(addr + 8, 8)
          local vtv = vt and tonumber(ffi.cast("uint64_t*", ffi.cast("const char*", vt))[0])
          if vtv == 0x142BE70B8 then
            local p = ffi.cast("uint32_t*", addr + 0x120)
            local before_h, before_a = p[0], ffi.cast("uint32_t*", addr + 0x124)[0]
            p[0] = h; ffi.cast("uint32_t*", addr + 0x124)[0] = a
            scorewrite_done = c
            log(string.format("fl26bridge: scorewrite at %d': %d-%d -> %d-%d", clk, before_h, before_a, h, a))
          else
            log("fl26bridge: scorewrite: vtable mismatch, not writing")
            scorewrite_done = c
          end
        end
      end
    end
    if ok and s and s.period and s.period > 0 and ticks % 64 == 0 then log("fl26bridge: stats " .. dump_table(s)) end
  end
  return nil
end

-- Copy of the whole 0xEAE28-byte match block (one file per tag, overwritten each match), for offline
-- analysis. safe_read returns nil instead of faulting if the block has been freed.
local function dump_block(tag)
  if not match_obj then log("fl26bridge: dump_block(" .. tag .. "): match object not known"); return end
  local rc = safe_read(match_obj - 8, 4)
  if not rc or ffi.cast("uint32_t*", ffi.cast("const char*", rc))[0] ~= 1 then
    log("fl26bridge: dump_block(" .. tag .. "): block gone"); return
  end
  local bytes = safe_read(match_obj - 8, 0xEAE28)
  if not bytes then log("fl26bridge: dump_block(" .. tag .. "): unreadable"); return end
  local f = io.open(outdir .. "block_" .. tag .. ".bin", "wb")
  if f then f:write(bytes); f:close() end
  log(string.format("fl26bridge: dump_block(%s): %d bytes from 0x%X", tag, #bytes, match_obj - 8))
end

-- result/stats screen files seen while the match runs (names only, once each), and a one-time block
-- dump when the player-stats screen is loaded
local seen_files, screen_done = {}, false
-- files whose contents are saved (once per session) when the game loads them: the stats-screen scripts
local CAPTURE = { "matchplayerstats", "matchstatsresult", "matchstatshalf", "matchresult.json",
                  "resultplayerstats", "playerstatsdata", "playerstats" }
local captured = {}
function m.data_ready(ctx, filename, addr, len, total_size, offset)
  local lower = filename:lower()
  for _, key in ipairs(CAPTURE) do
    if lower:find(key, 1, true) and addr and len and len > 0 and len <= 4 * 1024 * 1024 then
      local ck = filename .. "@" .. tostring(offset or 0)
      if not captured[ck] then
        captured[ck] = true
        local bytes = safe_read(addr, len)
        if bytes then
          local safe = filename:gsub("[^%w%.]", "_")
          local cf = io.open(string.format("%scap_%s_%d.bin", outdir, safe, offset or 0), "wb")
          if cf then cf:write(bytes); cf:close() end
          log(string.format("fl26bridge: captured %s (%d of %s bytes, offset %s)", filename, #bytes, tostring(total_size), tostring(offset)))
        end
      end
      break
    end
  end
  if (lower:find("result", 1, true) or lower:find("stat", 1, true) or lower:find("rating", 1, true)) and not seen_files[filename] then
    seen_files[filename] = true
    local f = io.open(outdir .. "files_seen.log", "a")
    if f then f:write(string.format("%s  clock %s:%s\n", filename, tostring(last and last.clock_minutes), tostring(last and last.clock_seconds))); f:close() end
    if lower:find("playerstat", 1, true) and not screen_done then screen_done = true; dump_block("screen") end
  end
  if filename == "common\\script\\flow\\Match\\MatchEnd.json" then
    m.find_match_object("end")
    dump_block("end")
    write_result("MatchEnd")
  elseif filename:find("MatchSetupRematch", 1, true) then log("fl26bridge: rematch setup") end
end

-- ---- value scanner (F8): finds where a number seen on screen lives in memory ----
local TYPES = { i8 = { 1, "int8_t" }, i16 = { 2, "int16_t" }, i32 = { 4, "int32_t" }, f32 = { 4, "float" } }
local CHUNK, HIT_CAP = 16 * 1024 * 1024, 2000000
local hits, nhits, hit_size, hit_type = nil, 0, 4, "i32"
local chunkbuf, exe_base

local function writable(mbi)
  if mbi.State ~= 0x1000 then return false end
  local p = mbi.Protect
  if math.floor(p / 0x100) % 2 == 1 then return false end       -- PAGE_GUARD
  local low = p % 0x100
  return low == 0x04 or low == 0x08 or low == 0x40 or low == 0x80
end

local function where(a)
  if exe_base and a >= exe_base and a < exe_base + 0x20000000 then return string.format("exe+0x%X", a - exe_base) end
  return "heap/other"
end

local function scan_first(tname, val)
  local sz, ct = TYPES[tname][1], TYPES[tname][2]
  chunkbuf = chunkbuf or ffi.new("uint8_t[?]", CHUNK)
  local p = ffi.cast(ct .. "*", chunkbuf)
  local got, mbi, proc = ffi.new("size_t[1]"), ffi.new("fl26b_mbi[1]"), ffi.C.GetCurrentProcess()
  hits, nhits, hit_size, hit_type = ffi.new("uint64_t[?]", HIT_CAP), 0, sz, tname
  local n, addr, scanned = 0, 0, 0
  while addr < 0x7FFFFFFFFFFF do
    if cancelled() or vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then break end
    local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
    if writable(mbi[0]) and size <= 0x40000000 then
      local off = 0
      while off < size do
        local len = math.min(CHUNK, size - off)
        if ffi.C.ReadProcessMemory(proc, ffi.cast("const void*", base + off), chunkbuf, len, got) ~= 0 then
          local cnt = math.floor(tonumber(got[0]) / sz)
          for i = 0, cnt - 1 do
            if p[i] == val then
              if n < HIT_CAP then hits[n] = base + off + i * sz end
              n = n + 1
            end
          end
        end
        off = off + len
      end
      scanned = scanned + size
    end
    addr = base + size
  end
  nhits = math.min(n, HIT_CAP)
  log(string.format("fl26bridge: scan first %s %s -> %d hits (%d MB scanned)%s", tname, tostring(val), n,
                    math.floor(scanned / 1048576), n > HIT_CAP and " -- TOO MANY, truncated" or ""))
end

local function scan_next(tname, val)
  if not hits then log("fl26bridge: scan next: no earlier hits (run 'first' first)"); return end
  local sz, ct = hit_size, TYPES[hit_type][2]
  local kept = 0
  for i = 0, nhits - 1 do
    local b = safe_read(tonumber(hits[i]), sz)
    if b and ffi.cast(ct .. "*", ffi.cast("const char*", b))[0] == val then hits[kept] = hits[i]; kept = kept + 1 end
  end
  log(string.format("fl26bridge: scan next %s -> %d of %d hits remain", tostring(val), kept, nhits))
  nhits = kept
end

local function scan_report(tag)
  local f = io.open(outdir .. "scan_hits.txt", "w")
  if not f then return end
  f:write(string.format("-- %s: %d hits, type %s\n", tag, nhits, hit_type))
  for i = 0, math.min(nhits, 5000) - 1 do
    local a = tonumber(hits[i])
    f:write(string.format("0x%X  %s\n", a, where(a)))
  end
  f:close()
end

local function scan_dump()
  local f = io.open(outdir .. "scan_dump.txt", "w")
  if not f then return end
  for i = 0, math.min(nhits, 300) - 1 do
    local a = tonumber(hits[i])
    local b = safe_read(a - 128, 256)
    if b then
      f:write(string.format("== 0x%X (%s) ; bytes from -128\n", a, where(a)))
      for o = 1, #b, 16 do
        local row = {}
        for k = o, math.min(o + 15, #b) do row[#row + 1] = string.format("%02X", b:byte(k)) end
        f:write(string.format("%+4d: %s\n", o - 129, table.concat(row, " ")))
      end
    end
  end
  f:close()
  log("fl26bridge: scan dump written")
end

local function run_scan_file()
  local f = io.open(outdir .. "scan.txt", "r")
  if not f then log("fl26bridge: no scan.txt"); return end
  exe_base = exe_base or tonumber(ffi.cast("uintptr_t", ffi.C.GetModuleHandleA(nil)))
  for line in f:lines() do
    line = line:gsub("^%s+", "")
    if line ~= "" and line:sub(1, 1) ~= "#" then
      local cmd, tname, val = line:match("^(%a+)%s+(%a%d*)%s+(-?[%d%.]+)")
      if (cmd == "first" or cmd == "next") and TYPES[tname] and tonumber(val) then
        if cmd == "first" then scan_first(tname, tonumber(val)) else scan_next(tname, tonumber(val)) end
        scan_report(line)
      elseif line:match("^dump") then scan_dump()
      elseif line:match("^reset") then hits, nhits = nil, 0; log("fl26bridge: scan reset")
      else log("fl26bridge: scan.txt: cannot parse: " .. line) end
    end
  end
  f:close()
end

-- ---- F7: find the match object in this process (no admin needed) ----
-- The game allocates one 0xEAE28-byte block per match: u32 refcount 1 at block+0, match object at
-- block+8, stats object at obj+0x25E18, score bytes (home, away) at obj+0x25FAF/+0x25FB0.
local BLOCK_LEN = 0xEAE28
function m.find_match_object(tag)
  tag = tag or "f7"
  if not ffi then return end
  -- score-independent: the match object's constructor (0x140A6F240) sets dword 2 at obj+0x249D8 and
  -- qword 0xFF at obj+0x249DC, and the block starts with u32 refcount 1. Stage 2 relaxes to the
  -- refcount alone if no block still carries those constructor values.
  local s = match.stats()
  if type(s) ~= "table" then s = {} end
  local mbi = ffi.new("fl26b_mbi[1]")
  local found, regions, loose, found_region, fscore = {}, 0, {}, nil, {}
  local function region_at(addr)
    if vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) == 0 then return nil end
    local base, size = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress)), tonumber(mbi[0].RegionSize)
    local prot = mbi[0].Protect
    local ok = mbi[0].State == 0x1000 and math.floor(prot / 0x100) % 2 == 0 and prot % 0x100 == 0x04 and size >= BLOCK_LEN
    return base, size, ok
  end
  local function scan_region(base, size)
    regions = regions + 1
    local p32 = ffi.cast("uint32_t*", base)
    local p8 = ffi.cast("uint8_t*", base)
    for j = 0, size - BLOCK_LEN, 8 do
      if p32[j / 4] == 1 then
        local o = j + 8
        local a = o + 0x25E18                       -- stats object
        local sc = 0
        -- constructor values (may be overwritten later in a match)
        if p32[(o + 0x249D8) / 4] == 2 and tonumber(ffi.cast("uint64_t*", base + o + 0x249DC)[0]) == 0xFF then sc = sc + 3 end
        -- fixed dword pattern seen at A+0x28: FF,2,FF,2,FF,0xB
        if p32[(a + 0x28) / 4] == 0xFF and p32[(a + 0x2C) / 4] == 2 and p32[(a + 0x30) / 4] == 0xFF
           and p32[(a + 0x34) / 4] == 2 and p32[(a + 0x38) / 4] == 0xFF and p32[(a + 0x3C) / 4] == 0xB then sc = sc + 3 end
        -- both 11-slot arrays hold small counts
        local small = true
        for k = 0, 10 do
          if p8[a + 0x104 + k] > 60 or p8[a + 0x16C + k] > 60 then small = false; break end
        end
        if small then sc = sc + 1 end
        -- score bytes agree with match.stats()
        if s.home_score and p8[a + 0x197] == s.home_score and p8[a + 0x198] == s.away_score then sc = sc + 1 end
        if sc >= 4 then
          found[#found + 1] = base + o
          fscore[base + o] = sc
          found_region = base
          if #found >= 40 then break end
        elseif #loose < 20 then
          loose[#loose + 1] = base + o
        end
      end
    end
  end
  -- fast path: the one region where the object was found earlier in this game session
  if obj_region then
    local base, size, ok = region_at(obj_region)
    if base and ok then scan_region(base, size) end
  end
  if #found == 0 and tag ~= "f7" then
    -- automatic runs never do the full scan: it walks several GB on the game thread and freezes the game
    log("fl26bridge: match object search (" .. tag .. ") skipped: not in the remembered region; press F7 once")
    return
  end
  if #found == 0 then
    loose, regions = {}, 0
    local addr = 0
    while addr < 0x7FFFFFFFFFFF do
      local base, size, ok = region_at(addr)
      if not base then break end
      if ok then scan_region(base, size) end
      addr = base + size
      if #found >= 20 then break end
    end
  end
  -- keep only the best-scoring candidates
  local best = 0
  for _, o in ipairs(found) do if fscore[o] > best then best = fscore[o] end end
  local top = {}
  for _, o in ipairs(found) do if fscore[o] == best then top[#top + 1] = o end end
  found = top
  local strict = #found
  if strict == 1 then
    match_obj = found[1]; obj_region = found_region
    -- remember the region across module reloads (same game process only)
    local rf = io.open(outdir .. "objregion.txt", "w")
    if rf then rf:write(string.format("%d\n", obj_region)); rf:close() end
    if tag == "f7" then dump_block("f7") end      -- whole block, for offline analysis
  end
  if best > 0 then log(string.format("fl26bridge: best match object score %d (of 8) with %d candidate(s)", best, strict)) end
  if #found == 0 then found = loose end
  log(string.format("fl26bridge: F7: %d candidate regions, %d strict and %d loose match object candidate(s); stats() score %s-%s",
                    regions, strict, #loose, tostring(s.home_score), tostring(s.away_score)))
  local f = io.open(outdir .. "matchobj_" .. tag .. ".txt", "w")
  if not f then return end
  f:write(string.format("stats() score %s-%s clock %s:%s; %d strict, %d loose candidates (loose used only when no strict)\n",
                        tostring(s.home_score), tostring(s.away_score), tostring(s.clock_minutes), tostring(s.clock_seconds), strict, #loose))
  for _, obj in ipairs(found) do
    f:write(string.format("== object 0x%X (block 0x%X)\n", obj, obj - 8))
    local a = obj + 0x25E18
    local bytes = ffi.string(ffi.cast("const char*", a), 0x400)
    for o = 1, #bytes, 16 do
      local row = {}
      for k = o, math.min(o + 15, #bytes) do row[#row + 1] = string.format("%02X", bytes:byte(k)) end
      f:write(string.format("A+%03X: %s\n", o - 1, table.concat(row, " ")))
    end
  end
  f:close()
end

function m.key_down(ctx, vkey)
  -- any key press is logged once, so we can see which keys reach the module
  if vkey ~= last_key_logged then last_key_logged = vkey; log(string.format("fl26bridge: key 0x%X", vkey)) end
  -- F7, Insert or Home: full match-object search (freezes the game for up to a minute)
  if vkey == 0x76 or vkey == 0x2D or vkey == 0x24 then m.find_match_object("f7") end
  if vkey == 0x77 then run_scan_file() end   -- F8
  if vkey == 0x78 then   -- F9
    local ok, s = sample()
    log("fl26bridge: F9 stats ok=" .. tostring(ok) .. " " .. (type(s) == "table" and dump_table(s) or tostring(s)))
    write_result("F9")
  end
end

function m.init(ctx)
  if ffi == nil then log("fl26bridge: global ffi is nil -- set luajit.ext.enabled = 1"); return end
  ffi.cdef([[
    void* GetCurrentProcess(void);
    int   ReadProcessMemory(void*, const void*, void*, size_t, size_t*);
    void* GetModuleHandleA(const char*);
    typedef struct { void* BaseAddress; void* AllocationBase; uint32_t AllocationProtect; uint16_t PartitionId;
                     size_t RegionSize; uint32_t State; uint32_t Protect; uint32_t Type; } fl26b_mbi;
    void* GetProcAddress(void*, const char*);
    typedef size_t (*fl26b_vq_t)(const void*, fl26b_mbi*, size_t);
  ]])
  vq = ffi.cast("fl26b_vq_t", ffi.C.GetProcAddress(ffi.C.GetModuleHandleA("kernel32.dll"), "VirtualQuery"))
  outdir = ctx.sider_dir:gsub("[/\\]+$", "") .. "\\bridge\\"
  do   -- region where the match object was found before this reload (valid only in the same game process)
    local rf = io.open(outdir .. "objregion.txt", "r")
    if rf then obj_region = tonumber(rf:read("*l")); rf:close() end
    -- re-adopt a match object from the last dump files if it is still alive (refcount 1 just before it)
    for _, tag in ipairs({ "f7", "start", "end" }) do
      local mf = io.open(outdir .. "matchobj_" .. tag .. ".txt", "r")
      if mf then
        local txt = mf:read("*a") or ""
        mf:close()
        local hex = txt:match("== object 0x(%x+)")
        local addr = hex and tonumber(hex, 16)
        if addr then
          local rc = safe_read(addr - 8, 4)
          if rc and ffi.cast("uint32_t*", ffi.cast("const char*", rc))[0] == 1 then
            match_obj = addr
            local mbi = ffi.new("fl26b_mbi[1]")
            if vq(ffi.cast("const void*", addr), mbi, ffi.sizeof(mbi[0])) ~= 0 then
              obj_region = tonumber(ffi.cast("uintptr_t", mbi[0].BaseAddress))
            end
            log(string.format("fl26bridge: re-adopted match object 0x%X from matchobj_%s.txt", addr, tag))
            break
          end
        end
      end
    end
  end
  ctx.register("set_teams", m.set_teams)
  ctx.register("livecpk_make_key", m.make_key)
  ctx.register("livecpk_data_ready", m.data_ready)
  ctx.register("key_down", m.key_down)
  log("fl26bridge: loaded, output " .. outdir)
end

return m
