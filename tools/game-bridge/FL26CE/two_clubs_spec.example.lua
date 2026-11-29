-- Example spec for two_clubs.lua (copy to two_clubs_spec.lua; the external app generates this file before each Kick Off).
-- abil = 25 numbers 0..127 in the game's order v0..v24 (see two_clubs.lua / FL26Inject\NOTES.md): v0 offensive awareness,
-- v1 defensive awareness, v2 and v14..v17 goalkeeping (40 for outfield players), v9..v11 tackling group, v18..v24 speed/physical group.
-- pos: 0 GK, 1 CB, 2 LB, 3 RB, 4 DMF, 5 CMF, 6 LMF, 7 RMF, 8 AMF, 9 LWF, 10 RWF, 11 SS, 12 CF.
-- The i-th player of a club goes into the i-th entry of that club's squad list; entries not in the player table are skipped.
local function outfield(v) local a = {} for i = 1, 25 do a[i] = v end a[3] = 40; a[15] = 40; a[16] = 40; a[17] = 40; a[18] = 40 return a end
local function keeper(v) local a = {} for i = 1, 25 do a[i] = 40 end a[3] = v; a[15] = v; a[16] = v; a[17] = v; a[18] = v return a end
return {
  [71933] = { name = 'Test FC One', players = {
    { name = 'Test Keeper One', short = 'T. Keeper', pos = 0,  abil = keeper(85) },
    { name = 'Test Defender One', short = 'T. Defender', pos = 1, abil = outfield(80) },
    { name = 'Test Striker One', short = 'T. Striker', pos = 12, abil = outfield(88) },
  } },
  [71944] = { name = 'Test FC Two', players = {
    { name = 'Other Keeper', short = 'O. Keeper', pos = 0, abil = keeper(82) },
    { name = 'Other Striker', short = 'O. Striker', pos = 12, abil = outfield(84) },
  } },
}
