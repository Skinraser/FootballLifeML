-- FL26 squad writer (runs inside Cheat Engine through the FL26CE bridge: cmd.lua -> dofile this file, then call functions)
-- Layout (verified 2026-10-26): player record = 380 bytes; ability block D = name_addr - 0x38 (36 bytes);
-- ids at name-8 / name-4, full name at name (0x3D bytes), short names at name+0x3D and name+0x7A (0x3D bytes each).
-- Abilities: 25 seven-bit fields (see ABIL below); everything is written in memory only.
local S = {}

S.STRIDE = 380
S.ABIL = {  -- {byte offset in D, shift}: v0..v24 in game order (idx 14..31, 33..39)
  {3,0},{4,0},{4,7},{4,14},{4,21},{8,0},{8,7},{8,14},{8,21},{12,0},{12,7},{12,14},{12,21},
  {16,0},{16,7},{16,14},{16,21},{20,0},{20,7},{20,14},{20,21},{24,0},{24,7},{24,14},{24,21} }

local function hexbytes(s) local t = {} for i = 1, #s do t[#t+1] = string.format('%02X', s:byte(i)) end return table.concat(t, ' ') end

-- all records whose full name equals `name` (exact), as a list of name addresses
function S.find_name(name)
  local res = AOBScan(hexbytes(name) .. ' 00', '+W-C', 0, '1')
  local out_ = {}
  if res then
    for i = 0, res.Count - 1 do
      local a = tonumber(res[i], 16)
      local id1, id2 = readInteger(a - 8), readInteger(a - 4)
      if id1 and id1 == id2 and id1 > 0 and id1 < 0x100000 then out_[#out_+1] = a end
    end
    res.destroy()
  end
  return out_
end

function S.read_abilities(name_addr)
  local D = name_addr - 0x38
  local v = {}
  for i, f in ipairs(S.ABIL) do
    local w = (i == 1) and readBytes(D + 3, 1) or readInteger(D + f[1])
    v[i] = (w >> f[2]) & 0x7F
  end
  return v
end

function S.write_abilities(name_addr, v)
  local D = name_addr - 0x38
  -- field 1 is byte 3 of D (7 bits; keep bit 7); the others live in dwords, 4 x 7 bits + a 4 bit remainder we keep
  for i, f in ipairs(S.ABIL) do
    local val = math.max(0, math.min(127, math.floor(v[i] or 0)))
    if i == 1 then
      local old = readBytes(D + 3, 1)
      writeBytes(D + 3, (old & 0x80) | val)
    else
      local old = readInteger(D + f[1])
      local mask = 0x7F << f[2]
      writeInteger(D + f[1], (old & ~mask) | (val << f[2]))
    end
  end
end

local function setstr(addr, s, maxlen)
  local t = {} for i = 1, maxlen do t[i] = (i <= #s) and s:byte(i) or 0 end
  writeBytes(addr, t)
end

function S.set_names(name_addr, full, short)
  setstr(name_addr, full, 0x3D)
  setstr(name_addr + 0x3D, short, 0x3D)
  setstr(name_addr + 0x7A, short, 0x3D)
end

-- the next/previous player record of the same table
function S.neighbor(name_addr, k) return name_addr + k * S.STRIDE end

return S
