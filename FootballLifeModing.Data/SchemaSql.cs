using FootballLifeModing.Domain.Schema;

namespace FootballLifeModing.Data;

/// <summary>The tables, generated from <see cref="Schemas"/> so a field is declared once (they are always the latest version's).</summary>
static class SchemaSql
{
    public static IEnumerable<string> Version1()
    {
        foreach (var s in Schemas.All)
        {
            var cols = s.Fields.Select(Column).ToList();
            // kept up to date by the importer and WorldDb.Update (see Domain.Schema.PlayerLevel)
            if (s == Schemas.Player) cols.Add("level INTEGER NOT NULL DEFAULT 0");
            // set by the career when it makes a country a side of its own (Engine.CareerGame.Nations)
            if (s == Schemas.Club) cols.Add("kind INTEGER NOT NULL DEFAULT 0");
            yield return $"CREATE TABLE {s.Table} (id INTEGER PRIMARY KEY, {string.Join(", ", cols)})";
        }

        yield return "CREATE INDEX player_club ON player (club_id)";
        yield return "CREATE INDEX player_nation ON player (nation_id)";
        yield return "CREATE INDEX player_level ON player (level DESC)";
        yield return "CREATE INDEX club_competition ON club (competition_id)";
        yield return "CREATE INDEX club_nation ON club (nation_id)";
        yield return "CREATE INDEX club_parent ON club (parent_club_id)";
        yield return "CREATE INDEX competition_nation ON competition (nation_id)";
        yield return "CREATE UNIQUE INDEX nation_game ON nation (game_id)";

        // where each record came from, so a later import of the same source finds it again
        yield return """
            CREATE TABLE source_link (entity TEXT NOT NULL, entity_id INTEGER NOT NULL, source TEXT NOT NULL,
                                      source_id TEXT NOT NULL, PRIMARY KEY (entity, source, source_id))
            """;
        yield return "CREATE INDEX source_link_entity ON source_link (entity, entity_id)";

        yield return """
            CREATE TABLE edit_log (id INTEGER PRIMARY KEY, at TEXT NOT NULL, origin TEXT NOT NULL, entity TEXT NOT NULL,
                                   entity_id INTEGER NOT NULL, field TEXT NOT NULL, old_value TEXT, new_value TEXT,
                                   undone INTEGER NOT NULL DEFAULT 0)
            """;
        yield return "CREATE INDEX edit_log_entity ON edit_log (entity, entity_id)";

        foreach (var sql in Additions()) yield return sql;

        foreach (var sql in Career()) yield return sql;

        yield return """
            CREATE TABLE import_issue (id INTEGER PRIMARY KEY, source TEXT NOT NULL, kind TEXT NOT NULL,
                                       entity TEXT NOT NULL, entity_id INTEGER, message TEXT NOT NULL)
            """;
    }

    /// <summary>What was decided about each club or player found on the web (docs/additions.md).</summary>
    public static IEnumerable<string> Additions()
    {
        yield return """
            CREATE TABLE IF NOT EXISTS addition (source TEXT NOT NULL, item TEXT NOT NULL, decision TEXT NOT NULL, at TEXT NOT NULL,
                                                 entity TEXT, entity_id INTEGER, PRIMARY KEY (source, item))
            """;
    }

    /// <summary>
    /// The career (docs/career-mode-plan.md): one row in career, and what the season engine
    /// keeps. Clubs and players stay the world's own records; a transfer moves player.club_id.
    /// </summary>
    /// <summary>
    /// The money columns career_club grew at schema 23 (docs/economy.md). They are added one by
    /// one so a database made before then gains them without its rows being rebuilt; a fresh one
    /// gets them the same way, straight after the table is created.
    /// </summary>
    public static readonly string[] ClubMoneyColumns =
    [
        // what the club is reckoned to earn this season, and what the ground holds
        "stadium", "gate_match", "tv_income", "commercial_income",
        // what it costs to run, a week: what the wages drag with them, and what the club carries
        // whatever its wage bill is (the ground, the academy, the fees it is writing off)
        "wage_bill", "running_cost", "operating_cost",
        // the season so far
        "in_gate", "in_tv", "in_commercial", "in_prize", "in_transfers",
        "out_wages", "out_running", "out_transfers",
    ];

    /// <summary>The season rows' table, under the name given (a migration builds it under another and renames it).</summary>
    internal static string SeasonTable(string name) => $"""
        CREATE TABLE IF NOT EXISTS {name} (season INTEGER NOT NULL, club_id INTEGER NOT NULL, competition_id INTEGER NOT NULL,
                                           position INTEGER NOT NULL, points INTEGER NOT NULL, board_confidence INTEGER NOT NULL,
                                           -- what the board was told, written when your league settled
                                           summary TEXT,
                                           -- the day the career's own year closed, which is later: your league
                                           -- can be over while your cup run and your European nights are not
                                           closed_on TEXT,
                                           -- a season you left before its end: the day, why (sacked, resigned, left
                                           -- for another club) and the league matches the club had played by then
                                           left_on TEXT, why TEXT, played INTEGER,
                                           PRIMARY KEY (season, club_id))
        """;

