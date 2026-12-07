# FL26Inject notes (2026-10-25)
- ref\EDIT00000000 = read-only copy of dataSP\EDIT00000000 (10,997,575 bytes, last written 2026-05-11). Install files were NOT touched; game was running with another agent.
- The file is high-entropy from byte 0 (no strings, no readable header): encrypted/obfuscated by the game. Offline editing needs the cipher from FL_2026.exe.
- fl26edit.lua: Edit tables hold 750 clubs; game writes first 749 to EDIT00000000, clubs past 749 go to EDIT00000000.fl26x (not present yet). The game can import squads from .ted files (a "squad imported from a .ted file").
- Sider set_teams lets a module choose the two clubs; matchset.lua overrides settings only for Kick Off (tournament_id 65535).

## 2026-10-26 in-memory club table (read-only, game pid 2528 at main menu)
- Club names are UTF-8 in memory (no UTF-16 hits). CE native AOBScan of "Villarreal" found `Villarreal CF` at 0x5C2142C0 (heap, plain zero-padded buffer).
- Team-data records have a regular stride **0x5FC** (1532 bytes): Villarreal CF 0x5C2142C0 -> Real Sociedad B 0x5C2148BC -> Club Brugge KV 0x5C214EB8 -> AEK Athens ... ; previous record = Real Valladolid at 0x5C213CC4.
- Record layout seen so far (offsets from the name start): +0x000 club name (zero-padded UTF-8), +0x202 3-letter code ("VIL","RSB","VLL"), +0x48C u32 (varies: 0x1871E/0x18760/0xC6 -> probably an id/colour), +0x494 u16 0x010C/0x010D/0x010B (neighbouring clubs: counter/index?), +0x4C0..0x4EC: packed small fields (colours/kit/ids). Everything else zero in these records.
- Chornomorets Odesa lives at 0x5C36AC70 (+0x20), Boca Juniors "CA Boca Juniors" at 0x5C1F3A1F: other clubs sit in the same heap table region.
- Other hits for club names are only path strings (content\audio\Teams\..., Choreo\...).
- Still to find: squad/player tables (names, attributes), kit/colour fields, emblem id, and how slots map to team ids.

## 2026-10-26 player table + injection test (CONFIRMED)
- Player records: stride 0x17C (380). Klymenko record base = name_addr - 0x18 (0x7FF4E228E068 in pid 2528; heap addresses change per run, find via AOB of a known name).
  +0x10 id, +0x14 id copy, +0x18 full name (UTF-8, 0x3D), +0x55 short name, +0x92 short name copy, +0xD0..0x117 FF FF 00 00 pattern, +0x118 date (E7 07 06 1E), +0x124 const EF 00 64 12, +0x12E maybe shirt no, +0x158..+0x17B packed ability block (undecoded).
- Squad link table: 8-byte entries {u32 player id, 00 00 8D 00} (0x8D likely club index of Chornomorets) near 0x7FF4E30B1860.
- Other id tables: 0x3EEFECA8 (id, small value) pairs; 0x560D13D8 72-byte packed records (id then nibble-packed bytes).
- TEST: writing "Claude Testplayer" into Klymenko's name fields in memory (cmd via CE bridge) shows in game -> memory injection works. Backup of original record: klymenko_rec_backup.bin (restore by restart).
- Plan: decode ability block by comparing packed block with unpacked live attributes (player object ~+0x84) during a Kick Off with that club.

