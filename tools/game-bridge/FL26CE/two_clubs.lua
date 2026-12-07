-- Two fixed test clubs (Chornomorets Odesa 71933, Polissia Zhytomyr 71944): read their squads, and (only on explicit request)
-- overwrite names/abilities in game memory. Cheat Engine Lua 5.3, loaded through the FL26CE bridge (cmd.lua -> dofile this file).
-- Memory only: a game restart reverts everything. Built on FL26Inject\fl26_squad.lua / NOTES.md (layout verified on FL26 on
-- 2026-10-26/27; NOT yet run on FL27, whose engine code is byte-identical around these structures, but verify with T.dump() first).
--
-- Layout used (see FL26Inject\NOTES.md):
--   club record (found by its zero-padded UTF-8 name at the record start): squad list at +0x148, 30 entries of 8 bytes
--   {u32 0x2760 marker, u32 player id}; 3-letter code at +0x202.  Several copies of a club record can exist (UI copies and the
--   match copy): the script lists them all and writes the copies that validate.
--   player record: 380 (0x17C) bytes, table sorted by id, ids at rec+0x10 and rec+0x14 (equal), full name at rec+0x18 (0x3D bytes),
--   short names at rec+0x55 and rec+0x92, ability block at rec-0x20 (36 bytes): 25 seven-bit abilities (ABIL below),
--   registered position = (dword at rec-0x20+4) >> 28 (0 GK, 1 CB, 2 LB, 3 RB, 4 DMF, 5 CMF, 6 LMF, 7 RMF, 8 AMF, 9 LWF, 10 RWF, 11 SS, 12 CF).
--
-- Usage (each line goes into FL26CE\cmd.lua, output appears in FL26CE\out.txt and FL26CE\two_clubs_report.txt):
--   T = dofile([[C:\Games\spfl26\FL26CE\two_clubs.lua]])
--   T.status()                      -- is CE attached to the game
--   T.dump()                        -- READ-ONLY: clubs, squads, names, positions, abilities (a scan of ~1 min per club name)
--   T.apply(spec, 'WRITE')          -- writes (backup first); spec = dofile(...two_clubs_spec.lua), see example at the end
--   T.restore([[...backup file...]]) -- puts the saved bytes back
local T = {}
local DIR = [[C:\Games\spfl26\FL26CE\]]
T.CLUBS = {
  { id = 71933, names = { 'Chornomorets Odesa', 'Chornomorets' } },
  { id = 71944, names = { 'Polissia Zhytomyr', 'Polissya Zhytomyr', 'Polissia', 'Polissya' } },
}
local STRIDE = 380
local SQUAD_OFF, SQUAD_N, MARKER = 0x148, 30, 0x2760
local ABIL = { {3,0},{4,0},{4,7},{4,14},{4,21},{8,0},{8,7},{8,14},{8,21},{12,0},{12,7},{12,14},{12,21},
               {16,0},{16,7},{16,14},{16,21},{20,0},{20,7},{20,14},{20,21},{24,0},{24,7},{24,14},{24,21} }