    public static IEnumerable<string> Career()
    {
        yield return """
            CREATE TABLE IF NOT EXISTS career (id INTEGER PRIMARY KEY CHECK (id = 1), manager_name TEXT NOT NULL,
                                               club_id INTEGER NOT NULL REFERENCES club(id), competition_id INTEGER NOT NULL REFERENCES competition(id),
                                               season INTEGER NOT NULL, game_date TEXT NOT NULL, seed INTEGER NOT NULL,
                                               board_confidence INTEGER NOT NULL, reputation INTEGER NOT NULL,
                                               formation TEXT NOT NULL, started_at TEXT NOT NULL,
                                               -- the day you left your last job, while you are between jobs;
                                               -- null while you are in one. club_id goes on naming the club you
                                               -- were last at, so every screen still has something to show.
                                               unemployed_since TEXT,
                                               -- the country you manage, if you manage one: a club row of
                                               -- kind 1. A national job is held beside a club one, not
                                               -- instead of it (docs/manager-market.md).
                                               nation_club_id INTEGER REFERENCES club(id))
            """;
        // every club's money, in euros (docs/economy.md). The income figures are what the club is
        // reckoned to earn over a whole season; the in_/out_ ones are what it has actually taken
        // and spent since the season began, and are cleared each 30 June into career_club_finance.
        yield return $"""
            CREATE TABLE IF NOT EXISTS career_club (club_id INTEGER PRIMARY KEY REFERENCES club(id), balance INTEGER NOT NULL,
                                                    transfer_budget INTEGER NOT NULL, wage_budget INTEGER NOT NULL,
                                                    {string.Join(",\n                                                    ", ClubMoneyColumns.Select(c => $"{c} INTEGER NOT NULL DEFAULT 0"))},
                                                    -- its budget the day the window opened (docs/world-market-plan.md, item 6)
                                                    window_budget INTEGER)
            """;
        // the staff of a club, and the staff to be had (docs/training-and-staff.md). Rows exist
        // for the clubs the career has reached — yours above all — and for the free agents of the
        // staff market; every other club's coaching is derived from its standing, so the world
        // needs no rows at all.
        yield return """
            CREATE TABLE IF NOT EXISTS staff (id INTEGER PRIMARY KEY, name TEXT NOT NULL,
                                              nation_id INTEGER REFERENCES nation(id),
                                              role TEXT NOT NULL, quality INTEGER NOT NULL, wage INTEGER NOT NULL,
                                              born INTEGER NOT NULL,
                                              -- null for a man out of work, waiting to be hired
                                              club_id INTEGER REFERENCES club(id), contract_ends TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS staff_club ON staff (club_id)";
        yield return "CREATE INDEX IF NOT EXISTS staff_role ON staff (role)";
        // how you work your squad: one row, beside the formation and the instructions
        yield return """
            CREATE TABLE IF NOT EXISTS career_training (id INTEGER PRIMARY KEY CHECK (id = 1),
                                                        emphasis TEXT NOT NULL DEFAULT 'balanced',
                                                        intensity TEXT NOT NULL DEFAULT 'normal')
            """;
        // and what one player works on of his own, whatever the squad is doing
        yield return """
            CREATE TABLE IF NOT EXISTS player_training (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                        focus TEXT NOT NULL)
            """;
        // a player out on loan (docs/loans.md). player.club_id is the club he plays for, so
        // squads, fixtures and the match engine need to know nothing about loans at all; this
        // row is what says who still owns him and when he goes back.
        yield return """
            CREATE TABLE IF NOT EXISTS loan (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                             owner_club_id INTEGER NOT NULL REFERENCES club(id),
                                             club_id INTEGER NOT NULL REFERENCES club(id),
                                             started TEXT NOT NULL, until TEXT NOT NULL,
                                             -- what share of his wages the club he is at pays, as a percentage
                                             wage_share INTEGER NOT NULL,
                                             -- what he may be bought for when the loan ends, and whether it must be taken
                                             option_fee INTEGER, obligation INTEGER NOT NULL DEFAULT 0,
                                             -- the borrower's answer to the option: 1 taken, 0 let go, null not yet;
                                             -- and the wage he agreed to come for when it was taken (docs/loans.md)
                                             option_taken INTEGER, option_wage INTEGER,
                                             -- what the borrower paid the owner for the loan (docs/loans.md)
                                             fee INTEGER)
            """;
        // every loan that has ended, and how: a loan used to be forgotten the day it ended, and
        // with it the season a man spent somewhere else (docs/loans.md, "When a loan ends")
        yield return """
            CREATE TABLE IF NOT EXISTS loan_past (id INTEGER PRIMARY KEY, player_id INTEGER NOT NULL,
                                                  owner_club_id INTEGER NOT NULL, club_id INTEGER NOT NULL,
                                                  started TEXT NOT NULL, ended TEXT NOT NULL, wage_share INTEGER NOT NULL,
                                                  option_fee INTEGER, obligation INTEGER NOT NULL DEFAULT 0,
                                                  -- returned, recalled, option or obligation
                                                  outcome TEXT NOT NULL, fee INTEGER)
            """;
        yield return "CREATE INDEX IF NOT EXISTS loan_past_player ON loan_past (player_id)";
        // a deal of the world's that fell through after a club had picked its man: at which stage,
        // and why (docs/world-market-plan.md, item 6). Kept for this season and the last
        yield return """
            CREATE TABLE IF NOT EXISTS career_world_collapse (id INTEGER PRIMARY KEY, date TEXT NOT NULL, player_id INTEGER NOT NULL,
                                                              from_club_id INTEGER, to_club_id INTEGER NOT NULL,
                                                              fee INTEGER NOT NULL DEFAULT 0, wage INTEGER NOT NULL DEFAULT 0,
                                                              stage TEXT NOT NULL, reason TEXT NOT NULL)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_world_collapse_date ON career_world_collapse (date)";
        // every club's way in the market (docs/home-and-abroad-plan.md): its purpose, how well its
        // scouts work, its share of foreigners when this was read, and the countries its scouts work in
        yield return """
            CREATE TABLE IF NOT EXISTS career_club_way (club_id INTEGER PRIMARY KEY, purpose TEXT NOT NULL,
                                                        quality REAL NOT NULL, share REAL NOT NULL, since TEXT NOT NULL)
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_club_scouting (club_id INTEGER NOT NULL, nation_id INTEGER NOT NULL,
                                                             weight INTEGER NOT NULL, PRIMARY KEY (club_id, nation_id))
            """;
        // a deal agreed out of a window, waiting for the next one to open: the move is made then
        // (docs/world-market-plan.md, item 13). The fee is held from the buyer's budget meanwhile.
        yield return """
            CREATE TABLE IF NOT EXISTS transfer_agreed (player_id INTEGER PRIMARY KEY, from_club_id INTEGER NOT NULL,
                                                        to_club_id INTEGER NOT NULL, kind TEXT NOT NULL,
                                                        fee INTEGER NOT NULL DEFAULT 0, wage INTEGER NOT NULL DEFAULT 0,
                                                        years INTEGER NOT NULL DEFAULT 0, status TEXT,
                                                        release_clause INTEGER, wage_share INTEGER, option_fee INTEGER,
                                                        obligation INTEGER NOT NULL DEFAULT 0,
                                                        agreed_on TEXT NOT NULL, moves_on TEXT NOT NULL)
            """;
        yield return "CREATE INDEX IF NOT EXISTS loan_past_started ON loan_past (started)";
        yield return "CREATE INDEX IF NOT EXISTS loan_owner ON loan (owner_club_id)";
        yield return "CREATE INDEX IF NOT EXISTS loan_club ON loan (club_id)";
        yield return """
            CREATE TABLE IF NOT EXISTS career_club_finance (club_id INTEGER NOT NULL REFERENCES club(id) ON DELETE CASCADE,
                                                            season INTEGER NOT NULL, gate INTEGER NOT NULL, tv INTEGER NOT NULL,
                                                            commercial INTEGER NOT NULL, prize INTEGER NOT NULL,
                                                            transfers_in INTEGER NOT NULL, wages INTEGER NOT NULL,
                                                            running INTEGER NOT NULL, transfers_out INTEGER NOT NULL,
                                                            balance INTEGER NOT NULL, PRIMARY KEY (club_id, season))
            """;
        yield return """
            -- competition_id is the league; a cup tie or a European night has none and carries
            -- its cup and the tie it belongs to instead
            CREATE TABLE IF NOT EXISTS fixture (id INTEGER PRIMARY KEY, season INTEGER NOT NULL, competition_id INTEGER,
                                                round INTEGER NOT NULL, date TEXT NOT NULL, home_club_id INTEGER NOT NULL,
                                                away_club_id INTEGER NOT NULL, home_goals INTEGER, away_goals INTEGER, played_by TEXT,
                                                phase TEXT, cup TEXT, cup_round TEXT, cup_tie_id INTEGER, leg INTEGER,
                                                cont_match_id INTEGER,
                                                -- a friendly of the country you manage: the international it stands for
                                                international_id INTEGER,
                                                -- a shoot-out, when the tie came to one (the goals are the score after extra time)
                                                pens_home INTEGER, pens_away INTEGER)
            """;
        yield return "CREATE INDEX IF NOT EXISTS fixture_date ON fixture (date)";
        yield return "CREATE INDEX IF NOT EXISTS fixture_season_competition ON fixture (season, competition_id)";
        // a club's matches in a season, both ends of them. Screens ask that question a lot — which
        // groups a league's clubs play elsewhere, what a club has on — and without these they read
        // every fixture of the season, which once the world is a few seasons old is 75,000 rows
        yield return "CREATE INDEX IF NOT EXISTS fixture_season_home ON fixture (season, home_club_id)";
        yield return "CREATE INDEX IF NOT EXISTS fixture_season_away ON fixture (season, away_club_id)";
        // the cup ties that are fixtures of yours. The world's ties are played without one, and
        // every day asks which ties are not yours (`NOT IN (SELECT cup_tie_id FROM fixture …)`),
        // a read of every fixture there is each time: the 1 July of a save a season old spent 3 s
        // on it a day for the cup money and a third of its time on the play-offs' second legs.
        yield return "CREATE INDEX IF NOT EXISTS fixture_cup_tie ON fixture (cup_tie_id) WHERE cup_tie_id IS NOT NULL";
        yield return """
            CREATE TABLE IF NOT EXISTS fixture_goal (fixture_id INTEGER NOT NULL REFERENCES fixture(id) ON DELETE CASCADE,
                                                     minute INTEGER NOT NULL, club_id INTEGER NOT NULL, player_id INTEGER, assist_id INTEGER)
            """;
        yield return "CREATE INDEX IF NOT EXISTS fixture_goal_fixture ON fixture_goal (fixture_id)";
        yield return "CREATE TABLE IF NOT EXISTS career_lineup (slot INTEGER PRIMARY KEY, player_id INTEGER NOT NULL)";
        // the XI and bench picked for one match only (CareerGame.TodayXi): the places as in career_lineup, for the club (nation 0) or the country
        yield return """
            CREATE TABLE IF NOT EXISTS career_match_lineup (nation INTEGER NOT NULL, slot INTEGER NOT NULL, player_id INTEGER NOT NULL,
                                                            fixture_id INTEGER NOT NULL, PRIMARY KEY (nation, slot))
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS message (id INTEGER PRIMARY KEY, date TEXT NOT NULL, kind TEXT NOT NULL, subject TEXT NOT NULL,
                                                body TEXT NOT NULL, read INTEGER NOT NULL DEFAULT 0, link_kind TEXT, link_id INTEGER,
                                                importance TEXT NOT NULL DEFAULT 'normal', data TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS message_importance ON message (importance, read)";
        // a player who has asked to leave, and what you said to him (docs/dressing-room.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_request (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                       asked TEXT NOT NULL, status TEXT NOT NULL, answered TEXT)
            """;
        // and what you promised him to keep him, which has a day by which it has to be true
        yield return """
            CREATE TABLE IF NOT EXISTS career_promise (id INTEGER PRIMARY KEY, player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                       kind TEXT NOT NULL, made TEXT NOT NULL, due TEXT NOT NULL,
                                                       status TEXT NOT NULL, detail TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_promise_player ON career_promise (player_id, status)";
        // what you said to them before a match, which is said once (docs/dressing-room.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_talk (fixture_id INTEGER PRIMARY KEY, tone TEXT NOT NULL, said TEXT NOT NULL)
            """;
        // the manager each other club has, chosen to suit its squad (docs/managers.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_style (club_id INTEGER PRIMARY KEY REFERENCES club(id) ON DELETE CASCADE, style TEXT NOT NULL)
            """;
        // the shape another club's manager changed to when his own was not working (docs/managers.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_shape (club_id INTEGER PRIMARY KEY REFERENCES club(id) ON DELETE CASCADE,
                                                     formation TEXT NOT NULL, since TEXT NOT NULL)
            """;
        yield return "CREATE TABLE IF NOT EXISTS shortlist (player_id INTEGER PRIMARY KEY, added TEXT NOT NULL)";
        yield return """
            CREATE TABLE IF NOT EXISTS transfer (id INTEGER PRIMARY KEY, date TEXT NOT NULL, player_id INTEGER NOT NULL,
                                                 from_club_id INTEGER, to_club_id INTEGER, fee INTEGER NOT NULL, level INTEGER)
            """;
        // a player's moves, found by player: the world's market writes tens of thousands of these a
        // season, and without it every question about one man's history read all of them (the summer's
        // UnsignedRetirements ran for hours on a save a season old). Made on every open, like the tables.
        yield return "CREATE INDEX IF NOT EXISTS transfer_player ON transfer (player_id, date)";
        // and by club, for a club's history (docs/world-market-plan.md, item 8)
        yield return "CREATE INDEX IF NOT EXISTS transfer_to ON transfer (to_club_id, date)";
        yield return "CREATE INDEX IF NOT EXISTS transfer_from ON transfer (from_club_id, date)";
        // schema 5: each player's contract (one at a time; loans come later)
        yield return """
            CREATE TABLE IF NOT EXISTS contract (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                 club_id INTEGER NOT NULL REFERENCES club(id), wage INTEGER NOT NULL,
                                                 starts TEXT NOT NULL, ends TEXT NOT NULL, release_clause INTEGER, status TEXT NOT NULL)
            """;
        yield return "CREATE INDEX IF NOT EXISTS contract_club ON contract (club_id)";
        // the hidden side of a player: how good he can become, the part of a point he has grown
        // but not yet shown, his level when the season began, and whether he has retired
        yield return """
            CREATE TABLE IF NOT EXISTS player_growth (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                      potential INTEGER NOT NULL, fraction REAL NOT NULL DEFAULT 0,
                                                      season_start_level INTEGER NOT NULL, retired INTEGER NOT NULL DEFAULT 0)
            """;
        // other clubs' bids for your players, waiting for your answer
        yield return """
            CREATE TABLE IF NOT EXISTS transfer_offer (id INTEGER PRIMARY KEY, date TEXT NOT NULL, player_id INTEGER NOT NULL,
                                                       buyer_club_id INTEGER NOT NULL, fee INTEGER NOT NULL, status TEXT NOT NULL,
                                                       expires TEXT NOT NULL)
            """;
        // what a bid was before the club raised it, the auction you are running over a man between the
        // clubs that have bid for him, and a bid you told the papers about (CareerGame.Bidding)
        yield return "CREATE TABLE IF NOT EXISTS career_bid_was (id INTEGER PRIMARY KEY, offer_id INTEGER NOT NULL, fee INTEGER NOT NULL, raised TEXT NOT NULL)";
        yield return "CREATE INDEX IF NOT EXISTS career_bid_was_offer ON career_bid_was (offer_id)";
        yield return "CREATE TABLE IF NOT EXISTS career_bid_round (player_id INTEGER PRIMARY KEY, told TEXT NOT NULL, due TEXT NOT NULL, status TEXT NOT NULL)";
        yield return """
            CREATE TABLE IF NOT EXISTS career_leak (id INTEGER PRIMARY KEY, player_id INTEGER NOT NULL, offer_id INTEGER NOT NULL, buyer_club_id INTEGER NOT NULL,
                                                    fee INTEGER NOT NULL, leaked TEXT NOT NULL, due TEXT NOT NULL, status TEXT NOT NULL)
            """;
        // schema 6: how a player is today (the daily state, kept apart from the player)
        yield return """
            CREATE TABLE IF NOT EXISTS player_state (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                     fitness REAL NOT NULL DEFAULT 100, form REAL NOT NULL DEFAULT 6.5,
                                                     injury TEXT, injured_until TEXT, banned INTEGER NOT NULL DEFAULT 0,
                                                     yellows INTEGER NOT NULL DEFAULT 0, morale REAL NOT NULL DEFAULT 65)
            """;
        // every player's part in every match: the same shape as the FL26 result file's players
        yield return """
            CREATE TABLE IF NOT EXISTS player_match (fixture_id INTEGER NOT NULL REFERENCES fixture(id) ON DELETE CASCADE,
                                                     player_id INTEGER NOT NULL, club_id INTEGER NOT NULL, position INTEGER NOT NULL,
                                                     started INTEGER NOT NULL, minute_on INTEGER NOT NULL, minute_off INTEGER NOT NULL,
                                                     goals INTEGER NOT NULL, assists INTEGER NOT NULL, yellow INTEGER NOT NULL, red INTEGER NOT NULL,
                                                     injured INTEGER NOT NULL, rating REAL, PRIMARY KEY (fixture_id, player_id))
            -- the primary key IS the table. Left to itself SQLite gives this a rowid of its own and
            -- then a second B-tree to find (fixture, player) in, which on a half-played season is
            -- 13 MB of a 51 MB table holding nothing the row does not already say
            WITHOUT ROWID
            """;
        yield return "CREATE INDEX IF NOT EXISTS player_match_player ON player_match (player_id)";
        // who a fully kept club was without in a match, hurt or banned: a man who could not play
        // was not left out, and his share of the minutes is read without those matches (PlayedShare)
        yield return """
            CREATE TABLE IF NOT EXISTS career_absence (fixture_id INTEGER NOT NULL REFERENCES fixture(id) ON DELETE CASCADE,
                                                       player_id INTEGER NOT NULL, PRIMARY KEY (player_id, fixture_id))
            """;
        // schema 62: every player's season, club by club, added to as each match of the world is
        // kept. player_match keeps a row for everybody only in your own league — elsewhere only for
        // a goal, an assist, a card or an injury, which is most of what it costs — so a club of any
        // other league had no appearances, minutes or ratings to show. One row per man per season
        // per club is a few hundred thousand rows, not millions. A rating is kept as its sum and
        // count so the average stays right as matches are added.
        yield return """
            CREATE TABLE IF NOT EXISTS player_season (player_id INTEGER NOT NULL, season INTEGER NOT NULL, club_id INTEGER NOT NULL,
                                                      apps INTEGER NOT NULL DEFAULT 0, starts INTEGER NOT NULL DEFAULT 0,
                                                      minutes INTEGER NOT NULL DEFAULT 0, goals INTEGER NOT NULL DEFAULT 0,
                                                      assists INTEGER NOT NULL DEFAULT 0, yellow INTEGER NOT NULL DEFAULT 0,
                                                      red INTEGER NOT NULL DEFAULT 0, rating_sum REAL NOT NULL DEFAULT 0,
                                                      rated INTEGER NOT NULL DEFAULT 0,
                                                      PRIMARY KEY (player_id, season, club_id))
            WITHOUT ROWID
            """;
        yield return "CREATE INDEX IF NOT EXISTS player_season_club ON player_season (club_id, season)";
        yield return """
            CREATE TABLE IF NOT EXISTS match_event (fixture_id INTEGER NOT NULL REFERENCES fixture(id) ON DELETE CASCADE,
                                                    minute INTEGER NOT NULL, kind TEXT NOT NULL, club_id INTEGER NOT NULL,
                                                    player_id INTEGER NOT NULL, other_id INTEGER)
            """;
        yield return "CREATE INDEX IF NOT EXISTS match_event_fixture ON match_event (fixture_id)";
        yield return """
            CREATE TABLE IF NOT EXISTS career_award (season INTEGER NOT NULL, award TEXT NOT NULL, player_id INTEGER NOT NULL,
                                                     club_id INTEGER, value TEXT, competition_id INTEGER,
                                                     PRIMARY KEY (season, award, player_id))
            """;
        // the game link: which game player id stood for which of ours in the last export
        yield return """
            CREATE TABLE IF NOT EXISTS game_link_player (game_player_id INTEGER PRIMARY KEY, player_id INTEGER NOT NULL,
                                                         club_id INTEGER NOT NULL, fixture_id INTEGER NOT NULL)
            """;
        // how each season went for the manager, a row for every club he managed in it: the one he
        // finished it at, and any he left during it (with where it stood the day he went)
        yield return SeasonTable("career_season");
        // schema 8: the manager's instructions, one row, next to the formation in career
        yield return """
            CREATE TABLE IF NOT EXISTS career_tactics (id INTEGER PRIMARY KEY CHECK (id = 1), mentality INTEGER NOT NULL DEFAULT 2,
                                                       pressing INTEGER NOT NULL DEFAULT 1, line INTEGER NOT NULL DEFAULT 1,
                                                       tempo INTEGER NOT NULL DEFAULT 1, width INTEGER NOT NULL DEFAULT 1,
                                                       passing INTEGER NOT NULL DEFAULT 1, counter INTEGER NOT NULL DEFAULT 0)
            """;
        // what the two sides did with the ball, for the match report
        yield return """
            CREATE TABLE IF NOT EXISTS match_stats (fixture_id INTEGER PRIMARY KEY REFERENCES fixture(id) ON DELETE CASCADE,
                                                    home_possession REAL NOT NULL, home_shots INTEGER NOT NULL, away_shots INTEGER NOT NULL,
                                                    home_on_target INTEGER NOT NULL, away_on_target INTEGER NOT NULL,
                                                    home_corners INTEGER NOT NULL, away_corners INTEGER NOT NULL,
                                                    home_fouls INTEGER NOT NULL, away_fouls INTEGER NOT NULL,
                                                    home_xg REAL NOT NULL, away_xg REAL NOT NULL)
            """;
        // schema 9: how good each club of the world is this season, so the competitions the career
        // doesn't play can be decided by a score alone, without reading their squads again each day
        yield return """
            CREATE TABLE IF NOT EXISTS career_strength (club_id INTEGER PRIMARY KEY REFERENCES club(id),
                                                        season INTEGER NOT NULL, strength REAL NOT NULL)
            """;
        // schema 10: the knockout cups of the world. Which clubs enter at which round is settled
        // when the season starts; a round is drawn and played when its date comes round.
        yield return """
            CREATE TABLE IF NOT EXISTS career_cup_entry (season INTEGER NOT NULL, cup TEXT NOT NULL, round TEXT NOT NULL,
                                                         club_id INTEGER NOT NULL, PRIMARY KEY (season, cup, club_id))
            """;
        // away_club_id is null for a bye: the club goes through without playing
        yield return """
            CREATE TABLE IF NOT EXISTS career_cup_tie (id INTEGER PRIMARY KEY, season INTEGER NOT NULL, cup TEXT NOT NULL,
                                                       round TEXT NOT NULL, round_no INTEGER NOT NULL, slot INTEGER NOT NULL,
                                                       date TEXT NOT NULL, second_date TEXT,
                                                       home_club_id INTEGER NOT NULL, away_club_id INTEGER,
                                                       home_goals INTEGER, away_goals INTEGER,
                                                       second_home_goals INTEGER, second_away_goals INTEGER,
                                                       -- what extra time and the shoot-out added, where the tie went that far
                                                       extra_home_goals INTEGER, extra_away_goals INTEGER,
                                                       pens_home INTEGER, pens_away INTEGER,
                                                       winner_club_id INTEGER, decided_by TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_cup_tie_date ON career_cup_tie (season, cup, round_no)";
        // schema 11: what each season ended in, which is what the continental competitions draw
        // their fields from: every league's final table, and who won each cup
        yield return """
            CREATE TABLE IF NOT EXISTS career_league_final (season INTEGER NOT NULL, competition_id INTEGER NOT NULL,
                                                            club_id INTEGER NOT NULL, position INTEGER NOT NULL,
                                                            -- where its squad said it would finish, by the strengths of
                                                            -- that season (docs/manager-standing.md); null before it was kept
                                                            expected INTEGER,
                                                            PRIMARY KEY (season, competition_id, club_id))
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_cup_won (season INTEGER NOT NULL, cup TEXT NOT NULL, club_id INTEGER NOT NULL,
                                                       PRIMARY KEY (season, cup))
            """;
        // The continental competitions. They are kept by edition — the calendar year their first
        // stage falls in — not by career season, because a confederation's year is its own: UEFA's
        // runs July to May, CONMEBOL's February to November.
        yield return """
            CREATE TABLE IF NOT EXISTS career_cont_entry (edition INTEGER NOT NULL, competition TEXT NOT NULL, stage TEXT NOT NULL,
                                                          club_id INTEGER NOT NULL, PRIMARY KEY (edition, competition, stage, club_id))
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_cont_match (id INTEGER PRIMARY KEY, edition INTEGER NOT NULL, competition TEXT NOT NULL,
                                                          stage TEXT NOT NULL, grp INTEGER NOT NULL DEFAULT 0,
                                                          matchday INTEGER NOT NULL DEFAULT 0, tie INTEGER NOT NULL DEFAULT 0,
                                                          leg INTEGER NOT NULL DEFAULT 1, date TEXT NOT NULL,
                                                          home_club_id INTEGER NOT NULL, away_club_id INTEGER NOT NULL,
                                                          home_goals INTEGER, away_goals INTEGER,
                                                          extra_home_goals INTEGER, extra_away_goals INTEGER,
                                                          pens_home INTEGER, pens_away INTEGER,
                                                          winner_club_id INTEGER, decided_by TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_cont_match_date ON career_cont_match (date)";
        yield return "CREATE INDEX IF NOT EXISTS career_cont_match_stage ON career_cont_match (edition, competition, stage)";
        // a stage is drawn once; the row says it has been
        yield return """
            CREATE TABLE IF NOT EXISTS career_cont_drawn (edition INTEGER NOT NULL, competition TEXT NOT NULL, stage TEXT NOT NULL,
                                                          PRIMARY KEY (edition, competition, stage))
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_cont_won (edition INTEGER NOT NULL, competition TEXT NOT NULL, club_id INTEGER NOT NULL,
                                                        PRIMARY KEY (edition, competition))
            """;
        // a competition's prize money, each sum paid once: what for ("reach:ucl-lp", "out:uecl-q3-mp",
        // "match:812", "table:uel-lp", "value", "winner") and how much (docs/economy.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_cont_prize (edition INTEGER NOT NULL, competition TEXT NOT NULL, what TEXT NOT NULL,
                                                          club_id INTEGER NOT NULL, amount INTEGER NOT NULL,
                                                          PRIMARY KEY (edition, competition, what, club_id))
            """;
        // schema 12: a league played in phases (docs/league-structures.md). A fixture of a second
        // phase names the group it belongs to; the carry row is what each club took into it.
        yield return """
            CREATE TABLE IF NOT EXISTS career_phase_carry (season INTEGER NOT NULL, competition_id INTEGER NOT NULL,
                                                           club_id INTEGER NOT NULL, phase TEXT NOT NULL, ordinal INTEGER NOT NULL,
                                                           points INTEGER NOT NULL, played INTEGER NOT NULL, won INTEGER NOT NULL,
                                                           drawn INTEGER NOT NULL, lost INTEGER NOT NULL,
                                                           goals_for INTEGER NOT NULL, goals_against INTEGER NOT NULL,
                                                           PRIMARY KEY (season, competition_id, club_id))
            """;
        // a match you are watching, between one minute and the next (MatchEngine.MatchState as JSON)
        yield return "CREATE TABLE IF NOT EXISTS match_live (fixture_id INTEGER PRIMARY KEY, minute INTEGER NOT NULL, state TEXT NOT NULL)";

        // a country's squad for one international window: picked when the window opens, kept so it
        // is the same side all the way through it, and picked again next time (docs/national-teams.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_national_squad (club_id INTEGER NOT NULL REFERENCES club(id) ON DELETE CASCADE,
                                                              window TEXT NOT NULL, player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                              position INTEGER NOT NULL, picked_at TEXT NOT NULL,
                                                              PRIMARY KEY (club_id, window, player_id))
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_national_squad_player ON career_national_squad (player_id, window)";

        // how many players each country keeps: its size when the career first saw it,
        // never under the floor (CareerGame.NationIntake)
        yield return "CREATE TABLE IF NOT EXISTS career_nation_size (nation_id INTEGER PRIMARY KEY, players INTEGER NOT NULL)";

        // a country's rating, the FIFA ranking's own: a running Elo that every international moves
        yield return """
            CREATE TABLE IF NOT EXISTS career_nation_rating (club_id INTEGER PRIMARY KEY REFERENCES club(id) ON DELETE CASCADE,
                                                             points REAL NOT NULL, played INTEGER NOT NULL DEFAULT 0)
            """;

        // the same ratings as each season ended, kept so a past season's FIFA ranking can be looked at
        yield return """
            CREATE TABLE IF NOT EXISTS career_nation_rating_season (season INTEGER NOT NULL,
                                                                    club_id INTEGER NOT NULL REFERENCES club(id) ON DELETE CASCADE,
                                                                    points REAL NOT NULL, played INTEGER NOT NULL DEFAULT 0,
                                                                    PRIMARY KEY (season, club_id))
            """;

        // the internationals themselves; a country plays no league, so they are not fixtures
        yield return """
            CREATE TABLE IF NOT EXISTS career_international (id INTEGER PRIMARY KEY, window TEXT NOT NULL, date TEXT NOT NULL,
                                                             kind TEXT NOT NULL, home_club_id INTEGER NOT NULL REFERENCES club(id),
                                                             away_club_id INTEGER NOT NULL REFERENCES club(id),
                                                             home_goals INTEGER, away_goals INTEGER, neutral INTEGER NOT NULL DEFAULT 0)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_international_date ON career_international (date)";
        yield return "CREATE INDEX IF NOT EXISTS career_international_home ON career_international (home_club_id)";
        yield return "CREATE INDEX IF NOT EXISTS career_international_away ON career_international (away_club_id)";

        // a cap: one player's appearance for his country. Internationals are not fixtures of any
        // league, so a player's record of them is kept here (docs/national-teams.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_national_cap (club_id INTEGER NOT NULL REFERENCES club(id) ON DELETE CASCADE,
                                                            player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                            date TEXT NOT NULL, kind TEXT NOT NULL, competition TEXT,
                                                            minutes INTEGER NOT NULL, goals INTEGER NOT NULL DEFAULT 0,
                                                            assists INTEGER NOT NULL DEFAULT 0, rating REAL,
                                                            PRIMARY KEY (player_id, date))
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_national_cap_team ON career_national_cap (club_id)";