## 2026-10-26 ability block decoded (CONFIRMED against live match values, +-3 modifiers)
- Player record = 380 bytes. Packed block data starts at rec+0x15C (36 bytes). Match copy is a verbatim copy-constructor (0x140AF06D0: rdx=source -> rcx=dest, byte copies); match copy of Testplayer landed at the same address in 3 matches (0x7FF4FADC7420).
- Unpacker = jump table of tiny accessors: base 0x140000000 + 0x14C6CDC (u32 rel, idx 0..~90 and beyond), accessor at 0x1414C66xx-0x1414C6Bxx, each `mov eax,[rcx+OFF]; shr eax,S; and eax,M` with rcx = block data start. Full dump of idx 0..90 is in the session log; decode_fields.ps1 holds idx 14..39 (7-bit abilities).
- 7-bit ability fields (idx -> byteOff, shift): 14:(3,0) 15:(4,0) 16:(4,7) 17:(4,14) 18:(4,21) 19:(8,0) 20:(8,7) 21:(8,14) 22:(8,21) 23:(C,0) 24:(C,7) 25:(C,14) 26:(C,21) 27:(10,0) 28:(10,7) 29:(10,14) 30:(10,21) 31:(14,0) 33:(14,7) 34:(14,14) 35:(14,21) 36:(18,0) 37:(18,7) 38:(18,14) 39:(18,21). Fields 15..18 etc. use dword reads; idx14 is byte[3]&7F. idx16 is "40" for outfielders (79 for the GK), so it is probably a goalkeeping skill. Other idx: 52/54/57:(8/C/10, shift 0x1C, 4 bits), 40:(14,0x1C,3 bits), 48:(18,0x1C,3 bits), 45:(1C,0,6 bits), 55:(1C,6,5 bits), 59:(1C,0xB,5 bits), 53,56,51 small enums, 4-13/32/41/44/49/50: 2-bit fields at dword 0x20 (maybe skill cards/play style), 64-90+: 1-bit flags at dword 0x24, 46/47/58: raw bytes 0/1/2, 42: bit31 of dword0, 43: bit31 of dword 0x14.
- Tools: live\records.bin (121 records around Klymenko), live\obj*.bin (22 entity dumps; 16 hold the unpacked 29-byte ability vector at +0xE18/+0xE48 and a copy at +0x23D8/+0x2408).
- Squad id table: 8-byte entries {u32 id, 00 00 8D 00}; the match copy of a player record has +0x0E = club index (0x8D) and a different 16-byte header than the source.

## 2026-10-26 CORRECTION: block belongs to the NEXT name
- A player's packed ability block D is at **name_addr - 0x38** (the 36 bytes before his header), NOT at name-0x18+0x15C (that is the next player's block). Record stride stays 380 (0x17C). Verified with famous players: Neuer's GK numbers (v2=93, GK4=87,89,94,93) are in the block of the record before his; Messi/Haaland/van Dijk blocks look right with D = name-0x38 (van Dijk: v1=86 Defensive Awareness, v9-11 = 90,88,89 defensive).
- True record layout starting at D: +0x00 ability block (0x24), +0x24 header 0x14 (94 00 xx 01 05 ...; match copy has club index at +0x0E+0x24), +0x30 id, +0x34 id copy, +0x38 full name (0x3D), +0x75/+0xB2 short names (copies), ... end at +0x17C.
- Ability vector v0..v24 (decoded order idx 14..31,33..39): v2 and v14..v17 = GK skills (40 for outfield), v0 offensive awareness, v1 defensive awareness, v9..v11 defensive engagement/tackling/aggression-type group, v18..v24 = speed/accel/kick power/jump/physical/balance/stamina (order not yet certain).
- Famous-player probe results (WRONG block assumed first time; use k=-1 rows): Messi block = [83,49,40,92,92,94,82,86,84,60,53,62,87,92 | 40,40,40,40 | 73,64,87,86,80,64,76]; Neuer = [49,63,93,56,68,60,49,70,74,59,59,67,67,58 | 87,89,94,93 | 64,87,67,90,60,84,67]; Haaland = [88,52,40,80,83,79,88,74,67,85,54,71,71,71 | 40x4 | 87,86,72,87,81,81,85]; van Dijk = [63,86,40,69,78,76,62,81,79,90,88,89,65,69 | 40x4 | 72,94,63,80,65,86,83].

## 2026-10-26 non-ability fields (accessor idx -> block D, D = name_addr - 0x38)
- idx 0 = **registered position** (dword D+4 >> 28): 0 GK, 1 CB, 10 RWF, 12 CF, 5 CMF (verified on Neuer, van Dijk, Messi, Haaland and Klymenko). PES order: 0 GK,1 CB,2 LB,3 RB,4 DMF,5 CMF,6 LMF,7 RMF,8 AMF,9 LWF,10 RWF,11 SS,12 CF.
- idx 1..13 = 2-bit fields at dword D+0x20 (idx 1..11 shifts 0x19,0x1b,0x1d... see accessor dump); likely position proficiency/styles; idx 40 = 3 bit (4 for GK/CM, 6 for stars), idx 45 = 6 bit, idx 47 = byte (84 Neuer, 86 van Dijk, 66 Messi, 87 Haaland, 67 Klymenko: height-like), idx 58 = byte (33,3,142,151,7), idx 64..90 = 1-bit flags at D+0x24.
- Header at D+0x24 (0x14 bytes): first byte 00/01/02/04/05 in the five test players; ids at D+0x30 / D+0x34.
- Tool: FL26Inject\fl26_squad.lua (find_name, read_abilities, write_abilities, set_names); write+readback+restore verified on Claude Testplayer.