local report = {}
local function P(...)
  local parts = {}
  for i = 1, select('#', ...) do parts[#parts + 1] = tostring((select(i, ...))) end
  local line = table.concat(parts, ' ')
  report[#report + 1] = line
  out(line)
end
local function save_report(tag)
  local f = io.open(DIR .. 'two_clubs_report.txt', 'a')
  if f then f:write('=== ', os.date('%Y-%m-%d %H:%M:%S'), ' ', tag, '\n', table.concat(report, '\n'), '\n'); f:close() end
  report = {}
end
local function hexs(s) local t = {} for i = 1, #s do t[#t + 1] = string.format('%02X', s:byte(i)) end return table.concat(t, ' ') end
local function dword_hex(x) return hexs(string.pack('<I4', x)) end
-- readString stops at NUL, so only control characters can make a string unprintable; UTF-8 accents (bytes >= 0x80) are fine
local function printable(s) return s ~= nil and #s >= 2 and s:find('[\1-\31]') == nil end

function T.status()
  local pid = getOpenedProcessID()
  P('attached process id:', pid, ' name:', tostring(process))
  return pid
end

-- ---------- club records ----------
-- two layouts, relative to the club NAME address: FL26 (list after the name, marker 0x2760, code at +0x202) and
-- FL27 (found 2026-11-13: list 0x548 bytes BEFORE the name, marker 0x68C30000, 3-letter code at +0x46, e.g. "CHO")
local LAYOUTS = {
  -- FL27: the marker differs per club/league (0x68C30000 for the Ukrainian clubs, 0x00960000 for the new App Test Clubs):
  -- accept any non-zero value with low 16 bits zero that is identical in all entries (m0 = the first entry's value)
  { name = 'FL27', off = -0x548, code = 0x46,  marker = function(d0, m0) return d0 == m0 and d0 ~= 0 and (d0 & 0xFFFF) == 0 end },
  { name = 'FL26', off = SQUAD_OFF, code = 0x202, marker = function(d0) return d0 == MARKER end },
}
local function squad_ids(a)
  local best_ids, best_valid, best = nil, 0, nil
  for _, L in ipairs(LAYOUTS) do
    local ids, valid = {}, 0
    local m0 = readInteger(a + L.off)
    for i = 0, SQUAD_N - 1 do
      local d0, d1 = readInteger(a + L.off + i * 8), readInteger(a + L.off + i * 8 + 4)
      local id
      if d0 and L.marker(d0, m0) and d1 and d1 > 0 and d1 < 0x1000000 then id = d1 end
      ids[i + 1] = id or 0
      if id then valid = valid + 1 end
    end
    if valid > best_valid then best_ids, best_valid, best = ids, valid, L end
  end
  return best_ids or {}, best_valid, best
end

-- every validated copy of the club record: { addr=, ids=, valid= }
function T.find_club_copies(club)
  local found, seen = {}, {}
  for _, nm in ipairs(club.names) do
    local res = AOBScan(hexs(nm) .. ' 00', '+W-C', 0, '1')
    if res then
      for i = 0, res.Count - 1 do
        local a = tonumber(res[i], 16)
        if not seen[a] then                                       -- path strings etc. fail the squad-list validation below
          seen[a] = true
          local ids, valid, L = squad_ids(a)
          if valid >= 10 then found[#found + 1] = { addr = a, ids = ids, valid = valid, name = nm, layout = L } end
        end
      end
      res.destroy()
    end
  end
  return found
end

-- ---------- player table ----------
local function rec_id(rec)
  local a, b = readInteger(rec + 0x10), readInteger(rec + 0x14)
  if a and a == b and a > 0 and a < 0x1000000 then return a end
  return nil
end
local function rec_ok(rec)
  return rec_id(rec) and printable(readString(rec + 0x18, 0x3D))
end

-- a record of the table that holds player `id`, found by scanning for the id pair (id,id) at rec+0x10
local function find_seed(id)
  local res = AOBScan(dword_hex(id) .. ' ' .. dword_hex(id), '+W-C', 0, '4')
  local best
  if res then
    for i = 0, res.Count - 1 do
      local rec = tonumber(res[i], 16) - 0x10
      if rec_ok(rec) then best = rec; break end
    end
    res.destroy()
  end
  return best
end

-- bounds of the id-sorted run of records around `seed`
local function table_bounds(seed)
  local lo, hi = seed, seed
  local prev = rec_id(seed)
  while true do local r = lo - STRIDE; local id = rec_ok(r) and rec_id(r); if not id or id >= prev then break end; lo = r; prev = id end
  prev = rec_id(seed)
  while true do local r = hi + STRIDE; local id = rec_ok(r) and rec_id(r); if not id or id <= prev then break end; hi = r; prev = id end
  return lo, hi
end

local function find_rec(lo, hi, id)
  local a, b = 0, (hi - lo) // STRIDE
  while a <= b do
    local m = (a + b) // 2
    local rec = lo + m * STRIDE
    local v = rec_id(rec)
    if v == id then return rec end
    if not v then return nil end
    if v < id then a = m + 1 else b = m - 1 end
  end
  return nil
end

-- table cache per seed table
local tables = {}
local function table_for(ids)
  for _, id in ipairs(ids) do
    if id > 0 then
      for _, t in ipairs(tables) do local r = find_rec(t.lo, t.hi, id); if r then return t end end
      local seed = find_seed(id)
      if seed then
        local lo, hi = table_bounds(seed)
        local t = { lo = lo, hi = hi, n = (hi - lo) // STRIDE + 1 }
        tables[#tables + 1] = t
        P(string.format('player table: %X .. %X (%d records) found through id %d', lo, hi, t.n, id))
        if find_rec(lo, hi, id) then return t end
      end
    end
  end
  return nil
end

local function read_player(rec)
  local D = rec - 0x20
  local v = {}
  for i, f in ipairs(ABIL) do
    local w = (i == 1) and (readBytes(D + 3, 1) or 0) or (readInteger(D + f[1]) or 0)
    v[i] = (w >> f[2]) & 0x7F
  end
  local pos = ((readInteger(D + 4) or 0) >> 28) & 0xF
  return { id = rec_id(rec), name = readString(rec + 0x18, 0x3D), short = readString(rec + 0x55, 0x3D), pos = pos, abil = v }
end

-- ---------- READ-ONLY dump ----------
function T.dump()
  report = {}
  P('two_clubs dump (read-only) ', os.date('%H:%M:%S'))
  T.status()
  local result = {}
  for _, club in ipairs(T.CLUBS) do
    local t0 = os.clock()
    local copies = T.find_club_copies(club)
    P(string.format('club %d (%s): %d validated record copies (%.0f s)', club.id, club.names[1], #copies, os.clock() - t0))
    for ci, c in ipairs(copies) do
      local code = readString(c.addr + c.layout.code, 3) or '?'
      P(string.format('  copy %d at %X  name "%s" code %s  squad entries %d  layout %s', ci, c.addr, c.name, code, c.valid, c.layout.name))
    end
    if #copies > 0 then
      local c = copies[1]
      local tbl = table_for(c.ids)
      if not tbl then P('  no player table found for this squad') else
        for i, id in ipairs(c.ids) do
          if id > 0 then
            local rec = find_rec(tbl.lo, tbl.hi, id)
            if rec then
              local p = read_player(rec)
              P(string.format('  %2d id %-7d pos %2d  "%s" / "%s"  abil %s', i, id, p.pos, p.name or '?', p.short or '?', table.concat(p.abil, ',')))
            else
              P(string.format('  %2d id %-7d (not in this player table chunk)', i, id))
            end
          end
        end
      end
    end
    result[club.id] = copies
  end
  save_report('dump')
  return result
end

-- ---------- EXPORT (read-only): the real squads as a spec file usable by T.apply_ids ----------
-- Writes `path` = a Lua file `return { A = {club='...', code='..', players={ {name=,short=,pos=,abil={25}}, ... }}, B = {...} }`
-- for T.CLUBS[1] (key A) and T.CLUBS[2] (key B).  Only players whose record is in the table are exported, squad order kept.
function T.export(path)
  report = {}
  local keys, outt = { 'A', 'B' }, {}
  for ci, club in ipairs(T.CLUBS) do
    local copies = T.find_club_copies(club)
    if #copies == 0 then P('export: club ' .. club.id .. ' not found'); return false end
    local c = copies[1]
    local tbl = table_for(c.ids)
    if not tbl then P('export: no player table for club ' .. club.id); return false end
    local s = { '  ' .. keys[ci] .. ' = { club = ' .. string.format('%q', c.name) .. ', code = ' .. string.format('%q', readString(c.addr + c.layout.code, 3) or '') .. ', players = {\n' }
    local n = 0
    for i, id in ipairs(c.ids) do
      local rec = id > 0 and find_rec(tbl.lo, tbl.hi, id)
      if rec then
        local p = read_player(rec); n = n + 1
        s[#s + 1] = string.format('    { id = %d, pos = %d, name = %q, short = %q, abil = { %s } },\n', id, p.pos, p.name or '', p.short or '', table.concat(p.abil, ','))
      end
    end
    s[#s + 1] = '  } },\n'
    outt[#outt + 1] = table.concat(s)
    P(string.format('export: club %d "%s": %d players', club.id, c.name, n))
  end
  local f = io.open(path, 'w'); f:write('return {\n' .. table.concat(outt) .. '}\n'); f:close()
  P('export: written ' .. path)
  save_report('export')
  return true
end

-- EXPORT by explicit ids (read-only), e.g. the ids of a team's PlayerAssignment rows: spec = { A = {club='..', ids={...}}, B = {...} }
function T.export_ids(path, spec)
  report = {}
  local outt = {}
  for _, key in ipairs({ 'A', 'B' }) do
    local cs = spec[key]
    local tbl = table_for(cs.ids)
    if not tbl then P('export_ids: no player table for ' .. key); return false end
    local s = { '  ' .. key .. ' = { club = ' .. string.format('%q', cs.club or key) .. ', code = "", players = {\n' }
    local n = 0
    for _, id in ipairs(cs.ids) do
      local rec = find_rec(tbl.lo, tbl.hi, id)
      if rec then
        local p = read_player(rec); n = n + 1
        s[#s + 1] = string.format('    { id = %d, pos = %d, name = %q, short = %q, abil = { %s } },\n', id, p.pos, p.name or '', p.short or '', table.concat(p.abil, ','))
      else P('export_ids: ' .. key .. ' id ' .. id .. ' not in the table') end
    end
    s[#s + 1] = '  } },\n'
    outt[#outt + 1] = table.concat(s)
    P(string.format('export_ids: %s "%s": %d of %d players', key, cs.club or key, n, #cs.ids))
  end
  local f = io.open(path, 'w'); f:write('return {\n' .. table.concat(outt) .. '}\n'); f:close()
  P('export_ids: written ' .. path)
  save_report('export_ids')
  return true
end

-- ---------- backup / restore ----------
local function backup_ranges(ranges, tag)
  local stamp = os.date('%Y%m%d_%H%M%S')
  local path = DIR .. 'two_clubs_backup_' .. stamp .. '.txt'
  local f = io.open(path, 'w')
  for _, r in ipairs(ranges) do
    local b = readBytes(r[1], r[2], true)
    if b then
      local t = {}
      for i = 1, #b do t[i] = string.format('%02X', b[i]) end
      f:write(string.format('%X %d %s\n', r[1], r[2], table.concat(t)))
    end
  end
  f:close()
  P('backup saved: ' .. path)
  return path
end

function T.restore(path)
  local f = io.open(path, 'r')
  if not f then P('restore: cannot open ' .. tostring(path)); return false end
  local n = 0
  for line in f:lines() do
    local addr, len, hex = line:match('^(%x+) (%d+) (%x+)$')
    if addr then
      local bytes = {}
      for i = 1, #hex, 2 do bytes[#bytes + 1] = tonumber(hex:sub(i, i + 1), 16) end
      writeBytes(tonumber(addr, 16), bytes); n = n + 1
    end
  end
  f:close(); P('restore: wrote back ' .. n .. ' ranges from ' .. path)
  save_report('restore')
  return true
end

-- ---------- WRITE (guarded) ----------
local function setstr(addr, s, maxlen)
  local t = {}
  for i = 1, maxlen do t[i] = (i <= #s) and s:byte(i) or 0 end
  writeBytes(addr, t)
end

local function write_player(rec, p)
  if p.name then
    setstr(rec + 0x18, p.name:sub(1, 0x3C), 0x3D)
    local short = (p.short or p.name):sub(1, 0x3C)
    setstr(rec + 0x55, short, 0x3D)
    setstr(rec + 0x92, short, 0x3D)
  end
  local D = rec - 0x20
  if p.abil then
    for i, f in ipairs(ABIL) do
      local val = math.max(0, math.min(127, math.floor(p.abil[i] or 0)))
      if i == 1 then
        writeBytes(D + 3, ((readBytes(D + 3, 1) or 0) & 0x80) | val)
      else
        local old = readInteger(D + f[1]) or 0
        local mask = 0x7F << f[2]
        writeInteger(D + f[1], (old & ~mask) | (val << f[2]))
      end
    end
  end
  if p.pos then
    local old = readInteger(D + 4) or 0
    writeInteger(D + 4, (old & 0x0FFFFFFF) | ((p.pos & 0xF) << 28))
  end
end

-- spec = { [71933] = { name = 'My Club', players = { { name=, short=, pos=, abil = {25 numbers} }, ... } }, [71944] = {...} }
function T.apply(spec, confirm)
  report = {}
  if confirm ~= 'WRITE' then
    P('apply: refusing to write; call T.apply(spec, "WRITE") after checking T.dump()')
    save_report('apply refused'); return false
  end
  local ranges, plan = {}, {}
  for _, club in ipairs(T.CLUBS) do
    local cs = spec[club.id]
    if cs then
      local copies = T.find_club_copies(club)
      if #copies == 0 then P('club ' .. club.id .. ': no validated record copy found; skipped') else
        local tbl = table_for(copies[1].ids)
        if not tbl then P('club ' .. club.id .. ': no player table; skipped') else
          local jobs = {}
          for i, p in ipairs(cs.players or {}) do
            local id = copies[1].ids[i]
            local rec = id and id > 0 and find_rec(tbl.lo, tbl.hi, id)
            if rec then jobs[#jobs + 1] = { rec = rec, p = p, id = id } ; ranges[#ranges + 1] = { rec - 0x20, STRIDE + 0x20 }
            else P(string.format('club %d slot %d: squad id %s is not in the player table; skipped', club.id, i, tostring(id))) end
          end
          if cs.name then for _, c in ipairs(copies) do ranges[#ranges + 1] = { c.addr, 0x40 } end end
          plan[#plan + 1] = { club = club, cs = cs, copies = copies, jobs = jobs }
        end
      end
    end
  end
  if #plan == 0 then P('apply: nothing to do'); save_report('apply'); return false end
  backup_ranges(ranges, 'apply')
  for _, pl in ipairs(plan) do
    if pl.cs.name then
      for _, c in ipairs(pl.copies) do setstr(c.addr, pl.cs.name:sub(1, 30), #pl.cs.name:sub(1, 30) + 1) end   -- name + terminator only
      P(string.format('club %d: name set to "%s" in %d copies', pl.club.id, pl.cs.name:sub(1, 30), #pl.copies))
    end
    for _, j in ipairs(pl.jobs) do write_player(j.rec, j.p) end
    P(string.format('club %d: wrote %d players', pl.club.id, #pl.jobs))
  end
  save_report('apply')
  return true
end

-- ---------- WRITE by player ids (for the permanent App Test Clubs world; verified in game 2026-11-14) ----------
-- spec[key] = { ids = {player ids}, namefmt = 'Alpha %02d', shortfmt = 'ALPHA %02d', strength = 85,
--               rename_from = {'App Test Clubs 01'}, name = 'Alpha FC' }
-- Each player keeps his registered position; abilities are generated from `strength` (goalkeepers get it in the 5 goalkeeping
-- fields and 40 elsewhere, outfield players the other way round). Everything is written in memory only; backup first.
local function gen_abil(pos, s)
  local a = {}
  for i = 1, 25 do a[i] = s end
  local gk = { 3, 15, 16, 17, 18 }
  if pos == 0 then for i = 1, 25 do a[i] = 40 end; for _, i in ipairs(gk) do a[i] = s end
  else for _, i in ipairs(gk) do a[i] = 40 end end
  return a
end

local function name_hits(old)
  local res = AOBScan(hexs(old) .. ' 00', '+W-C', 0, '1')
  local out_ = {}
  if res then
    for i = 0, res.Count - 1 do
      local a = tonumber(res[i], 16)
      local before = readBytes(a - 1, 1)
      if before ~= 92 and before ~= 47 then out_[#out_ + 1] = a end    -- skip path strings (\ and /)
    end
    res.destroy()
  end
  return out_
end

function T.apply_ids(spec, confirm)
  report = {}
  if confirm ~= 'WRITE' then P('apply_ids: refusing to write; pass "WRITE"'); save_report('apply_ids refused'); return false end
  local ranges, plan = {}, {}
  for key, cs in pairs(spec) do
    local jobs = {}
    local tbl = cs.ids and table_for(cs.ids)
    if not tbl then P('club ' .. tostring(key) .. ': player table not found for these ids; skipped') else
      for i, id in ipairs(cs.ids) do
        local rec = find_rec(tbl.lo, tbl.hi, id)
        if rec then
          local cur = read_player(rec)
          local p = { name = cs.namefmt and string.format(cs.namefmt, i) or nil, short = cs.shortfmt and string.format(cs.shortfmt, i) or nil,
                      abil = cs.strength and gen_abil(cur.pos, cs.strength) or nil }
          if cs.players and cs.players[i] then p = cs.players[i] end     -- explicit data (e.g. exported from real clubs by T.export)
          jobs[#jobs + 1] = { rec = rec, p = p, id = id }
          ranges[#ranges + 1] = { rec - 0x20, STRIDE + 0x20 }
        else P(string.format('club %s: player id %d not in the table; skipped', tostring(key), id)) end
      end
    end
    local hits = {}
    if cs.name then
      for _, old in ipairs(cs.rename_from or {}) do for _, a in ipairs(name_hits(old)) do hits[#hits + 1] = a; ranges[#ranges + 1] = { a, 0x40 } end end
    end
    plan[#plan + 1] = { key = key, cs = cs, jobs = jobs, hits = hits }
  end
  if #ranges == 0 then P('apply_ids: nothing to do'); save_report('apply_ids'); return false end
  backup_ranges(ranges, 'apply_ids')
  for _, pl in ipairs(plan) do
    for _, a in ipairs(pl.hits) do setstr(a, pl.cs.name:sub(1, 30), #pl.cs.name:sub(1, 30) + 1) end
    if pl.cs.name then P(string.format('club %s: name "%s" written at %d places', tostring(pl.key), pl.cs.name, #pl.hits)) end
    for _, j in ipairs(pl.jobs) do write_player(j.rec, j.p) end
    P(string.format('club %s: wrote %d players (strength %s)', tostring(pl.key), #pl.jobs, tostring(pl.cs.strength)))
  end
  save_report('apply_ids')
  return true
end

return T

--[[ example spec file (two_clubs_spec.lua), generated by the external app:
return {
  [71933] = { name = 'Test FC One', players = {
      { name = 'Test Player One', short = 'T. One', pos = 0, abil = { 40,40,90, 40,40,40,40,40,40,40,40,40,40,40, 80,80,80,80, 60,60,60,60,60,60,60 } },
      { name = 'Test Player Two', short = 'T. Two', pos = 12, abil = { 70,70,40, 70,70,70,70,70,70,70,70,70,70,70, 40,40,40,40, 80,80,80,80,80,80,80 } } } },
  [71944] = { name = 'Test FC Two', players = { { name = 'Other Player', short = 'O. Player' } } },
}
--]]
