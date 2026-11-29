-- squads for the permanent App Test Clubs, used by run_match.ps1 (edit ids/strength/names here, or pass another file with -SquadSpec).
-- NO club "name" key on purpose: the clubs keep their in-game names "App Test Clubs 01/02" so the menu can always find them.
-- Placeholder players of club 01 = ids 186535..186564, club 02 = ids 186565..186594 (verified in game 2026-11-14).
return {
  A = { namefmt = 'Alpha %02d', shortfmt = 'ALPHA %02d', strength = 90,
        ids = { 186535,186536,186537,186538,186539,186540,186541,186542,186543,186544,186545,186546,186547,186548,186549,186550,186551,186552,186553,186554,186555,186556,186557,186558,186559,186560,186561,186562,186563,186564 } },
  B = { namefmt = 'Beta %02d',  shortfmt = 'BETA %02d',  strength = 50,
        ids = { 186565,186566,186567,186568,186569,186570,186571,186572,186573,186574,186575,186576,186577,186578,186579,186580,186581,186582,186583,186584,186585,186586,186587,186588,186589,186590,186591,186592,186593,186594 } },
}