## 2026-10-26 auto-launch attempt (DISABLED, game restored)
- Flow graph (from dt16_all.cpk, read with cpk_extract.ps1): TopMenu -> TopMenuNew(menu) -> TopMenuModeInit -> Exhibition/ExhibiFlowInit(process) -> ExhibiSideSetting(menu) -> ExhibiUgcCheck(process) -> ExhibiTeamSel(menu) -> ExhibiChangeCompeDesignKind(process) -> ExhibiMatchMenu(menu) -> MatchMenuSub/MatchMenuEnd(menu) -> ExhibiMatchInit(process) -> Match/MatchSetup(process) -> MatchIdle.
- A node's behaviour comes from the engine by node NAME; changing a menu node's type to "process" froze the game (ExhibiSideSetting). A process node must keep ALL its original event names (TopMenu fires 00_proceed_fade) or the game asks for flow\.json forever.
- Last test (skip menus: TopMenu->ExhibiFlowInit->ExhibiUgcCheck->ExhibiChangeCompeDesignKind->ExhibiMatchInit) CRASHED the game. Cause unknown (team/side data never set by the skipped menus, probably).
- Restored: sider.ini from backup (copy of the autolaunch version saved as sider.ini.with-autolaunch in ModStudio\backups\claude-20261022-112502), module moved to FL26Inject\fl26autolaunch.lua.installed, flag moved to FL26Inject\autolaunch.txt.disabled.
- Idea for next try: keep the menus but let set_teams override the teams (user presses Kick Off + confirms manually), or find which data ExhibiTeamSel/ExhibiSideSetting write (home/away team id and controller side) and write them from the module.

## Kick Off menu writes (2026-10-27, write-watch run)
- Match setup buffer: home team id dword at S+0x10D0, away at S+0x10D4 (S = setup object, was 7FF4FC8A1D48-0x10D0 this run; address changes per run/match).
- Writer: 140A125DA `mov [rsi+10D0],ecx` (home) and 140A12602 `mov [rsi+10D4],ecx` (away), both at the match start (not during menus). ecx = ([rax]) >> 0xE where rax = 140488230(global [1436F3DC8] -> 140A48A30(side 0/1) -> +0x8E08). So the stored selection value is (team_id << 14 | low bits); the setup copies it at match start.
- 05FCB518 / 05FCB4C8 are transient UI copies (cleared by 1414BFFB2), not the source.
- Next: find the selection record behind 140488230 (value range for 2126: 0x02138000-0x0213BFFF; for 134: 0x00218000-0x0021BFFF) and see who writes it during the menus.

## Match start team-id source (2026-10-27, execute breakpoints at 140A125DA / 140A12602)
- At match start the game builds two temp dwords on the stack: home = (team<<14)|0x3FFD, away = (team<<14)|0x3FFE, then 140A125DA/140A12602 do ecx=[temp]>>14 and store into setup object rsi+0x10D0 / +0x10D4.
- Setup object rsi was 7FF4FC8A0C78 in two different runs (stable big allocation, but verify per run).
- The source objects (global [1436F3DC8] -> side slots) are scene dependent (global changed AD892180 -> 7DA17A50 -> 7FDEB990), so watching them gave nothing durable. 05FCB518 / 43E6F8 / slot pointers are all transient. No menu-time write of the ids found.
- Idea to test: in the execute breakpoint set RCX (the shifted id) to another team before the store, check Sider set_teams log and in-game teams.

## Override test result (2026-10-27)
- Changing the home id (ecx) at 140A125DA to 139 had NO effect: pitch team unchanged, Sider set_teams still logged the original ids (home 71765). So rsi+0x10D0/10D4 is only a record of the choice, not the source. Dead end for overriding teams.
- Next candidates: Sider set_teams return-value override (unverified, needs module edit + restart), or find where the selected team's squad/kit is loaded.

