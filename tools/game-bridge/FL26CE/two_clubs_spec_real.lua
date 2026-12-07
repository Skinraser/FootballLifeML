-- Real squads (exported from Chornomorets / Polissia by T.export, file real_squads.lua) written onto the placeholder players of
-- App Test Clubs 01 / 02.  Club names are kept ("App Test Clubs 0x") so the menu can find them.
local real = dofile([[C:/Games/spfl26/FL26CE/real_squads.lua]])
local function ids(from) local t = {}; for i = 0, 29 do t[#t + 1] = from + i end; return t end
return {
  A = { ids = ids(186535), players = real.A.players },
  B = { ids = ids(186565), players = real.B.players },
}