        // Each competition's own season, by its own calendar. A country's file says when its
        // season runs, and those windows do not agree: England plays July to June, Brazil and
        // Sweden a calendar year. A league is therefore not "in season 2026" because the career
        // is — it has a season of its own, which opens and settles on its own dates, whatever the
        // rest of the world is doing (docs/season.md).
        yield return """
            CREATE TABLE IF NOT EXISTS career_competition_season (competition_id INTEGER NOT NULL, season INTEGER NOT NULL,
                                                                  starts TEXT NOT NULL, ends TEXT NOT NULL,
                                                                  state TEXT NOT NULL DEFAULT 'playing', settled_on TEXT,
                                                                  PRIMARY KEY (competition_id, season))
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_competition_season_state ON career_competition_season (state, ends)";

        // A country whose leagues have all finished: promotion and relegation are worked out for
        // the whole country at once, so the row says it has been done and it is not done twice.
        yield return """
            CREATE TABLE IF NOT EXISTS career_country_season (season INTEGER NOT NULL, country INTEGER NOT NULL,
                                                              settled_on TEXT NOT NULL,
                                                              PRIMARY KEY (season, country))
            """;
        // a club that changed division, kept as it was made: once the clubs have moved the tables
        // no longer say what moved them, so the move itself is what is remembered
        yield return """
            CREATE TABLE IF NOT EXISTS career_division_move (season INTEGER NOT NULL, club_id INTEGER NOT NULL,
                                                             from_id INTEGER NOT NULL, to_id INTEGER NOT NULL,
                                                             up INTEGER NOT NULL, why TEXT NOT NULL, applied_on TEXT,
                                                             PRIMARY KEY (season, club_id))
            """;
        // schema 21: the manager market (docs/career-mode-plan.md). A club of the world whose job
        // is open, waiting to be filled; the world has no managers of its own, so a vacancy is
        // simply a club between them, and one nobody takes is filled by somebody unnamed.
        yield return """
            CREATE TABLE IF NOT EXISTS career_vacancy (club_id INTEGER PRIMARY KEY REFERENCES club(id),
                                                       -- null for a country, which plays in no league
                                                       competition_id INTEGER REFERENCES competition(id),
                                                       opened TEXT NOT NULL, closes TEXT NOT NULL,
                                                       -- why the job came open, in the words the news used
                                                       reason TEXT NOT NULL,
                                                       -- how big a job it is: the club's strength, or a country's
                                                       -- ranking, which is what your reputation is weighed against
                                                       reputation INTEGER NOT NULL,
                                                       -- 'club' or 'nation'
                                                       kind TEXT NOT NULL DEFAULT 'club',
                                                       -- what the club wants from its next manager, read off its
                                                       -- situation when the job opened (CareerGame.ClubNeed)
                                                       need TEXT)
            """;
        // a job you asked for (kind 'application') or were asked about (kind 'approach'), and
        // what became of it: open, accepted, rejected (they said no), declined (you did),
        // expired, or gone (the club appointed somebody else while it waited)
        yield return """
            CREATE TABLE IF NOT EXISTS career_job_offer (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL REFERENCES club(id),
                                                         competition_id INTEGER REFERENCES competition(id),
                                                         kind TEXT NOT NULL, date TEXT NOT NULL,
                                                         -- the day they make up their mind about you (an application)
                                                         decides TEXT NOT NULL,
                                                         -- the day the offer is off the table
                                                         expires TEXT NOT NULL, status TEXT NOT NULL, note TEXT,
                                                         -- which kind of job is being talked about: 'club' or 'nation'
                                                         job TEXT NOT NULL DEFAULT 'club',
                                                         contract_seasons INTEGER, contract_said TEXT, relegation TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_job_offer_status ON career_job_offer (status, decides)";
        // every job you have held, so a manager's record is his spells' and not his club's
        yield return """
            CREATE TABLE IF NOT EXISTS career_job (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL REFERENCES club(id),
                                                   competition_id INTEGER REFERENCES competition(id),
                                                   started TEXT NOT NULL, ended TEXT, why TEXT,
                                                   -- 'club' or 'nation': a manager can hold one of each at once
                                                   kind TEXT NOT NULL DEFAULT 'club',
                                                   -- a national job's contract end (docs/manager-standing.md, step 6)
                                                   contract_ends TEXT)
            """;
        // schema 27: what the board asked of you this season, in every competition you are in
        // (docs/objectives.md). A row is written once, when the objective becomes known, and is
        // never recomputed: the board asked for something on a day, and that is what it asked for,
        // whoever you sign afterwards. A league that splits into groups is the one thing that can
        // change an objective, and it does so by superseding the old row with a new one and saying
        // why, so the change is a board message and a line of history rather than a number moving.
        yield return """
            CREATE TABLE IF NOT EXISTS career_objective (id INTEGER PRIMARY KEY, season INTEGER NOT NULL,
                                                         club_id INTEGER NOT NULL REFERENCES club(id) ON DELETE CASCADE,
                                                         -- 'league', 'cup' or 'continental'
                                                         kind TEXT NOT NULL,
                                                         -- the competition this is about, as its own screens name it
                                                         competition TEXT NOT NULL, name TEXT NOT NULL,
                                                         -- league: the place to finish by. cup and Europe: the round to reach,
                                                         -- as an ordinal from the first round of the competition
                                                         target INTEGER NOT NULL,
                                                         -- what is asked, with its number in it, and the sentence under it
                                                         text TEXT NOT NULL, detail TEXT NOT NULL,
                                                         set_on TEXT NOT NULL,
                                                         -- why this row exists, where it replaced another
                                                         reason TEXT,
                                                         -- null while the season runs, then 'met', 'missed' or 'superseded'
                                                         outcome TEXT, result INTEGER, result_text TEXT, closed_on TEXT,
                                                         -- how hard the board presses it: 'must', 'should' or 'like'
                                                         -- (docs/board.md); null on a row written before weights
                                                         weight TEXT)
            """;
        yield return "CREATE UNIQUE INDEX IF NOT EXISTS career_objective_one ON career_objective (season, club_id, kind, competition) WHERE outcome IS NOT 'superseded'";

        // Every move your reputation has made, and what moved it. Reputation used to be one
        // number that changed once a season with nothing said about why; a ledger is what lets a
        // screen tell you that winning the league was worth six and being sacked cost you five
        // (docs/reputation.md).
        yield return """
            CREATE TABLE IF NOT EXISTS career_reputation (id INTEGER PRIMARY KEY,
                                                          season INTEGER NOT NULL, day TEXT NOT NULL,
                                                          -- what the move was for, and once per season per tag:
                                                          -- 'season', 'idle', 'sacked-<day>', 'quit-<day>'
                                                          tag TEXT NOT NULL,
                                                          delta INTEGER NOT NULL, after INTEGER NOT NULL,
                                                          -- a line for the screen, and the working under it
                                                          reason TEXT NOT NULL, detail TEXT NOT NULL)
            """;
        yield return "CREATE UNIQUE INDEX IF NOT EXISTS career_reputation_once ON career_reputation (season, tag)";

        // Who pays to have their name on a club, and what they pay for it. A club's commercial
        // income used to be one number worked out from what its squad was worth; it is the sum of
        // its signed deals now, so a club that goes up, gets into Europe or simply becomes a
        // bigger name is offered more (docs/sponsorship.md).
        yield return """
            CREATE TABLE IF NOT EXISTS career_sponsor (id INTEGER PRIMARY KEY,
                                                       club_id INTEGER NOT NULL REFERENCES club(id) ON DELETE CASCADE,
                                                       -- shirt | kit | stadium | sleeve
                                                       slot TEXT NOT NULL,
                                                       sponsor TEXT NOT NULL, trade TEXT NOT NULL,
                                                       -- flat | bonus | short: what shape the deal is
                                                       kind TEXT NOT NULL,
                                                       -- what it pays a season whatever happens, and what
                                                       -- winning things adds on top, as a share of it
                                                       annual INTEGER NOT NULL, bonus_pc INTEGER NOT NULL,
                                                       -- what the deal pays per division moved from the one it
                                                       -- was signed in, as a percentage of the rate
                                                       down_pc INTEGER NOT NULL DEFAULT 100,
                                                       up_pc INTEGER NOT NULL DEFAULT 100,
                                                       signed_tier INTEGER NOT NULL DEFAULT 1,
                                                       -- the summer review: tenths of a percent of the rate a
                                                       -- place, against the place it was measured from. 0 is a
                                                       -- deal nothing about the season can change.
                                                       review_pc INTEGER NOT NULL DEFAULT 0,
                                                       review_both INTEGER NOT NULL DEFAULT 0,
                                                       review_place INTEGER NOT NULL DEFAULT 0,
                                                       review_clubs INTEGER NOT NULL DEFAULT 0,
                                                       signed INTEGER NOT NULL, until INTEGER NOT NULL,
                                                       -- the club's standing when it signed, which a sponsor's
                                                       -- price for leaving grows from (Engine.CareerGame.SponsorExit)
                                                       signed_standing INTEGER)
            """;
        yield return "CREATE UNIQUE INDEX IF NOT EXISTS career_sponsor_slot ON career_sponsor (club_id, slot)";
        // the proposals in front of YOU. The world's clubs are never offered anything: their
        // boards sign the best of the three the moment a slot falls empty.
        yield return """
            CREATE TABLE IF NOT EXISTS career_sponsor_offer (id INTEGER PRIMARY KEY,
                                                             club_id INTEGER NOT NULL REFERENCES club(id) ON DELETE CASCADE,
                                                             slot TEXT NOT NULL, sponsor TEXT NOT NULL, trade TEXT NOT NULL,
                                                             kind TEXT NOT NULL, annual INTEGER NOT NULL,
                                                             bonus_pc INTEGER NOT NULL, years INTEGER NOT NULL,
                                                             down_pc INTEGER NOT NULL DEFAULT 100,
                                                             up_pc INTEGER NOT NULL DEFAULT 100,
                                                             review_pc INTEGER NOT NULL DEFAULT 0,
                                                             review_both INTEGER NOT NULL DEFAULT 0,
                                                             review_place INTEGER NOT NULL DEFAULT 0,
                                                             review_clubs INTEGER NOT NULL DEFAULT 0,
                                                             season INTEGER NOT NULL, closes TEXT NOT NULL)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_sponsor_offer_club ON career_sponsor_offer (club_id, slot)";
        // a club's own moves, for its transfers popup (Engine.CareerGame.ClubPast): without these a
        // club page read every move in the world
        // your club's training ground and medical department, a rating each and what you put in every
        // summer; the world's clubs keep none and theirs are where their standing puts them
        // (Engine.CareerGame.Facilities)
        yield return """
            CREATE TABLE IF NOT EXISTS career_facility (club_id INTEGER NOT NULL, kind TEXT NOT NULL, rating REAL NOT NULL,
                                                        spend INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (club_id, kind))
            """;
        // every club's three facilities, a level from 1 to 10 each: the level it started the career at
        // (what its running costs already pay for), seasons gone short of upkeep, and a level being
        // built — what it is paid so far and when it opens (Engine.CareerGame.Facilities)
        yield return """
            CREATE TABLE IF NOT EXISTS club_facility (club_id INTEGER NOT NULL, kind TEXT NOT NULL, level INTEGER NOT NULL,
                                                      base INTEGER NOT NULL, worn INTEGER NOT NULL DEFAULT 0,
                                                      building_to INTEGER, starts TEXT, opens TEXT, cost INTEGER NOT NULL DEFAULT 0,
                                                      paid INTEGER NOT NULL DEFAULT 0, monthly INTEGER NOT NULL DEFAULT 0, refused TEXT,
                                                      PRIMARY KEY (club_id, kind))
            """;
        // what one of your players is learning on the training ground: a skill and a position, each
        // with the share of it done (Engine.CareerGame.Learning)
        yield return """
            CREATE TABLE IF NOT EXISTS player_learning (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                        skill TEXT, skill_done REAL NOT NULL DEFAULT 0,
                                                        position INTEGER, position_done REAL NOT NULL DEFAULT 0)
            """;
        // the ground as your club has built on it: the seats added, works agreed and how far they are
        // paid, and the day the board last said no (Engine.CareerGame.Facilities)
        yield return """
            CREATE TABLE IF NOT EXISTS career_ground (club_id INTEGER PRIMARY KEY, built INTEGER NOT NULL DEFAULT 0,
                                                      building INTEGER NOT NULL DEFAULT 0, size TEXT, starts TEXT, opens TEXT,
                                                      cost INTEGER NOT NULL DEFAULT 0, paid INTEGER NOT NULL DEFAULT 0,
                                                      monthly INTEGER NOT NULL DEFAULT 0, refused TEXT)
            """;
        // who owns a club that has changed hands, and what he puts in or takes out (Engine.CareerGame.Takeovers)
        yield return """
            CREATE TABLE IF NOT EXISTS career_owner (club_id INTEGER PRIMARY KEY, since TEXT NOT NULL, kind TEXT NOT NULL, name TEXT NOT NULL,
                                                     backing INTEGER NOT NULL DEFAULT 0, backing_until INTEGER NOT NULL DEFAULT 0,
                                                     loan_left INTEGER NOT NULL DEFAULT 0, loan_monthly INTEGER NOT NULL DEFAULT 0)
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_takeover (id INTEGER PRIMARY KEY, season INTEGER NOT NULL, club_id INTEGER NOT NULL, date TEXT NOT NULL,
                                                        kind TEXT NOT NULL, name TEXT NOT NULL, cleared INTEGER NOT NULL, put_in INTEGER NOT NULL)
            """;
        yield return "CREATE INDEX IF NOT EXISTS transfer_from ON transfer (from_club_id, date)";
        yield return "CREATE INDEX IF NOT EXISTS transfer_to ON transfer (to_club_id, date)";

        // The players you have put up for sale, and what you want for them. Before this a player
        // you no longer wanted could only be RELEASED — given away, with his contract paid off —
        // or left to sit on the wage bill until somebody happened to bid (docs/selling.md).
        yield return """
            CREATE TABLE IF NOT EXISTS career_listed (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                      -- what you are asking for him
                                                      asking INTEGER NOT NULL,
                                                      listed TEXT NOT NULL)
            """;

        // The players you have said can go out on loan, and the clubs that have asked for one of
        // them. Until this, loans only ever started with you: nobody came and asked
        // (docs/loans.md).
        yield return """
            CREATE TABLE IF NOT EXISTS career_loanable (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                        listed TEXT NOT NULL)
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_loan_request (id INTEGER PRIMARY KEY, date TEXT NOT NULL,
                                                            player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                            -- who wants him, and what share of his wages they will pay
                                                            club_id INTEGER NOT NULL REFERENCES club(id),
                                                            wage_share INTEGER NOT NULL,
                                                            status TEXT NOT NULL, expires TEXT NOT NULL)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_loan_request_open ON career_loan_request (status, player_id)";

        // A negotiation in progress: a fee with a selling club, a wage with one of your players,
        // a share of wages with a club you are borrowing from. Until this, every number the world
        // named was its last word — a club wanted a price and would take not one euro less
        // (docs/negotiation.md). What is kept here is what they ASK, the least they would take,
        // how hard they hold out for the first against the second, and how many times you have
        // been back to them. The floor and the resolve are never shown.
        yield return """
            CREATE TABLE IF NOT EXISTS career_bargain (id INTEGER PRIMARY KEY,
                                                    -- 'transfer', 'contract', 'loan' or 'loanout'
                                                    kind TEXT NOT NULL,
                                                    player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                    -- the club on the other side; your own player has none
                                                    club_id INTEGER REFERENCES club(id),
                                                    -- the thing being talked about, where it has a row of its own
                                                    ref_id INTEGER,
                                                    opened TEXT NOT NULL, touched TEXT NOT NULL,
                                                    -- what they ask, the least they would take, and how hard they hold (0-100)
                                                    asking INTEGER NOT NULL, floor INTEGER NOT NULL, resolve INTEGER NOT NULL,
                                                    -- the figure they last named out loud, which is not what they would name next
                                                    wants INTEGER,
                                                    -- how badly they want it (0-100) and this side's own temper (0-10000).
                                                    -- The floor and resolve above are what those came to when the talk opened;
                                                    -- they are worked out again each time, because a closing window moves them
                                                    -- and going back tomorrow should not meet yesterday's club.
                                                    keen INTEGER, roll INTEGER,
                                                    -- somebody else in for the same player, who can simply sign him
                                                    rival_club_id INTEGER REFERENCES club(id),
                                                    -- how many times you have been back, and your last number
                                                    round INTEGER NOT NULL DEFAULT 0, offered INTEGER,
                                                    -- 'open', 'agreed' or 'broken'
                                                    status TEXT NOT NULL, why TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_bargain_who ON career_bargain (kind, player_id, status)";

        // An offer of yours the other side is thinking over (docs/transfer-deals-plan.md, 0b): the
        // whole package as you sent it, put to them on the day it is due.
        yield return """
            CREATE TABLE IF NOT EXISTS career_sent (id INTEGER PRIMARY KEY,
                                                 -- 'offer', 'renew' or 'loan'
                                                 kind TEXT NOT NULL,
                                                 player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                 -- the club you sent it as, and the club he is at (none for a free agent)
                                                 mine INTEGER NOT NULL REFERENCES club(id),
                                                 club_id INTEGER REFERENCES club(id),
                                                 fee INTEGER NOT NULL, wage INTEGER NOT NULL, years INTEGER NOT NULL,
                                                 wage_share INTEGER, option_fee INTEGER,
                                                 -- who has it: 'club', then 'man' once his club has said yes
                                                 stage TEXT NOT NULL,
                                                 sent TEXT NOT NULL, due TEXT NOT NULL,
                                                 -- 'waiting', 'answered' (your move), 'closed' or 'withdrawn'
                                                 status TEXT NOT NULL,
                                                 -- what they said, and the fee and the wage they named
                                                 answer TEXT, message TEXT, asking INTEGER, wage_asked INTEGER)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_sent_open ON career_sent (status, player_id)";

        // What an offer carries beside its fee (docs/transfer-deals-plan.md, 1): a DealTerms as JSON,
        // for an offer of yours ('sent'), what his club asked for in its answer ('asked'), a deal
        // waiting for the window ('agreed', by player) and a bid for one of yours ('bid').
        yield return """
            CREATE TABLE IF NOT EXISTS career_deal_terms (of TEXT NOT NULL, ref_id INTEGER NOT NULL, terms TEXT NOT NULL,
                                                       -- what of the fee is paid after the day he moves
                                                       later INTEGER NOT NULL DEFAULT 0,
                                                       PRIMARY KEY (of, ref_id))
            WITHOUT ROWID
            """;
        // The men of yours you have been told bigger clubs are watching, once for each contract, and the
        // release clauses clubs have paid for them (CareerGame.ContractExtras): 'open' until he answers,
        // then 'gone', 'stayed' or 'off'.
        yield return "CREATE TABLE IF NOT EXISTS career_circled (player_id INTEGER NOT NULL, contract_ends TEXT NOT NULL, told TEXT NOT NULL, PRIMARY KEY (player_id, contract_ends)) WITHOUT ROWID";
        yield return """
            CREATE TABLE IF NOT EXISTS career_clause_paid (id INTEGER PRIMARY KEY, player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                        club_id INTEGER NOT NULL, buyer_club_id INTEGER NOT NULL, clause INTEGER NOT NULL,
                                                        wage INTEGER NOT NULL, paid TEXT NOT NULL, due TEXT NOT NULL, status TEXT NOT NULL)
            """;
        // Every promise of money a deal of yours leaves behind: the parts of a fee still to pay, the
        // add-ons, and the seller's share of the profit when he is sold on.
        yield return """
            CREATE TABLE IF NOT EXISTS career_deal_clause (id INTEGER PRIMARY KEY,
                                                        player_id INTEGER NOT NULL REFERENCES player(id) ON DELETE CASCADE,
                                                        -- 'instalment', 'apps', 'goals', 'trophy' or 'sell_on'
                                                        kind TEXT NOT NULL,
                                                        payer_club_id INTEGER NOT NULL, payee_club_id INTEGER NOT NULL,
                                                        -- the money; for a share of the profit, the fee it is counted over
                                                        amount INTEGER NOT NULL, share INTEGER, threshold INTEGER,
                                                        -- his matches or goals for the club, or its titles, when he came
                                                        base INTEGER NOT NULL DEFAULT 0,
                                                        -- the day a part is due, or the last day an add-on can be reached
                                                        due TEXT,
                                                        -- 'open', 'paid' or 'lapsed'
                                                        status TEXT NOT NULL, made TEXT NOT NULL, settled TEXT, paid INTEGER)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_deal_clause_open ON career_deal_clause (status, player_id)";

        // What you know about a player, and the scouts out looking (docs/scouting.md). Until this
        // the transfer search handed you every player alive with his true level on it, so there
        // was nothing to find out and nothing to decide. Only players somebody has actually
        // watched get a row: what you know of everyone else is read off how near he plays to you.
        yield return """
            CREATE TABLE IF NOT EXISTS career_knowledge (player_id INTEGER PRIMARY KEY REFERENCES player(id) ON DELETE CASCADE,
                                                         -- 0-100, what scouting has ADDED over the floor you get for nothing
                                                         known INTEGER NOT NULL,
                                                         seen TEXT NOT NULL)
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_scouting (id INTEGER PRIMARY KEY,
                                                        staff_id INTEGER NOT NULL REFERENCES staff(id) ON DELETE CASCADE,
                                                        -- 'player' or 'competition'
                                                        kind TEXT NOT NULL,
                                                        player_id INTEGER REFERENCES player(id) ON DELETE CASCADE,
                                                        competition_id INTEGER REFERENCES competition(id),
                                                        started TEXT NOT NULL, until TEXT NOT NULL,
                                                        -- 'out' while he is away, then 'done'
                                                        status TEXT NOT NULL, found INTEGER NOT NULL DEFAULT 0)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_scouting_open ON career_scouting (status, until)";

        // The rest of a player's match, for YOUR club only (docs/match-detail.md).
        //
        // The engine counts all of this for every player in every match in the world — it is what
        // a rating is made of — and has always thrown it away. Keeping it for everybody is not on:
        // player_match alone is already 49 MB of a 232 MB save half a season in, and it is one row
        // per player per match across twelve thousand clubs. So the world keeps the headline
        // numbers it always kept, and the detail is kept where somebody will actually look at it.
        yield return """
            CREATE TABLE IF NOT EXISTS player_match_detail (fixture_id INTEGER NOT NULL REFERENCES fixture(id) ON DELETE CASCADE,
                                                            player_id INTEGER NOT NULL,
                                                            shots INTEGER NOT NULL, passes INTEGER NOT NULL,
                                                            passes_done INTEGER NOT NULL, key_passes INTEGER NOT NULL,
                                                            dribbles INTEGER NOT NULL, dribbles_done INTEGER NOT NULL,
                                                            tackles INTEGER NOT NULL, duels_lost INTEGER NOT NULL,
                                                            saves INTEGER NOT NULL,
                                                            PRIMARY KEY (fixture_id, player_id))
            """;
        yield return "CREATE INDEX IF NOT EXISTS player_match_detail_player ON player_match_detail (player_id)";

        // The people who pay to be there (docs/fans.md). A club's gate was a season's takings over
        // nineteen, paid out whatever had happened — the same cheque for a derby in a title race
        // as for a dead rubber with four defeats behind it. Kept for YOUR club only, like morale:
        // the world's clubs keep the flat gate they always had.
        yield return """
            CREATE TABLE IF NOT EXISTS career_fans (club_id INTEGER PRIMARY KEY REFERENCES club(id),
                                                    -- 0-100, 60 is the settled point the economy always assumed
                                                    confidence REAL NOT NULL,
                                                    -- what you charge a head; null until you set it yourself
                                                    ticket_price INTEGER)
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_attendance (fixture_id INTEGER PRIMARY KEY REFERENCES fixture(id) ON DELETE CASCADE,
                                                          crowd INTEGER NOT NULL, capacity INTEGER NOT NULL,
                                                          ticket INTEGER NOT NULL, gate INTEGER NOT NULL,
                                                          derby INTEGER NOT NULL DEFAULT 0)
            """;
        // Every move of the supporters' mood and what moved it (docs/fans.md): the season's line on
        // Club → Supporters, and the reason under each turn of it. Your clubs only, like the rest.
        yield return """
            CREATE TABLE IF NOT EXISTS career_fans_log (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                        date TEXT NOT NULL, confidence REAL NOT NULL,
                                                        -- match, week, price, departure, word
                                                        cause TEXT NOT NULL, detail TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_fans_log_club ON career_fans_log (club_id, date)";
        // The players your own crowd has turned on, and since when (docs/fans.md). A row is the
        // state, kept so that one decent afternoon does not bring them round: they come back when
        // he is near the others in his line again.
        yield return """
            CREATE TABLE IF NOT EXISTS career_fan_player (player_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                          since TEXT NOT NULL)
            """;

        // What you were asked and what you said (docs/press.md). One a week at most, and only
        // when the week has given a reporter something to ask about.
        yield return """
            CREATE TABLE IF NOT EXISTS career_press (id INTEGER PRIMARY KEY, date TEXT NOT NULL,
                                                     -- what was asked, and about whom
                                                     ask TEXT NOT NULL, about_club_id INTEGER, about_player_id INTEGER,
                                                     question TEXT NOT NULL,
                                                     -- null until you answer it; it lapses if you never do
                                                     line TEXT, answered TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_press_open ON career_press (answered, date)";
        // schema 55: a club's talks with a player about a new contract (docs/contracts.md, part 2):
        // the deal they were about, when they last talked, what he said and why
        yield return """
            CREATE TABLE IF NOT EXISTS career_renewal (player_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                       contract_ends TEXT NOT NULL, talked_on TEXT NOT NULL,
                                                       answer TEXT NOT NULL, reason TEXT NOT NULL, offer INTEGER NOT NULL)
            """;
        // schema 56: the players every other club has put up for sale (docs/contracts.md, part 3):
        // since when, why, whether he is still waiting to be loaned first, what he opened at, what is
        // asked now, and how many window weeks he has gone unsold
        yield return """
            CREATE TABLE IF NOT EXISTS career_world_listed (player_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                            since TEXT NOT NULL, reason TEXT NOT NULL, waiting INTEGER NOT NULL,
                                                            opening INTEGER NOT NULL, asking INTEGER NOT NULL,
                                                            weeks INTEGER NOT NULL DEFAULT 0)
            """;
        // schema 57: a player at another club who has asked to leave (docs/contracts.md, part 5):
        // when, why, and whether his club let him
        yield return """
            CREATE TABLE IF NOT EXISTS career_world_request (player_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                       asked_on TEXT NOT NULL, reason TEXT NOT NULL, granted INTEGER NOT NULL)
            """;
        // a move a player wanted and his club turned down (docs/contracts.md, part 6): who bid, on
        // what wage, and when. He will not sign again at his club, and when his deal ends he joins
        // the club that wanted him, on its terms, as a free agent
        yield return """
            CREATE TABLE IF NOT EXISTS career_suitor (player_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                      suitor_id INTEGER NOT NULL, wage INTEGER NOT NULL, since TEXT NOT NULL)
            """;
        // the cup ties a club has been paid for winning, and what (docs/economy.md, cup money):
        // paid once, the day after the tie is settled
        yield return """
            CREATE TABLE IF NOT EXISTS career_cup_paid (tie_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL, prize INTEGER NOT NULL)
            """;
        // what each league can afford of the world's going wage (docs/economy.md, the pay scale),
        // worked out with the season's money
        yield return """
            CREATE TABLE IF NOT EXISTS career_pay_scale (competition_id INTEGER PRIMARY KEY, scale REAL NOT NULL)
            """;
        // and the least each club pays a senior player (CareerGame.Pay): its base, and the value of
        // its league's typical player, against which a man's own value sets where he sits under it
        yield return """
            CREATE TABLE IF NOT EXISTS career_pay_floor (club_id INTEGER PRIMARY KEY, base INTEGER NOT NULL, typical INTEGER NOT NULL)
            """;
        // the best a player has been while the career has watched him (docs/youth.md, part 6): a man
        // who has fallen well below it and no longer plays is one who thinks about stopping
        yield return """
            CREATE TABLE IF NOT EXISTS player_peak (player_id INTEGER PRIMARY KEY, peak INTEGER NOT NULL)
            """;
        // who stopped, when, and the club he last played for (docs/youth.md, part 8): the world
        // takes in as many boys a year as it lost men, so it stays the size it is
        yield return """
            CREATE TABLE IF NOT EXISTS player_retired (player_id INTEGER PRIMARY KEY, club_id INTEGER, on_date TEXT NOT NULL)
            """;
        // every club's academy (docs/youth.md, part 3): how good it is, 0-100, which moves a little
        // each season with the club's standing and what is spent on it; and for your own club what
        // you put into it a season and what your head of youth looks for
        yield return """
            CREATE TABLE IF NOT EXISTS career_academy (club_id INTEGER PRIMARY KEY, rating REAL NOT NULL,
                                                       spend INTEGER NOT NULL DEFAULT 0, focus TEXT)
            """;
        // where the money goes (docs/economy.md): your club's standing rule for money taken beyond the
        // season's plan — the share to transfers and to wages, in percent, the rest kept — and the share
        // of a sale fee that reaches the budgets; and how much beyond the plan this season has already
        // been shared out (its high-water mark). No row is the old way: half of a fee to transfers.
        yield return """
            CREATE TABLE IF NOT EXISTS career_money_rule (club_id INTEGER PRIMARY KEY, to_transfers INTEGER NOT NULL DEFAULT 0,
                                                          to_wages INTEGER NOT NULL DEFAULT 0, sale_pc INTEGER NOT NULL DEFAULT 50,
                                                          season INTEGER NOT NULL DEFAULT 0, shared INTEGER NOT NULL DEFAULT 0)
            """;
        // schema 58: which club took each continental place a country had in an edition, and why
        // (docs/continental-places.md). Settled once per body and edition, before its first draw;
        // a place nobody could take keeps its row with no club, and the body hands it out.
        yield return """
            CREATE TABLE IF NOT EXISTS career_cont_place (edition INTEGER NOT NULL, body TEXT NOT NULL, country TEXT NOT NULL,
                                                          competition TEXT NOT NULL, slot TEXT NOT NULL, n INTEGER NOT NULL,
                                                          stage TEXT NOT NULL, club_id INTEGER, how TEXT NOT NULL,
                                                          ord INTEGER NOT NULL,
                                                          PRIMARY KEY (edition, body, country, competition, slot, n))
            """;

        // schema 60: what the press, the board and your players asked you, and what you said
        // (docs/conversations.md). The facts the question was asked from are kept beside it, so the
        // answers can be built again whenever it is looked at.
        yield return """
            CREATE TABLE IF NOT EXISTS career_conversation (id INTEGER PRIMARY KEY, date TEXT NOT NULL,
                                                            -- 'press', 'board' or 'player'
                                                            who TEXT NOT NULL, topic TEXT NOT NULL,
                                                            -- your club on the day: a question does not follow you to another job
                                                            club_id INTEGER NOT NULL,
                                                            about_player_id INTEGER, about_club_id INTEGER, fixture_id INTEGER,
                                                            question TEXT NOT NULL, facts TEXT,
                                                            -- null until you answer; lapsed when they stop waiting
                                                            answer TEXT, answered TEXT, answer_text TEXT, printed TEXT,
                                                            reactions TEXT, pledge TEXT, lapsed INTEGER NOT NULL DEFAULT 0,
                                                            claim TEXT, pledge_id INTEGER, quoted TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_conversation_topic ON career_conversation (topic, date)";
        // and what you said that has to come true, with the day it falls due and what keeping or
        // breaking it will do
        yield return """
            CREATE TABLE IF NOT EXISTS career_pledge (id INTEGER PRIMARY KEY, conversation_id INTEGER, club_id INTEGER NOT NULL,
                                                      -- 'fans' or 'board'
                                                      audience TEXT NOT NULL, kind TEXT NOT NULL,
                                                      player_id INTEGER, about_club_id INTEGER, fixture_id INTEGER,
                                                      season INTEGER NOT NULL DEFAULT 0, target INTEGER NOT NULL DEFAULT 0,
                                                      span INTEGER NOT NULL DEFAULT 0,
                                                      made TEXT NOT NULL, due TEXT NOT NULL,
                                                      -- 'open', 'kept', 'broken', or 'void' once you have left the club
                                                      status TEXT NOT NULL, judged TEXT, detail TEXT NOT NULL,
                                                      on_kept TEXT NOT NULL, on_broken TEXT NOT NULL,
                                                      stakes REAL NOT NULL DEFAULT 1)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_pledge_open ON career_pledge (status)";

        // schema 61: your club's money week by week — the balance and the season's takings and
        // spending so far, written each Monday after the wages — so the finances screen can draw a
        // season as it went rather than one point at its end (docs/economy.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_finance_week (club_id INTEGER NOT NULL, date TEXT NOT NULL, season INTEGER NOT NULL,
                                                            balance INTEGER NOT NULL, income INTEGER NOT NULL, costs INTEGER NOT NULL,
                                                            -- the same takings and spending by source, so far this season
                                                            -- (null on weeks written before they were kept)
                                                            in_gate INTEGER, in_tv INTEGER, in_commercial INTEGER, in_prize INTEGER,
                                                            in_transfers INTEGER, out_wages INTEGER, out_running INTEGER, out_transfers INTEGER,
                                                            PRIMARY KEY (club_id, date))
            """;
        // the searches you have kept on the transfer screen, each the filters as the screen sent
        // them (docs/transfers-search.md); made on any open, as every career table is
        yield return """
            CREATE TABLE IF NOT EXISTS career_saved_search (id INTEGER PRIMARY KEY, name TEXT NOT NULL, query TEXT NOT NULL,
                                                            saved TEXT NOT NULL)
            """;
        // the country you manage has a side of its own: its shape, its XI by slot and its
        // instructions, kept apart from the club's (Engine.CareerGame.NationTactics)
        yield return """
            CREATE TABLE IF NOT EXISTS career_nation_tactics (id INTEGER PRIMARY KEY CHECK (id = 1), formation TEXT NOT NULL DEFAULT '4-3-3',
                                                              mentality INTEGER NOT NULL DEFAULT 2, pressing INTEGER NOT NULL DEFAULT 1,
                                                              line INTEGER NOT NULL DEFAULT 1, tempo INTEGER NOT NULL DEFAULT 1,
                                                              width INTEGER NOT NULL DEFAULT 1, passing INTEGER NOT NULL DEFAULT 1,
                                                              counter INTEGER NOT NULL DEFAULT 0)
            """;
        yield return "CREATE TABLE IF NOT EXISTS career_nation_lineup (slot INTEGER PRIMARY KEY, player_id INTEGER NOT NULL)";
        // the day each club or country last had a new manager — you, or the somebody unnamed who
        // took a job nobody else did — so a board judges a man on his own results, and gives
        // him time to have some, rather than on his predecessor's (Engine.CareerGame.Patience)
        yield return "CREATE TABLE IF NOT EXISTS career_manager_change (club_id INTEGER PRIMARY KEY, date TEXT NOT NULL)";
        // the managers of the world as people (docs/managers.md, "The men themselves"): each with a
        // name, a country, an age and a style that goes where he goes. club_id is the job he has
        // now; out of work it is null, and retired he is kept for his record. player_id is the
        // player he was, for the notable ones who came back as managers (Engine.CareerGame.ManagerPeople)
        yield return """
            CREATE TABLE IF NOT EXISTS career_manager (id INTEGER PRIMARY KEY, name TEXT NOT NULL, nation_id INTEGER,
                                                       born INTEGER NOT NULL, style TEXT NOT NULL, reputation INTEGER NOT NULL,
                                                       club_id INTEGER, status TEXT NOT NULL DEFAULT 'work',
                                                       since TEXT, player_id INTEGER, contract_ends TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_manager_club ON career_manager (club_id)";
        // every job each of them has held since the career began, and how it ended: sacked, left
        // (for a bigger job), not renewed, retired
        yield return """
            CREATE TABLE IF NOT EXISTS career_manager_spell (id INTEGER PRIMARY KEY, manager_id INTEGER NOT NULL, club_id INTEGER NOT NULL,
                                                             started TEXT NOT NULL, ended TEXT, how TEXT, why TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_manager_spell_man ON career_manager_spell (manager_id)";
        yield return "CREATE INDEX IF NOT EXISTS career_manager_spell_club ON career_manager_spell (club_id)";
        // a club's pre-season: when the invitations came, the first match they lead up to, and the
        // day they were answered (Engine.CareerGame.Friendlies, docs/pre-season.md)
        yield return """
            CREATE TABLE IF NOT EXISTS career_friendlies (club_id INTEGER NOT NULL, season INTEGER NOT NULL, offered TEXT NOT NULL,
                                                          first_match TEXT NOT NULL, answered TEXT, rules INTEGER NOT NULL DEFAULT 0,
                                                          PRIMARY KEY (club_id, season))
            """;
        // and each club that asked, for which date and why: club_id 0 is a date nobody asked for.
        // suggested is the assistant's pick, picked what is on the date now, fixture_id the match it became
        yield return """
            CREATE TABLE IF NOT EXISTS career_friendly_offer (id INTEGER PRIMARY KEY, season INTEGER NOT NULL, club_id_for INTEGER NOT NULL,
                                                              date TEXT NOT NULL, club_id INTEGER NOT NULL, region TEXT NOT NULL,
                                                              home INTEGER NOT NULL, money INTEGER NOT NULL, reason TEXT NOT NULL,
                                                              gives TEXT NOT NULL, suggested INTEGER NOT NULL, picked INTEGER NOT NULL,
                                                              fixture_id INTEGER)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_friendly_offer_fixture ON career_friendly_offer (fixture_id) WHERE fixture_id IS NOT NULL";
        // what every country's association asks of it for each campaign, written a month before the
        // campaign and closed when it is over: what an association judges its manager on
        // (Engine.CareerGame.NationBoard)
        yield return """
            CREATE TABLE IF NOT EXISTS career_nation_ask (
                id INTEGER PRIMARY KEY, team INTEGER NOT NULL, tag TEXT NOT NULL, body TEXT NOT NULL,
                competition TEXT NOT NULL, edition INTEGER NOT NULL,
                -- qualifying, finals or nations-league; stage is a Nations League country's league
                kind TEXT NOT NULL, stage TEXT, name TEXT NOT NULL,
                -- where the ranking put it among how many, and what was asked: the places going
                -- through, the stage to reach (the stage count: win it), or the group place
                seed INTEGER NOT NULL, field INTEGER NOT NULL, target INTEGER NOT NULL,
                text TEXT NOT NULL, detail TEXT NOT NULL,
                -- the ways of falling short and what each would cost, as JSON: [{"What": "missing out", "Cost": 1.8}]
                misses TEXT, set_on TEXT NOT NULL,
                -- once over: met, missed or void; the disappointments it costs (below 0 a credit);
                -- the country's last match in it, since a manager who came after it is not judged on it
                outcome TEXT, result_text TEXT, points REAL, last_match TEXT, closed_on TEXT,
                UNIQUE (team, tag))
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_nation_ask_tag ON career_nation_ask (tag)";
        yield return "CREATE INDEX IF NOT EXISTS career_nation_ask_open ON career_nation_ask (outcome)";
        foreach (var sql in Watching()) yield return sql;
        foreach (var sql in BoardMoves()) yield return sql;
        foreach (var sql in BoardCharacter()) yield return sql;
        foreach (var sql in MatchDay()) yield return sql;
    }

    /// <summary>
    /// Match day (docs/match-engine.md): the captain and set-piece takers you named, one row for
    /// your club (nation 0) and one for the country you manage (nation 1), a null leaving the job
    /// to whoever is best on the pitch; and how well each club you have run knows each shape, 0–1.
    /// </summary>
    public static IEnumerable<string> MatchDay()
    {
        yield return """
            CREATE TABLE IF NOT EXISTS career_set_pieces (nation INTEGER PRIMARY KEY, captain INTEGER, penalties INTEGER,
                                                          free_kicks INTEGER, corners INTEGER)
            """;
        yield return """
            CREATE TABLE IF NOT EXISTS career_drill (club_id INTEGER NOT NULL, formation TEXT NOT NULL, value REAL NOT NULL,
                                                     PRIMARY KEY (club_id, formation))
            """;
    }

    /// <summary>
    /// The clubs keeping you on a list, and the interviews for the jobs you have asked for (
    /// docs/manager-market.md): the job market without a reputation number reads what you have done,
    /// where you are known, and what you say to the people who decide.
    /// </summary>
    public static IEnumerable<string> Watching()
    {
        // a club with no job open that would want you if it had one: since when, what it has seen,
        // and whether you have let it know you would listen
        yield return """
            CREATE TABLE IF NOT EXISTS career_watch (club_id INTEGER PRIMARY KEY, since TEXT NOT NULL,
                                                     need TEXT, interest INTEGER NOT NULL DEFAULT 0)
            """;
        // whether you want clubs and countries to come to you with their jobs: one row, absent until
        // you first change it, which reads as looking for both
        yield return """
            CREATE TABLE IF NOT EXISTS career_looking (id INTEGER PRIMARY KEY CHECK (id = 1),
                                                       club INTEGER NOT NULL DEFAULT 1, nation INTEGER NOT NULL DEFAULT 1)
            """;
        // the questions of an application's interview, each with its answers as JSON
        // ([{"Text": "...", "Kind": "plan"}]) and the one you gave
        yield return """
            CREATE TABLE IF NOT EXISTS career_interview (offer_id INTEGER NOT NULL, n INTEGER NOT NULL,
                                                         who TEXT NOT NULL, question TEXT NOT NULL, answers TEXT NOT NULL,
                                                         answer INTEGER, PRIMARY KEY (offer_id, n))
            """;
        // a club you offered yourself to with no job open: when, when its board answers, and what it said
        // (outcome: 'no', 'list' — kept in mind, its manager on shorter notice — or 'move': it made room for you)
        yield return """
            CREATE TABLE IF NOT EXISTS career_pitch (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL, date TEXT NOT NULL,
                                                     answers_on TEXT NOT NULL, outcome TEXT, said TEXT)
            """;
    }

    /// <summary>
    /// Every move the board's confidence in you has made, and what moved it: a result against what
    /// a squad like yours should take, an answer to the board, an objective judged, a season's
    /// verdict. The Board screen reads its line and its list from here.
    /// </summary>
    public static IEnumerable<string> BoardMoves()
    {
        yield return """
            CREATE TABLE IF NOT EXISTS career_confidence (id INTEGER PRIMARY KEY, date TEXT NOT NULL,
                                                          club_id INTEGER NOT NULL, season INTEGER NOT NULL,
                                                          -- where it went to, and by how much (0 for the day a job begins)
                                                          value INTEGER NOT NULL, delta INTEGER NOT NULL,
                                                          what TEXT NOT NULL, why TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_confidence_club ON career_confidence (club_id, season)";
    }

    /// <summary>
    /// What a board is like, a season at a time (docs/board.md): six leanings, each 0 to 1, read
    /// from the club's facts on the day the season's objectives are written. Never shown; what the
    /// board asks for and how it answers you are made from it.
    /// </summary>
    public static IEnumerable<string> BoardCharacter()
    {
        yield return """
            CREATE TABLE IF NOT EXISTS career_board (club_id INTEGER NOT NULL, season INTEGER NOT NULL,
                                                     careful REAL NOT NULL, backed REAL NOT NULL, develops REAL NOT NULL,
                                                     hungry REAL NOT NULL, local REAL NOT NULL, patient REAL NOT NULL,
                                                     PRIMARY KEY (club_id, season))
            """;
        // the sitting at the start of a season: open from the day the board first asks until the
        // first league match, or until you close it (docs/board.md, part 2)
        yield return """
            CREATE TABLE IF NOT EXISTS career_meeting (club_id INTEGER NOT NULL, season INTEGER NOT NULL,
                                                       opened TEXT NOT NULL, closes TEXT NOT NULL, closed TEXT,
                                                       PRIMARY KEY (club_id, season))
            """;
        // what you said to each ask in it: accepted, argued (with the reason given) or traded, the
        // board's answer (yes, price, no), and the row that replaced the ask where it changed
        yield return """
            CREATE TABLE IF NOT EXISTS career_meeting_answer (objective_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                              season INTEGER NOT NULL, answer TEXT NOT NULL, reason TEXT,
                                                              verdict TEXT NOT NULL, said TEXT NOT NULL, date TEXT NOT NULL,
                                                              replaced_by INTEGER, amount INTEGER, target INTEGER)
            """;
        // what you asked the board for between meetings, and what it said (part 3): a 'waiting'
        // row is a yes that comes once you have sold what it asked you to
        yield return """
            CREATE TABLE IF NOT EXISTS career_board_ask (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL, season INTEGER NOT NULL,
                                                         date TEXT NOT NULL, kind TEXT NOT NULL, amount INTEGER NOT NULL,
                                                         answer TEXT NOT NULL, condition TEXT, sold_from INTEGER,
                                                         status TEXT NOT NULL, said TEXT NOT NULL)
            """;
        // what the board insists on through a season, lighter than an objective, and broken the day
        // it is broken (part 4)
        yield return """
            CREATE TABLE IF NOT EXISTS career_demand (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL, season INTEGER NOT NULL,
                                                      kind TEXT NOT NULL, target INTEGER, player_id INTEGER,
                                                      text TEXT NOT NULL, detail TEXT NOT NULL, set_on TEXT NOT NULL,
                                                      status TEXT NOT NULL DEFAULT 'open', closed_on TEXT, note TEXT)
            """;
        // the halfway review: a league ask the board would raise or lower, and whether it did
        yield return """
            CREATE TABLE IF NOT EXISTS career_review (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL, season INTEGER NOT NULL,
                                                      objective_id INTEGER NOT NULL, target INTEGER NOT NULL,
                                                      text TEXT NOT NULL, detail TEXT NOT NULL, date TEXT NOT NULL,
                                                      decides TEXT NOT NULL, status TEXT NOT NULL, said TEXT)
            """;
        // what a board has promised you and you it: asked for before you sign (part 5), or a better
        // place next season given for an easier one now (part 2). offer_id ties it to a job offer
        // until you take the job.
        yield return """
            CREATE TABLE IF NOT EXISTS career_board_promise (id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL,
                                                             offer_id INTEGER, season INTEGER, kind TEXT NOT NULL,
                                                             amount INTEGER NOT NULL DEFAULT 0, status TEXT NOT NULL,
                                                             set_on TEXT NOT NULL, closed_on TEXT, text TEXT NOT NULL, note TEXT)
            """;
        // your contract (docs/manager-contracts.md): one row per contract, tied to the spell it was
        // signed in; a renewal closes the old row and opens a new one. No wage for now. stance is the
        // board's position on renewing it (none, offer, wait, run), kept so you are told only when it
        // moves; offer_* is the deal on the table, counter_seasons the board's answer to a length of
        // yours, asked_on / ask_again your own ask for a new one (docs/manager-contracts.md, "Renewal").
        yield return """
            CREATE TABLE IF NOT EXISTS career_manager_contract (id INTEGER PRIMARY KEY, job_id INTEGER NOT NULL, club_id INTEGER NOT NULL,
                                                                signed TEXT NOT NULL, expires TEXT NOT NULL, seasons INTEGER NOT NULL,
                                                                relegation TEXT, ended TEXT, why TEXT,
                                                                stance TEXT NOT NULL DEFAULT 'none', stance_since TEXT,
                                                                offer_seasons INTEGER, offer_said TEXT, counter_seasons INTEGER,
                                                                reminded INTEGER NOT NULL DEFAULT 0, asked_on TEXT, ask_again TEXT, events TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_manager_contract_job ON career_manager_contract (job_id)";
        // each player's season figures as they stood on the 1st of the month, for the leagues beyond
        // yours that have a player of the month: the month is what they are now less this. Those
        // leagues keep no rating for most appearances (docs/match-detail.md), so the season totals
        // are the only way to read a month there (Engine.CareerGame.LeagueAwards)
        yield return """
            CREATE TABLE IF NOT EXISTS career_month_mark (player_id INTEGER NOT NULL, season INTEGER NOT NULL, club_id INTEGER NOT NULL,
                                                          apps INTEGER NOT NULL, goals INTEGER NOT NULL, assists INTEGER NOT NULL,
                                                          rating_sum REAL NOT NULL, rated INTEGER NOT NULL,
                                                          PRIMARY KEY (player_id, season, club_id))
            """;
        // a league's manager of the season: the winner (place 1) and the other two of the shortlist,
        // each with the case for him in words. manager_id is the world's manager; yours is 1 when it
        // was you. name is kept as it was, as a manager may retire long before his award is read
        yield return """
            CREATE TABLE IF NOT EXISTS career_manager_award (season INTEGER NOT NULL, competition_id INTEGER NOT NULL, award TEXT NOT NULL,
                                                             place INTEGER NOT NULL, club_id INTEGER NOT NULL, manager_id INTEGER,
                                                             yours INTEGER NOT NULL DEFAULT 0, name TEXT NOT NULL, score REAL NOT NULL,
                                                             expected INTEGER NOT NULL, finished INTEGER NOT NULL, why TEXT NOT NULL,
                                                             PRIMARY KEY (season, competition_id, award, club_id))
            """;
        // what a match of yours meant beyond its score (Engine.CareerGame.History, docs/history.md):
        // a run reached or ended, a debut, a first goal, a record broken. Written the evening it is
        // played, because the totals it is read from move on with every match after it.
        yield return """
            CREATE TABLE IF NOT EXISTS match_note (fixture_id INTEGER NOT NULL REFERENCES fixture(id) ON DELETE CASCADE,
                                                   club_id INTEGER NOT NULL, n INTEGER NOT NULL, kind TEXT NOT NULL,
                                                   text TEXT NOT NULL, good INTEGER NOT NULL, news INTEGER NOT NULL DEFAULT 0,
                                                   player_id INTEGER, PRIMARY KEY (fixture_id, club_id, n))
            """;
        // news and stories (docs/news-and-stories.md). A story the paper can print, written the day
        // it happened and already worded, because the facts it came from move on
        yield return """
            CREATE TABLE IF NOT EXISTS career_news_item (id INTEGER PRIMARY KEY, date TEXT NOT NULL, kind TEXT NOT NULL,
                                                         section TEXT NOT NULL, weight INTEGER NOT NULL, headline TEXT NOT NULL,
                                                         text TEXT, club_id INTEGER, other_club_id INTEGER, player_id INTEGER,
                                                         fixture_id INTEGER, yours INTEGER NOT NULL DEFAULT 0,
                                                         breaking INTEGER NOT NULL DEFAULT 0)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_news_item_date ON career_news_item (date)";
        // the paper: one a week, a midweek one when a cup night gave it something; kept across jobs
        yield return """
            CREATE TABLE IF NOT EXISTS career_edition (id INTEGER PRIMARY KEY, date TEXT NOT NULL, club_id INTEGER,
                                                       kind TEXT NOT NULL, covers TEXT NOT NULL, lead TEXT NOT NULL, items TEXT NOT NULL)
            """;
        // the week's biggest match in your country, picked on its Monday from what is at stake
        yield return """
            CREATE TABLE IF NOT EXISTS career_game_week (week TEXT PRIMARY KEY, fixture_id INTEGER NOT NULL, weight INTEGER NOT NULL,
                                                         stakes TEXT NOT NULL, beat TEXT, yours INTEGER NOT NULL DEFAULT 0)
            """;
        // a thread the paper retells while it lasts, and the season review keeps when it ends
        yield return """
            CREATE TABLE IF NOT EXISTS career_story (id INTEGER PRIMARY KEY, kind TEXT NOT NULL, season INTEGER NOT NULL,
                                                     competition_id INTEGER, club_id INTEGER, player_id INTEGER, other_club_id INTEGER,
                                                     fixture_id INTEGER, opened TEXT NOT NULL, closed TEXT, headline TEXT NOT NULL,
                                                     text TEXT, ending TEXT, good INTEGER NOT NULL DEFAULT 1,
                                                     yours INTEGER NOT NULL DEFAULT 0, last_told TEXT)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_story_open ON career_story (closed, kind)";
        // a rumour printed, so it is not printed twice and a saga can count them
        yield return """
            CREATE TABLE IF NOT EXISTS career_rumour (id INTEGER PRIMARY KEY, date TEXT NOT NULL, player_id INTEGER NOT NULL,
                                                      from_club_id INTEGER, to_club_id INTEGER NOT NULL, source TEXT NOT NULL,
                                                      yours INTEGER NOT NULL DEFAULT 0)
            """;
        yield return "CREATE INDEX IF NOT EXISTS career_rumour_player ON career_rumour (player_id, date)";
        // one of your men the papers will not leave alone: one inbox card, changed in place
        yield return """
            CREATE TABLE IF NOT EXISTS career_saga (player_id INTEGER PRIMARY KEY, club_id INTEGER NOT NULL, opened TEXT NOT NULL,
                                                    state TEXT NOT NULL, closed TEXT, ending TEXT, message_id INTEGER)
            """;
        // the manager's diary, written on the 1st from what the month held
        yield return """
            CREATE TABLE IF NOT EXISTS career_diary (month TEXT NOT NULL, club_id INTEGER NOT NULL, data TEXT NOT NULL,
                                                     PRIMARY KEY (month, club_id))
            """;
        // a man who has said in the spring that the season is his last
        yield return """
            CREATE TABLE IF NOT EXISTS career_retiring (player_id INTEGER PRIMARY KEY, club_id INTEGER, announced TEXT NOT NULL,
                                                        season INTEGER NOT NULL, send_off INTEGER NOT NULL DEFAULT 0)
            """;
        // the world's awards of the year: the Ballon d'Or, the keeper, the manager, with their shortlists
        yield return """
            CREATE TABLE IF NOT EXISTS career_world_award (season INTEGER NOT NULL, award TEXT NOT NULL, place INTEGER NOT NULL,
                                                           player_id INTEGER, manager_id INTEGER, name TEXT NOT NULL, club_id INTEGER,
                                                           score REAL NOT NULL, why TEXT, parts TEXT, yours INTEGER NOT NULL DEFAULT 0,
                                                           named TEXT NOT NULL, PRIMARY KEY (season, award, place))
            """;
        // a club and its reserve sides are one club (docs/b-team-plan.md). Your own lower sides:
        // whether you play their matches yourself or their coach does (no row: the coach)
        yield return """
            CREATE TABLE IF NOT EXISTS career_lower_side (club_id INTEGER PRIMARY KEY, you_play INTEGER NOT NULL DEFAULT 0)
            """;
        // a man of a lower side who played for a side above it: the day, the side, and how long, so
        // he sits out the lower side's match of the same round, and his first-team games can be counted
        yield return """
            CREATE TABLE IF NOT EXISTS career_family_played (player_id INTEGER NOT NULL, date TEXT NOT NULL, club_id INTEGER NOT NULL,
                                                             started INTEGER NOT NULL, minutes INTEGER NOT NULL,
                                                             PRIMARY KEY (player_id, date, club_id))
            """;
    }

    static string Column(FieldDef f)
    {
        var type = f.Kind is FieldKind.Text or FieldKind.Date ? "TEXT" : "INTEGER";
        var refs = f.Kind == FieldKind.Ref ? $" REFERENCES {Schemas.ByName(f.RefEntity!).Table}(id)" : "";
        return $"{f.Column} {type}{(f.Nullable ? "" : " NOT NULL")}{refs}";
    }
}