## set_teams return override test (2026-10-27)
- fl26bridge.lua (backup: FL26Inject\fl26bridge.lua.before-override) returned 139,134 from set_teams (log: "set_teams override 71755,1706 -> 139,134"); the match still used the chosen teams. Sider's set_teams return value does NOT change the teams. override.txt renamed to override.txt.disabled (the hook code stays in the module, inert without the file).
- Conclusion so far: team ids cannot be swapped late (setup record, set_teams). Practical route: always use the same two club slots (known ids), overwrite their data, and automate only the menu navigation (needs an input simulator) or leave 3-4 menu presses to the user.

## Squad write CONFIRMED in game (2026-10-27)
- Club record (found by AOB of the club name, the live one is the match-time copy; UI copies exist too) holds the squad list: from club+0x148, 8-byte entries {u32 0x2760 marker, u32 player id}, 30 entries (0x148..0x238). Ids 0x2E7xx = first team; 0x37xxx / 0x25D31 = others (not in the walked player-table chunk).
- Player table: records contiguous, stride 380, sorted by id; walk +-250 records from any known record (id at +0x10 and +0x14) to map id -> record. name_addr = rec+0x18.
- Wrote 23 players (names, 25 abilities=92 except GK slots) + club name "Claude FC" in memory (CE bridge), backup squad_backup_chornomorets.bin; user confirmed in game: names and club show up.
- Team ids cannot be changed late (setup record and Sider set_teams return are both ignored), so use fixed club slots (Chornomorets 71933 / any second slot) and overwrite their data.
- Not done: club 3-letter code offset, kit/colours/emblem, shirt number/position/age/foot/height, the 7 unresolved squad ids, formation/lineup list (club+0x298..), stats readback, menu automation.

## Asset + second-leg inspection (2026-10-27, read-only)
- Crests: SiderAddons\livecpk\<root>\common\render\symbol\flag\e_<teamid 6 digits>_r.png + _r_l.png + _r_ll.png (small/large/xl; some teams also _r_euro*, _r_w*). Base game ships 741 team crests in dt15_x64.cpk (ids up to 71577); mod packs (_FL26M2400S, _FL26MyWorld) add 71599+. Roots come from sider.ini cpk.root lines; ".\livecpk\root" is already a root. Competition logos: common/render/symbol/emblemLc/emb_<n>_{b,w}_{l,ll}.png. Scoreboard folders carry their own copies under common\render\symbol\flag.
- Kits: content\kits\map.txt lines `<teamid>, "<folder>"` (Mod Studio block exists; keep our own marked block). Team folder: g1,p1,p2,p3 each with config.txt + u<teamid><slot>[_back|_leg|_name].ftex, order.ini, gk_order.ini.
- Scoreboards: modules\common\scoreboards.lua chooses content\scoreboards\<name> per competition or manually.
- Stadium/weather: Sider events set_stadium(ctx, options) / set_conditions(ctx, options) can override per match (stadswitch.lua example keyed by tournament_id + match_info).
- Kick Off rules: modules\matchset.lua set_match_settings can force difficulty, extra_time (0/1), penalties (0/1) when tournament_id == 65535.
- Second leg: ctx.match_leg / match_info exist only for tournament matches; Kick Off has no tie or aggregate. Plan: app keeps aggregate and drives extra_time/penalties per match; on-screen aggregate not investigated yet.

## Second leg, deeper look (2026-10-27)
- Sider ctx has no aggregate/first-leg field; match_leg/match_info exist only for tournament matches. Sider's stats event gives home_score/away_score and pk_home_score/pk_away_score at full time (used by common\audio.lua).
- Kick Off decides extra time/penalties from the 90-minute score of THAT match only (matchset.lua forces them on/off).
- Idea (UNVERIFIED): start the second leg with a pre-set score equal to the first-leg deficit/lead, written into the match score object (bridge FINDINGS.md: scoreline object +0x120 home u32 inferred, +0x124 away u32 verified); the scoreboard then shows the aggregate and the game's own extra time/penalties trigger on the aggregate being level. App subtracts the preset score from the final result and per-player goal stats stay real. Needs a test: does the game's match logic (not only the display) use those fields?
