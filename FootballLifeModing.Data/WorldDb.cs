using System.Globalization;
using Dapper;
using FootballLifeModing.Domain;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Data;

/// <summary>
/// The one database (docs/data-model.md): the imported world, every edit, and later the career.
/// One SQLite file in WAL mode; every change made through here is logged in edit_log.
/// </summary>
public sealed class WorldDb : IDisposable
{
    public const int SchemaVersion = 65;
    public string Path { get; }
    readonly SqliteConnection _conn;

    WorldDb(string path, SqliteConnection conn)
    {
        Path = path;
        _conn = conn;
    }

    public SqliteConnection Connection => _conn;

    /// <summary>Opens the database, creating it or bringing its schema up to date.</summary>
    public static WorldDb Open(string path)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        conn.Open();
        conn.Execute("PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA synchronous=NORMAL;");
        // Fold the write-ahead log back into the database and start again from an empty one. A
        // career that plays the whole world writes all season without ever closing the file, and
        // SQLite cannot reset a log while anything is still reading, so the log only grows: a save
        // played a few seasons had ninety megabytes of it, and every read then went looking through
        // all of it. Opening is the one moment nobody is reading, so it is where this belongs.
        conn.Execute("PRAGMA wal_checkpoint(TRUNCATE);");
        // 64MB of pages rather than the default 2MB. The database runs to hundreds of megabytes and
        // the screens read the same clubs, fixtures and players over and over.
        conn.Execute("PRAGMA cache_size=-65536;");
        var db = new WorldDb(path, conn);
        db.Migrate();
        return db;
    }

    /// <summary>
    /// Opens a database to read and nothing else, leaving its schema exactly as it is. It is how
    /// one database is read while another is the open one — the career app showing the world
    /// template on the new-career screen — and a read must never migrate a file somebody else
    /// owns and may still be using.
    /// </summary>
    public static WorldDb OpenToRead(string path)
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false,
        }.ToString());
        conn.Open();
        conn.Execute("PRAGMA cache_size=-65536;");
        return new WorldDb(path, conn);
    }

    public void Dispose()
    {
        foreach (var insert in _inserts.Values) insert.Dispose();
        _conn.Dispose();
    }

    // ---- schema ----

    void Migrate()
    {
        _conn.Execute("CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT)");
        var version = int.Parse(GetMeta("schema_version") ?? "0", CultureInfo.InvariantCulture);
        if (version > SchemaVersion)
            throw new InvalidOperationException($"{Path} was made by a newer version of the app (schema {version}); update the app to open it");
        if (version < 1)
        {
            // a new database gets today's tables at once
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Version1()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", SchemaVersion.ToString(CultureInfo.InvariantCulture), tx);
            SetMeta("created", DateTime.UtcNow.ToString("O"), tx);
            tx.Commit();
            return;
        }
        if (version < 2)
        {
            // 2: no FL26 ids on clubs and players; the game only ever sees two placeholder teams
            using var tx = _conn.BeginTransaction();
            foreach (var (table, column) in new[] { ("club", "in_game"), ("club", "game_team_id"), ("player", "game_player_id") })
                if (_conn.ExecuteScalar<long>($"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = @column", new { column }, tx) > 0)
                    _conn.Execute($"ALTER TABLE {table} DROP COLUMN {column}", transaction: tx);
            SetMeta("schema_version", "2", tx);
            tx.Commit();
        }
        if (version < 3)
        {
            // 3: players found on the web, with estimated ratings, and what was decided about them
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'ratings_estimated'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE player ADD COLUMN ratings_estimated INTEGER NOT NULL DEFAULT 0", transaction: tx);
            foreach (var sql in SchemaSql.Additions()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "3", tx);
            tx.Commit();
        }
        if (version < 4)
        {
            // 4: the career's tables
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "4", tx);
            tx.Commit();
        }
        if (version < 5)
        {
            // 5: contracts, player growth and other clubs' offers (the career's tables are all IF NOT EXISTS)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "5", tx);
            tx.Commit();
        }
        if (version < 6)
        {
            // 6: match detail (players, events), player state, awards and the game link's player map
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "6", tx);
            tx.Commit();
        }
        if (version < 4)
        {
            // 4: reserve sides know the team above them, so they never share its level
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('club') WHERE name = 'parent_club_id'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE club ADD COLUMN parent_club_id INTEGER REFERENCES club(id)", transaction: tx);
            _conn.Execute("CREATE INDEX IF NOT EXISTS club_parent ON club (parent_club_id)", transaction: tx);
            SetMeta("schema_version", "4", tx);
            tx.Commit();
        }
        if (version < 5)
        {
            // 5: contracts, player growth and other clubs' offers (the career's tables are all IF NOT EXISTS)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "5", tx);
            tx.Commit();
        }
        if (version < 6)
        {
            // 6: match detail (players, events), player state, awards and the game link's player map
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "6", tx);
            tx.Commit();
        }
        if (version < 7)
        {
            // 7: made-up players, filling clubs whose real squad couldn't be found
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'generated'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE player ADD COLUMN generated INTEGER NOT NULL DEFAULT 0", transaction: tx);
            SetMeta("schema_version", "7", tx);
            tx.Commit();
        }
        if (version < 8)
        {
            // 8: the manager's instructions, match statistics, and the match you are watching
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "8", tx);
            tx.Commit();
        }
        if (version < 9)
        {
            // 9: the rest of the world plays too, so clubs have a strength and fixtures are looked up by competition
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "9", tx);
            tx.Commit();
        }
        if (version < 10)
        {
            // 10: the world's knockout cups, drawn and played round by round
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "10", tx);
            tx.Commit();
        }
        if (version < 11)
        {
            // 11: what each season ended in, and the continental competitions it feeds
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "11", tx);
            tx.Commit();
        }
        if (version < 12)
        {
            // 12: leagues played in phases, where a fixture belongs to a group of the split
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('fixture') WHERE name = 'phase'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE fixture ADD COLUMN phase TEXT", transaction: tx);
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "12", tx);
            tx.Commit();
        }
        if (version < 13)
        {
            // 13: a fixture can belong to a cup or to a European competition instead of a league,
            // so your own cup ties are played like any other match. SQLite can't loosen a column
            // in place, so the table is built again and copied over.
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT \"notnull\" FROM pragma_table_info('fixture') WHERE name = 'competition_id'", transaction: tx) == 1)
            {
                _conn.Execute("""
                    CREATE TABLE fixture_new (id INTEGER PRIMARY KEY, season INTEGER NOT NULL, competition_id INTEGER,
                                              round INTEGER NOT NULL, date TEXT NOT NULL, home_club_id INTEGER NOT NULL,
                                              away_club_id INTEGER NOT NULL, home_goals INTEGER, away_goals INTEGER, played_by TEXT,
                                              phase TEXT, cup TEXT, cup_round TEXT, cup_tie_id INTEGER, leg INTEGER);
                    INSERT INTO fixture_new (id, season, competition_id, round, date, home_club_id, away_club_id, home_goals, away_goals, played_by, phase)
                        SELECT id, season, competition_id, round, date, home_club_id, away_club_id, home_goals, away_goals, played_by, phase FROM fixture;
                    DROP TABLE fixture;
                    ALTER TABLE fixture_new RENAME TO fixture;
                    """, transaction: tx);
                foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            }
            SetMeta("schema_version", "13", tx);
            tx.Commit();
        }
        if (version < 14)
        {
            // 14: a European night of your own is a fixture too, and knows the match it stands for
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('fixture') WHERE name = 'cont_match_id'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE fixture ADD COLUMN cont_match_id INTEGER", transaction: tx);
            SetMeta("schema_version", "14", tx);
            tx.Commit();
        }
        if (version < 15)
        {
            // 15: a knockout tie that is level is played out — extra time and a shoot-out — so the
            // ties and the matches keep what those added
            using var tx = _conn.BeginTransaction();
            foreach (var (table, column) in new[]
                     {
                         ("fixture", "pens_home"), ("fixture", "pens_away"),
                         ("career_cup_tie", "extra_home_goals"), ("career_cup_tie", "extra_away_goals"),
                         ("career_cup_tie", "pens_home"), ("career_cup_tie", "pens_away"),
                         ("career_cont_match", "extra_home_goals"), ("career_cont_match", "extra_away_goals"),
                         ("career_cont_match", "pens_home"), ("career_cont_match", "pens_away"),
                     })
                if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = @table",
                        new { table }, tx) > 0
                    && _conn.ExecuteScalar<long>($"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = @column",
                        new { column }, tx) == 0)
                    _conn.Execute($"ALTER TABLE {table} ADD COLUMN {column} INTEGER", transaction: tx);
            SetMeta("schema_version", "15", tx);
            tx.Commit();
        }
        if (version < 16)
        {
            // 16: a club row can be a national team, and a country's squad is picked per window
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('club') WHERE name = 'kind'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE club ADD COLUMN kind INTEGER NOT NULL DEFAULT 0", transaction: tx);
            _conn.Execute("CREATE INDEX IF NOT EXISTS club_kind ON club (kind)", transaction: tx);
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "16", tx);
            tx.Commit();
        }
        if (version < 17)
        {
            // 17: the countries' ratings and the internationals they play
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "17", tx);
            tx.Commit();
        }
        if (version < 18)
        {
            // 18: caps — what a player did for his country
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "18", tx);
            tx.Commit();
        }
        if (version < 19)
        {
            // 19: each competition's own season, which starts and ends on its own country's dates
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "19", tx);
            tx.Commit();
        }
        if (version < 20)
        {
            // 20: the country whose season is over, and whose clubs have changed division for it,
            // and the summary your league wrote when it settled
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_season') WHERE name = 'summary'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career_season ADD COLUMN summary TEXT", transaction: tx);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_season') WHERE name = 'closed_on'", transaction: tx) == 0)
            {
                _conn.Execute("ALTER TABLE career_season ADD COLUMN closed_on TEXT", transaction: tx);
                // every season already recorded was recorded at its end, so it is closed
                _conn.Execute("UPDATE career_season SET closed_on = (season + 1) || '-06-30' WHERE closed_on IS NULL", transaction: tx);
            }
            SetMeta("schema_version", "20", tx);
            tx.Commit();
        }
        if (version < 21)
        {
            // 21: the manager market — the jobs of the world that are open, the ones you have
            // asked for or been offered, and the spells you have had
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            // a career with no club is one between jobs; until now there was no such thing, so
            // every career already running is in the job it started in
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career') WHERE name = 'unemployed_since'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career ADD COLUMN unemployed_since TEXT", transaction: tx);
            // and that job began the day the career did
            _conn.Execute("""
                INSERT INTO career_job (club_id, competition_id, started, ended, why)
                SELECT club_id, competition_id, started_at, NULL, 'appointed' FROM career
                WHERE NOT EXISTS (SELECT 1 FROM career_job)
                """, transaction: tx);
            SetMeta("schema_version", "21", tx);
            tx.Commit();
        }
        if (version < 22)
        {
            // 22: a manager can hold a country as well as a club. A country plays in no league,
            // so the market's tables had to let go of the competition they insisted on.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career') WHERE name = 'nation_club_id'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career ADD COLUMN nation_club_id INTEGER REFERENCES club(id)", transaction: tx);
            foreach (var table in new[] { "career_vacancy", "career_job_offer", "career_job" })
                if (_conn.ExecuteScalar<long>($"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = 'kind'", transaction: tx) == 0
                    && table != "career_job_offer")
                    _conn.Execute($"ALTER TABLE {table} ADD COLUMN kind TEXT NOT NULL DEFAULT 'club'", transaction: tx);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_job_offer') WHERE name = 'job'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career_job_offer ADD COLUMN job TEXT NOT NULL DEFAULT 'club'", transaction: tx);
            // a database made by the first build of the market has competition_id NOT NULL on
            // those three, and SQLite cannot loosen a column in place: the table is built again
            // and copied over, the way the fixture table was at schema 13
            foreach (var table in new[] { "career_vacancy", "career_job_offer", "career_job" })
            {
                if (_conn.ExecuteScalar<long>(
                        $"SELECT coalesce(max(\"notnull\"), 0) FROM pragma_table_info('{table}') WHERE name = 'competition_id'",
                        transaction: tx) == 0) continue;
                var columns = string.Join(", ", _conn.Query<string>($"SELECT name FROM pragma_table_info('{table}')", transaction: tx));
                _conn.Execute($"ALTER TABLE {table} RENAME TO {table}_old", transaction: tx);
                foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
                _conn.Execute($"INSERT INTO {table} ({columns}) SELECT {columns} FROM {table}_old; DROP TABLE {table}_old;", transaction: tx);
            }
            SetMeta("schema_version", "22", tx);
            tx.Commit();
        }
        if (version < 23)
        {
            // 23: clubs earn money from football and pay for themselves (docs/economy.md).
            // career_club keeps what a club earns and what it costs to run; career_club_finance
            // keeps the season just gone.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            foreach (var column in SchemaSql.ClubMoneyColumns)
                if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_club') WHERE name = @column",
                        new { column }, tx) == 0)
                    _conn.Execute($"ALTER TABLE career_club ADD COLUMN {column} INTEGER NOT NULL DEFAULT 0", transaction: tx);
            SetMeta("schema_version", "23", tx);
            tx.Commit();
        }
        if (version < 24)
        {
            // 24: loans (docs/loans.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "24", tx);
            tx.Commit();
        }
        if (version < 25)
        {
            // 25: training and staff (docs/training-and-staff.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "25", tx);
            tx.Commit();
        }
        if (version < 26)
        {
            // 26: how much a message matters, which is what the calendar stops for
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('message') WHERE name = 'importance'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE message ADD COLUMN importance TEXT NOT NULL DEFAULT 'normal'", transaction: tx);
            // the screen asks for unseen warnings after everything that moves time on
            _conn.Execute("CREATE INDEX IF NOT EXISTS message_importance ON message (importance, read)", transaction: tx);
            SetMeta("schema_version", "26", tx);
            tx.Commit();
        }
        if (version < 27)
        {
            // 27: what the board asked of you this season, kept instead of worked out again
            // every time a screen asks (docs/objectives.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "27", tx);
            tx.Commit();
        }
        if (version < 28)
        {
            // 28: the ledger behind your reputation, and a new scale for how big a job is. The
            // old one ranked every club of the world by strength, which squeezed every league
            // worth managing into the top three points of it (docs/reputation.md). Vacancies
            // carry the old numbers and are thrown away rather than converted: they are a month
            // of the world's news and the world opens more every first of the month.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            _conn.Execute("DELETE FROM career_vacancy", transaction: tx);
            // a "win it" objective asked for the last round, which a club that LOSES the final
            // has also reached, so the trophy and the runner-up read the same. Winning is now one
            // past it (CareerGame.Objectives); the asks already written are moved with it.
            _conn.Execute("""
                UPDATE career_objective SET target = target + 1
                WHERE kind <> 'league' AND outcome IS NULL AND text LIKE 'Win the %'
                """, transaction: tx);
            SetMeta("schema_version", "28", tx);
            tx.Commit();
        }
        if (version < 29)
        {
            // 29: the costs a club carries whatever its wage bill is, charged weekly beside the
            // wages. They were rolled into a share of the wage bill, which got the big clubs and
            // the small ones wrong in opposite directions (docs/economy.md). The column is filled
            // by the next season's plan; until then it is zero, which is what it was worth before.
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>(
                    "SELECT count(*) FROM pragma_table_info('career_club') WHERE name = 'operating_cost'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career_club ADD COLUMN operating_cost INTEGER NOT NULL DEFAULT 0", transaction: tx);
            SetMeta("schema_version", "29", tx);
            tx.Commit();
        }
        if (version < 30)
        {
            // 30: who pays to have their name on a club (docs/sponsorship.md). The deals are
            // signed by the next season's plan, and until then a club's commercial income is the
            // number it already had, so nothing is lost in between.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "30", tx);
            tx.Commit();
        }
        if (version < 31)
        {
            // 31: what a sponsorship deal is worth in another division (docs/sponsorship.md).
            // A deal signed before this pays the same whatever happens, which is what it did.
            using var tx = _conn.BeginTransaction();
            foreach (var (table, column) in new[]
                     {
                         ("career_sponsor", "down_pc"), ("career_sponsor", "up_pc"), ("career_sponsor", "signed_tier"),
                         ("career_sponsor_offer", "down_pc"), ("career_sponsor_offer", "up_pc"),
                     })
                if (_conn.ExecuteScalar<long>(
                        $"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = @column", new { column }, tx) == 0)
                    _conn.Execute($"ALTER TABLE {table} ADD COLUMN {column} INTEGER NOT NULL DEFAULT " +
                                  (column == "signed_tier" ? "1" : "100"), transaction: tx);
            SetMeta("schema_version", "31", tx);
            tx.Commit();
        }
        if (version < 32)
        {
            // 32: what a player feels about being here (docs/dressing-room.md). The default is the
            // settled point, which changes nothing on the pitch, so every player of a career
            // already running carries on exactly as he was until something happens to him.
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player_state') WHERE name = 'morale'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE player_state ADD COLUMN morale REAL NOT NULL DEFAULT 65", transaction: tx);
            SetMeta("schema_version", "32", tx);
            tx.Commit();
        }
        if (version < 33)
        {
            // 33: the summer review — what a season's league finish does to a sponsorship deal,
            // which is a different question from which division the club is in
            // (docs/sponsorship.md). A deal signed before this has no review, which is what it had.
            using var tx = _conn.BeginTransaction();
            foreach (var table in new[] { "career_sponsor", "career_sponsor_offer" })
            foreach (var column in new[] { "review_pc", "review_both", "review_place", "review_clubs" })
                if (_conn.ExecuteScalar<long>(
                        $"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = @column", new { column }, tx) == 0)
                    _conn.Execute($"ALTER TABLE {table} ADD COLUMN {column} INTEGER NOT NULL DEFAULT 0", transaction: tx);
            SetMeta("schema_version", "33", tx);
            tx.Commit();
        }
        if (version < 34)
        {
            // 34: a player who has asked to leave, and what you promised to keep him
            // (docs/dressing-room.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "34", tx);
            tx.Commit();
        }
        if (version < 35)
        {
            // 35: what you said to them before a match (docs/dressing-room.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "35", tx);
            tx.Commit();
        }
        if (version < 36)
        {
            // 36: the players you have put up for sale, and what you want for them
            // (docs/selling.md). A career already running simply has nobody listed.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "36", tx);
            tx.Commit();
        }
        if (version < 37)
        {
            // 37: clubs asking YOU for one of your players on loan, and the players you have said
            // can go (docs/loans.md). A career already running simply has neither.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "37", tx);
            tx.Commit();
        }
        if (version < 38)
        {
            // 38: negotiations in progress — a fee, a wage or a share of wages that is being
            // argued over rather than named once and held (docs/negotiation.md). A career already
            // running simply has nothing on the table.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "38", tx);
            tx.Commit();
        }
        if (version < 39)
        {
            // 39: a closing window and a rival buyer (docs/negotiation.md). The stance is worked
            // out again on every answer now, so a talk kept open across a deadline meets the club
            // as it is today rather than as it was when you first rang.
            using var tx = _conn.BeginTransaction();
            foreach (var (column, type) in new[]
                     { ("keen", "INTEGER"), ("roll", "INTEGER"), ("rival_club_id", "INTEGER") })
                if (_conn.ExecuteScalar<long>(
                        "SELECT count(*) FROM pragma_table_info('career_bargain') WHERE name = @column",
                        new { column }, tx) == 0)
                    _conn.Execute($"ALTER TABLE career_bargain ADD COLUMN {column} {type}", transaction: tx);
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "39", tx);
            tx.Commit();
        }
        if (version < 40)
        {
            // 40: scouting (docs/scouting.md). A career already running knows what it always knew
            // — nothing is written down for a player nobody has been sent to watch.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "40", tx);
            tx.Commit();
        }
        if (version < 41)
        {
            // 41: the rest of a player's match, for your own club (docs/match-detail.md). A career
            // already running simply has none of it until its next match is played.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "41", tx);
            tx.Commit();
        }
        if (version < 42)
        {
            // 42: player_match holds one row per player per match for the whole world — 800,000 of
            // them half a season in — and was paying for a rowid it never used plus a second copy
            // of (fixture, player) to find rows by. Rebuilding it WITHOUT ROWID takes a third off
            // the largest table in the file and loses nothing (docs/match-detail.md).
            var rebuilt = false;
            using (var tx = _conn.BeginTransaction())
            {
            var already = _conn.ExecuteScalar<string?>(
                "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = 'player_match'", transaction: tx);
            if (already != null && !already.Contains("WITHOUT ROWID", StringComparison.OrdinalIgnoreCase))
            {
                _conn.Execute("DROP TABLE IF EXISTS player_match_rebuilt", transaction: tx);
                _conn.Execute("""
                    CREATE TABLE player_match_rebuilt (fixture_id INTEGER NOT NULL REFERENCES fixture(id) ON DELETE CASCADE,
                                                       player_id INTEGER NOT NULL, club_id INTEGER NOT NULL, position INTEGER NOT NULL,
                                                       started INTEGER NOT NULL, minute_on INTEGER NOT NULL, minute_off INTEGER NOT NULL,
                                                       goals INTEGER NOT NULL, assists INTEGER NOT NULL, yellow INTEGER NOT NULL,
                                                       red INTEGER NOT NULL, injured INTEGER NOT NULL, rating REAL,
                                                       PRIMARY KEY (fixture_id, player_id)) WITHOUT ROWID
                    """, transaction: tx);
                _conn.Execute("""
                    INSERT INTO player_match_rebuilt SELECT fixture_id, player_id, club_id, position, started, minute_on,
                        minute_off, goals, assists, yellow, red, injured, rating FROM player_match
                    """, transaction: tx);
                _conn.Execute("DROP TABLE player_match", transaction: tx);
                _conn.Execute("ALTER TABLE player_match_rebuilt RENAME TO player_match", transaction: tx);
                _conn.Execute("CREATE INDEX IF NOT EXISTS player_match_player ON player_match (player_id)", transaction: tx);
                rebuilt = true;
            }
            SetMeta("schema_version", "42", tx);
            tx.Commit();
            }
            // the rebuild leaves the old table's pages free INSIDE the file, so the save does not
            // shrink until they are given back. Four seconds, once, and a 232 MB save becomes 213.
            if (rebuilt) _conn.Execute("VACUUM");
        }
        if (version < 43)
        {
            // 43: the world keeps only what happened (docs/match-detail.md). Seventy per cent of
            // player_match recorded no goal, no assist, no card and no injury — a substitute's
            // quiet afternoon in a league nobody here will ever look at. Your own club and the
            // whole of your own division keep every appearance, because those are the numbers you
            // actually read; everywhere else only the ones that say something survive.
            var trimmed = false;
            using (var tx = _conn.BeginTransaction())
            {
                var career = _conn.ExecuteScalar<long?>("SELECT club_id FROM career WHERE id = 1", transaction: tx);
                if (career != null)
                    trimmed = _conn.Execute("""
                        DELETE FROM player_match
                        WHERE goals = 0 AND assists = 0 AND yellow = 0 AND red = 0 AND injured = 0
                          AND club_id NOT IN (
                              SELECT id FROM club WHERE id = @career
                                 OR (competition_id IS NOT NULL
                                     AND competition_id = (SELECT competition_id FROM club WHERE id = @career)))
                        """, new { career }, tx) > 0;
                SetMeta("schema_version", "43", tx);
                tx.Commit();
            }
            if (trimmed) _conn.Execute("VACUUM");
        }
        if (version < 44)
        {
            // 44: the fans (docs/fans.md). A career already running starts at the settled point,
            // which is the crowd the economy has been assuming all along, so nothing it has taken
            // at the gate so far changes.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "44", tx);
            tx.Commit();
        }
        if (version < 45)
        {
            // 45: where a club plays (docs/fans.md). Nothing in the source data carries a city and
            // no amount of reading club names gets one right, so it starts empty and is filled in
            // like any other field. A derby falls back to the invented pairing until it is.
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('club') WHERE name = 'city'",
                    transaction: tx) == 0)
                _conn.Execute("ALTER TABLE club ADD COLUMN city TEXT", transaction: tx);
            SetMeta("schema_version", "45", tx);
            tx.Commit();
        }
        if (version < 46)
        {
            // 46: the press (docs/press.md). A career already running is simply asked nothing
            // until the week gives a reporter something to ask about.
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "46", tx);
            tx.Commit();
        }
        if (version < 47)
        {
            // 47: the towns that are legible in the clubs' own names (Domain.Places, docs/fans.md).
            // Only the ones a person checked, so most clubs stay empty and keep the invented derby;
            // a city already filled in by hand is left exactly as it is.
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'club'",
                    transaction: tx) > 0)
                FillCities(tx);
            SetMeta("schema_version", "47", tx);
            tx.Commit();
        }
        if (version < 48)
        {
            // 48: the academy is its own squad (docs/youth-and-potential.md). Until now a club's
            // youth were in the same list as its first team, because the source data has no column
            // that says which is which, and every club in the world looked twice the size it is.
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'youth'",
                    transaction: tx) == 0)
                _conn.Execute("ALTER TABLE player ADD COLUMN youth INTEGER NOT NULL DEFAULT 0", transaction: tx);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'club'",
                    transaction: tx) > 0)
                SplitAcademies(tx);
            SetMeta("schema_version", "48", tx);
            tx.Commit();
        }
        if (version < 49)
        {
            // 49: the academy was taken to 22 and should never have gone past 20. A man of
            // twenty-two who is not in the eighteen is a squad player out of form, and 48 put
            // sixteen thousand of them in the youth team. The split is worked out again from
            // scratch, which is safe because it is derived and not decided by anybody yet.
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'youth'",
                    transaction: tx) > 0)
            {
                _conn.Execute("UPDATE player SET youth = 0 WHERE youth <> 0", transaction: tx);
                SplitAcademies(tx);
            }
            SetMeta("schema_version", "49", tx);
            tx.Commit();
        }
        if (version < 50)
        {
            // 50: age and place in the queue are not enough on their own. At a club deep enough
            // that a first-team starter of nineteen ranks twenty-second by ability — Barcelona's
            // Cubarsí, Arsenal's Lewis-Skelly — 49 called him a youth-team player. A boy must now
            // also be more than three levels adrift of the eighteenth man (SplitAcademies).
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'youth'",
                    transaction: tx) > 0)
            {
                _conn.Execute("UPDATE player SET youth = 0 WHERE youth <> 0", transaction: tx);
                SplitAcademies(tx);
            }
            SetMeta("schema_version", "50", tx);
            tx.Commit();
        }
        if (version < 51)
        {
            // 51: every player is back in his club's one squad. Deriving the academy from age and
            // ability was always an inference — FL26 ships one list per club and no column saying
            // who is a youth-team player, so the split was reconstructed rather than read, and a
            // reconstruction that cannot be checked against anything is not worth the men it puts
            // in the wrong squad. The flag stays on the row and the career still knows what to do
            // with it; nothing sets it now but a person (docs/youth-and-potential.md).
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('player') WHERE name = 'youth'",
                    transaction: tx) > 0)
                _conn.Execute("UPDATE player SET youth = 0 WHERE youth <> 0", transaction: tx);
            SetMeta("schema_version", "51", tx);
            tx.Commit();
        }
        if (version < 52)
        {
            // 52: the shape another club's manager has changed to (docs/managers.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "52", tx);
            tx.Commit();
        }
        if (version < 53)
        {
            // 53: the manager each other club has, chosen to suit its squad (docs/managers.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "53", tx);
            tx.Commit();
        }
        if (version < 54)
        {
            // 54: how good a player was on the day he moved, so a club that sold him can tell whether
            // he has become a better player since (CareerGame.WorldMarket, buying a man back)
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'transfer'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('transfer') WHERE name = 'level'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE transfer ADD COLUMN level INTEGER", transaction: tx);
            SetMeta("schema_version", "54", tx);
            tx.Commit();
        }
        if (version < 55)
        {
            // 55: a club's talks with a player about a new contract (docs/contracts.md, part 2)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "55", tx);
            tx.Commit();
        }
        if (version < 56)
        {
            // 56: the players every other club has put up for sale (docs/contracts.md, part 3)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "56", tx);
            tx.Commit();
        }
        if (version < 57)
        {
            // 57: a player at another club who has asked to leave (docs/contracts.md, part 5)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "57", tx);
            tx.Commit();
        }
        if (version < 58)
        {
            // 58: which club took each continental place of a country (docs/continental-places.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "58", tx);
            tx.Commit();
        }
        if (version < 59)
        {
            // 59: what a message is about, as figures the inbox draws a card from, beside the text
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('message') WHERE name = 'data'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE message ADD COLUMN data TEXT", transaction: tx);
            SetMeta("schema_version", "59", tx);
            tx.Commit();
        }
        if (version < 60)
        {
            // 60: what the press, the board and your players asked you, and what you said (docs/conversations.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "60", tx);
            tx.Commit();
        }
        if (version < 61)
        {
            // 61: your club's money week by week (docs/economy.md)
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            SetMeta("schema_version", "61", tx);
            tx.Commit();
        }
        if (version < 62)
        {
            // 62: every player's season club by club (player_season), started from what the matches
            // already kept say. That is every goal, assist and card in the world, but appearances,
            // minutes and ratings only for your own league: the rest were never written down
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            _conn.Execute("""
                INSERT OR REPLACE INTO player_season (player_id, season, club_id, apps, starts, minutes, goals, assists, yellow, red, rating_sum, rated)
                SELECT m.player_id, f.season, m.club_id, count(*), sum(m.started), sum(m.minute_off - m.minute_on), sum(m.goals), sum(m.assists),
                       sum(m.yellow), sum(m.red), coalesce(sum(m.rating), 0), count(m.rating)
                FROM player_match m JOIN fixture f ON f.id = m.fixture_id
                GROUP BY m.player_id, f.season, m.club_id
                """, transaction: tx, commandTimeout: 600);
            SetMeta("schema_version", "62", tx);
            tx.Commit();
        }
        if (version < 63)
        {
            // 63: a friendly of the country you manage is a fixture too, played on match day like
            // its qualifiers, and knows the international it stands for
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('fixture') WHERE name = 'international_id'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE fixture ADD COLUMN international_id INTEGER", transaction: tx);
            SetMeta("schema_version", "63", tx);
            tx.Commit();
        }
        if (version < 64)
        {
            // 64: a season has a row for every club you managed in it, the ones you left during it too
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_season'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_season') WHERE name = 'left_on'", transaction: tx) == 0)
            {
                _conn.Execute("DROP TABLE IF EXISTS career_season_new", transaction: tx);
                _conn.Execute(SchemaSql.SeasonTable("career_season_new"), transaction: tx);
                _conn.Execute("""
                    INSERT INTO career_season_new (season, club_id, competition_id, position, points, board_confidence, summary, closed_on)
                    SELECT season, club_id, competition_id, position, points, board_confidence, summary, closed_on FROM career_season
                    """, transaction: tx);
                _conn.Execute("DROP TABLE career_season", transaction: tx);
                _conn.Execute("ALTER TABLE career_season_new RENAME TO career_season", transaction: tx);
            }
            SetMeta("schema_version", "64", tx);
            tx.Commit();
        }
        if (version < 65)
        {
            // 65: two lines of work each took 63 (the country's friendlies as fixtures, and the club's
            // kit folder), so a world stamped 63/64 by either may lack the other's change: make sure of all of them
            using var tx = _conn.BeginTransaction();
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('club') WHERE name = 'kit_folder'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE club ADD COLUMN kit_folder TEXT", transaction: tx);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'fixture'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('fixture') WHERE name = 'international_id'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE fixture ADD COLUMN international_id INTEGER", transaction: tx);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_season'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_season') WHERE name = 'left_on'", transaction: tx) == 0)
            {
                _conn.Execute("DROP TABLE IF EXISTS career_season_new", transaction: tx);
                _conn.Execute(SchemaSql.SeasonTable("career_season_new"), transaction: tx);
                _conn.Execute("""
                    INSERT INTO career_season_new (season, club_id, competition_id, position, points, board_confidence, summary, closed_on)
                    SELECT season, club_id, competition_id, position, points, board_confidence, summary, closed_on FROM career_season
                    """, transaction: tx);
                _conn.Execute("DROP TABLE career_season", transaction: tx);
                _conn.Execute("ALTER TABLE career_season_new RENAME TO career_season", transaction: tx);
            }
            SetMeta("schema_version", "65", tx);
            tx.Commit();
        }
        {
            // the career's own tables are all "if not exists", so every open makes sure they are
            // there: a save stamped with a version by a build that did not yet have one of them
            // (made while that version was being written) gets it now instead of failing on it
            using var tx = _conn.BeginTransaction();
            foreach (var sql in SchemaSql.Career()) _conn.Execute(sql, transaction: tx);
            // a job's need (CareerGame.ClubNeed): added here rather than under a version of its own,
            // so it cannot collide with a version another line of work takes. An open job without one
            // is read the first time the market looks at it.
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_vacancy'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_vacancy') WHERE name = 'need'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career_vacancy ADD COLUMN need TEXT", transaction: tx);
            // an objective's weight (docs/board.md), likewise without a version: a row written before
            // weights leaves it null and reads as what it was worth then
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_objective'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_objective') WHERE name = 'weight'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career_objective ADD COLUMN weight TEXT", transaction: tx);
            // the weeks' money by source (CareerGame.FinanceOutlook), likewise without a version:
            // a week written before these were kept leaves them null and is read as totals only
            foreach (var column in new[] { "in_gate", "in_tv", "in_commercial", "in_prize", "in_transfers", "out_wages", "out_running", "out_transfers" })
                if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_finance_week'", transaction: tx) > 0
                    && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_finance_week') WHERE name = @column", new { column }, tx) == 0)
                    _conn.Execute($"ALTER TABLE career_finance_week ADD COLUMN {column} INTEGER", transaction: tx);
            // the league an award belongs to (docs/news-and-stories-plan.md, item 10), likewise without
            // a version. An award from before was always your league's in its season: the one
            // career_season has you in then
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_award'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_award') WHERE name = 'competition_id'", transaction: tx) == 0)
            {
                _conn.Execute("ALTER TABLE career_award ADD COLUMN competition_id INTEGER", transaction: tx);
                if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_season'", transaction: tx) > 0)
                    _conn.Execute("""
                        UPDATE career_award SET competition_id = (SELECT s.competition_id FROM career_season s
                                                                  WHERE s.season = career_award.season ORDER BY s.rowid DESC LIMIT 1)
                        """, transaction: tx);
            }
            // what an answer claimed, so the paper can quote it back when the facts turn, and a promise
            // stood by in public (docs/news-and-stories.md), likewise without a version
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_conversation'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_conversation') WHERE name = 'claim'", transaction: tx) == 0)
            {
                _conn.Execute("ALTER TABLE career_conversation ADD COLUMN claim TEXT", transaction: tx);
                _conn.Execute("ALTER TABLE career_conversation ADD COLUMN pledge_id INTEGER", transaction: tx);
                _conn.Execute("ALTER TABLE career_conversation ADD COLUMN quoted TEXT", transaction: tx);
            }
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_pledge'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_pledge') WHERE name = 'stakes'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career_pledge ADD COLUMN stakes REAL NOT NULL DEFAULT 1", transaction: tx);
            // which rules made a summer's invitations (CareerGame.FriendlyRules), likewise without a
            // version: a set from before is 0, and asked again if it is still waiting on you
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_friendlies'", transaction: tx) > 0
                && _conn.ExecuteScalar<long>("SELECT count(*) FROM pragma_table_info('career_friendlies') WHERE name = 'rules'", transaction: tx) == 0)
                _conn.Execute("ALTER TABLE career_friendlies ADD COLUMN rules INTEGER NOT NULL DEFAULT 0", transaction: tx);
            // a contract's terms agreed before you sign (docs/manager-contracts.md), and when a world
            // manager's contract runs out, likewise without a version
            foreach (var (table, column, type) in new[]
                     {
                         ("career_job_offer", "contract_seasons", "INTEGER"), ("career_job_offer", "contract_said", "TEXT"),
                         ("career_job_offer", "relegation", "TEXT"), ("career_manager", "contract_ends", "TEXT"),
                         ("career_manager_contract", "events", "TEXT"),
                         // where a club was expected to finish (docs/manager-standing.md)
                         ("career_league_final", "expected", "INTEGER"),
                         ("career_job", "contract_ends", "TEXT"),
                         // a loan's option to buy, taken or not, and the wage agreed with it (docs/loans.md)
                         ("loan", "option_taken", "INTEGER"), ("loan", "option_wage", "INTEGER"),
                         // a loan's fee, paid by the borrower on the day (docs/world-market-plan.md, item 3)
                         ("loan", "fee", "INTEGER"), ("loan_past", "fee", "INTEGER"),
                         // the transfer budget a club had the day the window opened, which is what
                         // its spending is judged against (docs/world-market-plan.md, item 6)
                         ("career_club", "window_budget", "INTEGER"),
                     })
                if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = @table", new { table }, tx) > 0
                    && _conn.ExecuteScalar<long>($"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = @column", new { column }, tx) == 0)
                    _conn.Execute($"ALTER TABLE {table} ADD COLUMN {column} {type}", transaction: tx);
            // a continental score is the whole match, extra time in it (docs/match-engine.md), once
            // per save and without a version, like the two above
            if (_conn.ExecuteScalar<string?>("SELECT value FROM meta WHERE key = 'cont_extra_in_score'", transaction: tx) == null)
            {
                PutContinentalExtraTimeInTheScore(tx);
                SetMeta("cont_extra_in_score", "1", tx);
            }
            tx.Commit();
        }
    }

    /// <summary>
    /// Saves from before continental scores had one convention: a tie still level after its last
    /// leg's ninety minutes, and played out afterwards, had its extra time written beside that leg's
    /// score rather than into it. Such a leg is the last of its tie, has extra time, and is either
    /// decided by extra time on a level aggregate (impossible had the goals been in the score) or
    /// has more extra-time goals for a side than that side's whole score. A leg whose extra time
    /// was level and then went to penalties cannot be told apart from one whose ninety minutes were
    /// goalless, and is left as it is: either way it reads as a draw.
    /// </summary>
    void PutContinentalExtraTimeInTheScore(SqliteTransaction tx)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'career_cont_match'", transaction: tx) == 0)
            return;
        var legs = _conn.Query<(long Id, long Edition, string Competition, string Stage, long Tie, long Leg, long Home, long Away,
                                long Hg, long Ag, long Eh, long Ea, string? Decided)>("""
            SELECT id, edition, competition, stage, tie, leg, home_club_id, away_club_id, home_goals, away_goals,
                   coalesce(extra_home_goals, 0), coalesce(extra_away_goals, 0), decided_by
            FROM career_cont_match
            WHERE home_goals IS NOT NULL AND winner_club_id IS NOT NULL
              AND (edition, competition, stage, tie) IN (SELECT edition, competition, stage, tie FROM career_cont_match
                                                         WHERE winner_club_id IS NOT NULL
                                                           AND coalesce(extra_home_goals, 0) + coalesce(extra_away_goals, 0) > 0)
            """, transaction: tx).ToList();
        foreach (var tie in legs.GroupBy(l => (l.Edition, l.Competition, l.Stage, l.Tie)))
        {
            var first = tie.OrderBy(l => l.Leg).First();
            var last = tie.OrderByDescending(l => l.Leg).First();
            if (last.Eh + last.Ea == 0) continue;
            var forHome = tie.Sum(l => l.Home == first.Home ? l.Hg : l.Ag);
            var forAway = tie.Sum(l => l.Home == first.Home ? l.Ag : l.Hg);
            var beside = (last.Decided == "extra time" && forHome == forAway && last.Eh != last.Ea)
                         || last.Eh > last.Hg || last.Ea > last.Ag;
            if (!beside) continue;
            _conn.Execute("UPDATE career_cont_match SET home_goals = home_goals + @Eh, away_goals = away_goals + @Ea WHERE id = @Id",
                new { last.Id, last.Eh, last.Ea }, tx);
        }
    }

    /// <summary>
    /// Reads a town off every club name that has one. Run on the clubs with no city, so it never
    /// overwrites one somebody typed, and safe to run again after the list of towns grows.
    /// </summary>
    /// <returns>How many clubs it put somewhere.</returns>
    public int FillCities(SqliteTransaction? tx = null)
    {
        var clubs = _conn.Rows<(long Id, string Name, string? Nation)>("""
            SELECT c.id AS Id, c.name AS Name, n.name AS Nation
            FROM club c LEFT JOIN nation n ON n.id = c.nation_id
            WHERE c.city IS NULL
            """, transaction: tx);
        var found = 0;
        foreach (var (id, name, nation) in clubs)
        {
            if (Places.In(nation, name) is not { } town) continue;
            _conn.Execute("UPDATE club SET city = @town WHERE id = @id", new { id, town }, tx);
            found++;
        }
        return found;
    }

    public string? GetMeta(string key) => _conn.ExecuteScalar<string?>("SELECT value FROM meta WHERE key = @key", new { key });

    public void SetMeta(string key, string? value, SqliteTransaction? tx = null) =>
        _conn.Execute("INSERT INTO meta (key, value) VALUES (@key, @value) ON CONFLICT(key) DO UPDATE SET value = excluded.value", new { key, value }, tx);

    // ---- lists ----

    public Counts Counts() => _conn.QuerySingle<Counts>("""
        SELECT (SELECT count(*) FROM nation) AS Nations, (SELECT count(*) FROM competition) AS Competitions,
               (SELECT count(*) FROM club WHERE kind = 0) AS Clubs, (SELECT count(*) FROM player) AS Players,
               (SELECT count(*) FROM player WHERE club_id IS NULL) AS FreeAgents,
               (SELECT count(*) FROM edit_log WHERE origin <> 'import') AS Edits
        """);

    public List<NationItem> Nations(string? text = null) => _conn.Rows<NationItem>("""
        SELECT n.id AS Id, n.game_id AS GameId, n.name AS Name, n.code AS Code, n.confederation AS Confederation,
               (SELECT count(*) FROM club c WHERE c.nation_id = n.id AND c.kind = 0) AS Clubs,
               (SELECT count(*) FROM player p WHERE p.nation_id = n.id) AS Players
        FROM nation n
        WHERE @text IS NULL OR n.name LIKE '%' || @text || '%'
        ORDER BY n.name COLLATE NOCASE
        """, new { text = Blank(text) });

    public List<CompetitionItem> Competitions(long? nationId = null, string? text = null)
    {
        var rows = CompetitionRows(nationId, text);
        // teams of one club in the same league break the reserve rule (Domain.Model.ReserveTeams)
        var linked = _conn.Rows<(long Id, string Name, long? ParentId, long? CompetitionId)>(
            "SELECT id, name, parent_club_id, competition_id FROM club WHERE parent_club_id IS NOT NULL OR id IN (SELECT parent_club_id FROM club)");
        var parentOf = linked.ToDictionary(c => c.Id, c => c.ParentId);
        var breaches = linked.Where(c => c.CompetitionId != null).GroupBy(c => c.CompetitionId!.Value).ToDictionary(g => g.Key,
            g => ReserveTeams.Breaches(g.Select(c => (new ClubTeam(c.Id, c.Name, c.ParentId), 1)).ToList(), parentOf));
        return rows.Select(r => breaches.TryGetValue(r.Id, out var b) && b.Count > 0 ? r with { SameClub = b.Select(x => x.Message).ToList() } : r).ToList();
    }

    List<CompetitionItem> CompetitionRows(long? nationId, string? text) => _conn.Rows<CompetitionItem>("""
        SELECT co.id AS Id, co.name AS Name, co.source_name AS SourceName, co.nation_id AS NationId,
               n.game_id AS NationGameId, n.name AS Nation,
               (SELECT count(*) FROM club c WHERE c.competition_id = co.id) AS Clubs,
               (SELECT count(*) FROM player p JOIN club c ON c.id = p.club_id WHERE c.competition_id = co.id) AS Players,
               (SELECT count(*) FROM club c WHERE c.competition_id = co.id
                  AND (SELECT count(*) FROM player p WHERE p.club_id = c.id) < @minSquad) AS ShortSquads,
               (SELECT count(*) FROM player p JOIN club c ON c.id = p.club_id WHERE c.competition_id = co.id AND p.generated <> 0) AS MadeUp
        FROM competition co JOIN nation n ON n.id = co.nation_id
        WHERE (@nationId IS NULL OR co.nation_id = @nationId)
          AND (@text IS NULL OR co.name LIKE '%' || @text || '%')
        ORDER BY n.name COLLATE NOCASE, Clubs DESC
        """, new { nationId, text = Blank(text), minSquad = LeagueCheck.MinSquad });

    public List<ClubItem> Clubs(string? text = null, long? nationId = null, long? competitionId = null, int limit = 2000) => _conn.Rows<ClubItem>("""
        SELECT c.id AS Id, c.name AS Name, n.name AS Nation, co.name AS League,
               (SELECT count(*) FROM player p WHERE p.club_id = c.id) AS Players,
               (SELECT count(*) FROM player p WHERE p.club_id = c.id AND p.generated <> 0) AS MadeUp,
               c.kit_folder AS Kit
        FROM club c JOIN nation n ON n.id = c.nation_id LEFT JOIN competition co ON co.id = c.competition_id
        WHERE c.kind = 0
          AND (@text IS NULL OR c.name LIKE '%' || @text || '%')
          AND (@nationId IS NULL OR c.nation_id = @nationId)
          AND (@competitionId IS NULL OR c.competition_id = @competitionId)
        ORDER BY c.name COLLATE NOCASE
        LIMIT @limit
        """, new { text = Blank(text), nationId, competitionId, limit });

    /// <param name="freeAgents">true: only players with no club; false: only players at a club; null: both.</param>
    public List<PlayerItem> Players(string? text = null, long? nationId = null, long? clubId = null, int? position = null,
                                    bool? freeAgents = null, int limit = 1000) => _conn.Rows<PlayerItem>("""
        SELECT p.id AS Id, p.name AS Name, p.birth_date AS BirthDate, p.registered_position AS PositionIndex,
               c.name AS Club, n.name AS Nation, p.level AS Level, p.generated AS MadeUpFlag
        FROM player p LEFT JOIN club c ON c.id = p.club_id LEFT JOIN nation n ON n.id = p.nation_id
        WHERE (@text IS NULL OR p.name LIKE '%' || @text || '%')
          AND (@nationId IS NULL OR p.nation_id = @nationId)
          AND (@clubId IS NULL OR p.club_id = @clubId)
          AND (@position IS NULL OR p.registered_position = @position)
          AND (@freeAgents IS NULL OR (p.club_id IS NULL) = @freeAgents)
        ORDER BY p.level DESC, p.name COLLATE NOCASE
        LIMIT @limit
        """, new { text = Blank(text), nationId, clubId, position, freeAgents, limit });

    public List<EditLogItem> EditLog(int limit = 500, bool includeImport = false) => _conn.Rows<EditLogItem>("""
        SELECT e.id AS Id, e.at AS At, e.origin AS Origin, e.entity AS Entity, e.entity_id AS EntityId,
               COALESCE(CASE e.entity WHEN 'player' THEN (SELECT name FROM player WHERE id = e.entity_id)
                             WHEN 'club' THEN (SELECT name FROM club WHERE id = e.entity_id)
                             WHEN 'nation' THEN (SELECT name FROM nation WHERE id = e.entity_id)
                             WHEN 'competition' THEN (SELECT name FROM competition WHERE id = e.entity_id) END, '') AS EntityName,
               e.field AS Field, e.old_value AS OldValue, e.new_value AS NewValue, e.undone AS UndoneFlag
        FROM edit_log e
        WHERE @includeImport OR e.origin <> 'import'
        ORDER BY e.id DESC
        LIMIT @limit
        """, new { limit, includeImport });

    public List<ImportIssue> ImportIssues(string? kind = null, int limit = 5000) => _conn.Rows<ImportIssue>("""
        SELECT id AS Id, kind AS Kind, entity AS Entity, entity_id AS EntityId, message AS Message
        FROM import_issue WHERE @kind IS NULL OR kind = @kind ORDER BY kind, id LIMIT @limit
        """, new { kind, limit });

    public List<(string Kind, long Count)> ImportIssueKinds() =>
        _conn.Rows<(string, long)>("SELECT kind, count(*) FROM import_issue GROUP BY kind ORDER BY kind");

    /// <summary>Club counts per source league name of one nation (by its country number), for checking a structure.</summary>
    public Dictionary<string, long> ClubsBySourceLeague(int nationGameId) => _conn.Rows<(string, long)>("""
        SELECT co.source_name, count(c.id) FROM competition co JOIN nation n ON n.id = co.nation_id
        LEFT JOIN club c ON c.competition_id = co.id WHERE n.game_id = @nationGameId GROUP BY co.id
        """, new { nationGameId }).ToDictionary(r => r.Item1, r => r.Item2);

    /// <summary>Every club's team above it, for the reserve rule.</summary>
    public Dictionary<long, long?> ParentLinks(SqliteTransaction? tx = null) =>
        _conn.Query<(long Id, long? ParentId)>("SELECT id, parent_club_id FROM club WHERE parent_club_id IS NOT NULL", transaction: tx)
            .ToDictionary(c => c.Id, c => c.ParentId);

    /// <summary>A nation's clubs that are reserve sides or have one, with the source league each plays in.</summary>
    public List<(string Source, ClubTeam Team)> ClubTeams(int nationGameId) => _conn.Rows<(string, long, string, long?)>("""
        SELECT co.source_name, c.id, c.name, c.parent_club_id
        FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = c.nation_id
        WHERE n.game_id = @nationGameId AND (c.parent_club_id IS NOT NULL OR c.id IN (SELECT parent_club_id FROM club))
        """, new { nationGameId }).Select(r => (r.Item1, new ClubTeam(r.Item2, r.Item3, r.Item4))).ToList();

    /// <summary>
    /// Links reserve sides that aren't linked yet to the team above them, found by name in the same
    /// nation ("Spartak-2 Moscow" → "Spartak Moscow"). Only unambiguous matches are linked, each as
    /// a logged edit. Returns the links made and the reserve-looking names left unlinked.
    /// </summary>
    public (List<string> Linked, List<string> Unmatched) LinkReserveTeams()
    {
        var clubs = _conn.Rows<(long Id, string Name, long NationId, long? ParentId)>("SELECT id, name, nation_id, parent_club_id FROM club");
        var byKey = clubs.GroupBy(c => (c.NationId, ReserveTeams.Key(c.Name))).ToDictionary(g => g.Key, g => g.ToList());
        var linked = new List<string>();
        var unmatched = new List<string>();
        foreach (var c in clubs.Where(c => c.ParentId == null))
        {
            var names = ReserveTeams.ParentNames(c.Name);
            if (names.Count == 0) continue;
            var parent = names.Select(n => byKey.GetValueOrDefault((c.NationId, ReserveTeams.Key(n))))
                .FirstOrDefault(m => m is { Count: > 0 });
            if (parent is not { Count: 1 } || parent[0].Id == c.Id || ReserveTeams.MakesLoop(c.Id, parent[0].Id, ParentLinks()))
            {
                unmatched.Add(c.Name);
                continue;
            }
            Update(Schemas.Club, c.Id, new Dictionary<string, object?> { ["parent_club_id"] = parent[0].Id }, "reserve links");
            linked.Add($"{c.Name} → {parent[0].Name}");
        }
        return (linked, unmatched);
    }

    /// <summary>A nation's leagues in the data: clubs, and the mean level of their players (to order a draft pyramid).</summary>
    public List<(string Source, long Clubs, double Strength)> SourceLeagues(int nationGameId) => _conn.Rows<(string, long, double)>("""
        SELECT co.source_name, count(DISTINCT c.id), coalesce(avg(p.level), 0)
        FROM competition co JOIN nation n ON n.id = co.nation_id
        LEFT JOIN club c ON c.competition_id = co.id LEFT JOIN player p ON p.club_id = c.id
        WHERE n.game_id = @nationGameId GROUP BY co.id ORDER BY 3 DESC
        """, new { nationGameId });

    /// <summary>
    /// A nation's clubs by the league they play in the data, strongest first: the mean level of
    /// the best eleven players each of them has.
    /// </summary>
    /// <remarks>
    /// The whole squad's mean would say as much about how many players a club has as about how
    /// good they are — the data gives Bayern 24 players and Club Brugge 45, so averaging them all
    /// puts a thin squad above a deep one. Eleven is the side it would put out.
    /// </remarks>
    public List<(string Source, string Name, double Strength)> SourceClubs(int nationGameId) => _conn.Rows<(string, string, double)>("""
        SELECT co.source_name, c.name,
               coalesce((SELECT avg(level) FROM (SELECT level FROM player WHERE club_id = c.id ORDER BY level DESC LIMIT 11)), 0)
        FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = co.nation_id
        WHERE n.game_id = @nationGameId ORDER BY 3 DESC, c.name
        """, new { nationGameId });

    public string? NameOf(string entity, long? id) =>
        id == null ? null : _conn.ExecuteScalar<string?>($"SELECT name FROM {Schemas.ByName(entity).Table} WHERE id = @id", new { id });

    // ---- one record ----

    public Dictionary<string, object?> Row(EntitySchema schema, long id, SqliteTransaction? tx = null) =>
        Rows(schema, "id = $id", tx, ("$id", id)) is [var row] ? row : throw new KeyNotFoundException($"no {schema.Name} {id}");

    /// <summary>Every record that matches, whole, in one read: <paramref name="where"/> is SQL after WHERE, with its parameters.</summary>
    public List<Dictionary<string, object?>> Rows(EntitySchema schema, string where, SqliteTransaction? tx,
                                                  params (string Name, object? Value)[] args)
    {
        using var query = Query(schema, where, tx, args.Select(a => a.Name).ToArray());
        return query.Run(args.Select(a => a.Value).ToArray());
    }

    /// <summary>
    /// <see cref="Rows"/> as a statement compiled once and asked many times, for a caller that
    /// asks the same question of many values: a record's hundred columns cost more to compile
    /// than to read. Disposed with its caller.
    /// </summary>
    public RowQuery Query(EntitySchema schema, string where, SqliteTransaction? tx, params string[] parameters)
    {
        var cmd = _conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT {string.Join(", ", schema.Fields.Select(f => f.Column))} FROM {schema.Table} WHERE {where}";
        foreach (var name in parameters) cmd.Parameters.Add(new SqliteParameter(name, null));
        return new RowQuery(schema, cmd);
    }

    public sealed class RowQuery(EntitySchema schema, SqliteCommand cmd) : IDisposable
    {
        /// <param name="values">The parameters' values, in the order they were named.</param>
        public List<Dictionary<string, object?>> Run(params object?[] values)
        {
            for (var i = 0; i < values.Length; i++) cmd.Parameters[i].Value = values[i] ?? DBNull.Value;
            using var r = cmd.ExecuteReader();
            var rows = new List<Dictionary<string, object?>>();
            while (r.Read())
            {
                var row = new Dictionary<string, object?>();
                for (var i = 0; i < schema.Fields.Count; i++) row[schema.Fields[i].Column] = r.IsDBNull(i) ? null : r.GetValue(i);
                rows.Add(row);
            }
            return rows;
        }

        public void Dispose() => cmd.Dispose();
    }

    /// <summary>
    /// Writes the changed fields of one record and logs each one. Values use the database's
    /// types: string for text and dates, long for numbers, choices, refs and flags, null for none.
    /// </summary>
    /// <param name="outer">A transaction of the caller's to make the edit part of; the edit commits on its own when null.</param>
    public void Update(EntitySchema schema, long id, IReadOnlyDictionary<string, object?> changes, string origin = "editor", SqliteTransaction? outer = null)
    {
        var problems = changes.Select(c => schema.Field(c.Key).Validate(c.Value)).OfType<string>().ToList();
        if (problems.Count > 0) throw new ArgumentException(string.Join("; ", problems));
        if (schema == Schemas.Club && changes.TryGetValue("parent_club_id", out var parent) && parent != null
            && ReserveTeams.MakesLoop(id, Convert.ToInt64(parent, CultureInfo.InvariantCulture), ParentLinks(outer)))
            throw new ArgumentException("a club can't be the team above itself, directly or through its reserve sides");
        var before = Row(schema, id, outer);
        var real = changes.Where(c => !Equals(Normalize(before[c.Key]), Normalize(c.Value))).ToList();
        if (real.Count == 0) return;

        using var own = outer == null ? _conn.BeginTransaction() : null;
        var tx = outer ?? own!;
        var sets = string.Join(", ", real.Select((c, i) => $"{c.Key} = @v{i}"));
        var args = new DynamicParameters(new { id });
        for (var i = 0; i < real.Count; i++) args.Add($"v{i}", real[i].Value);
        _conn.Execute($"UPDATE {schema.Table} SET {sets} WHERE id = @id", args, tx);
        var at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        foreach (var c in real)
            _conn.Execute("""
                INSERT INTO edit_log (at, origin, entity, entity_id, field, old_value, new_value)
                VALUES (@at, @origin, @entity, @id, @field, @old, @new)
                """, new { at, origin, entity = schema.Name, id, field = c.Key, old = Text(before[c.Key]), @new = Text(c.Value) }, tx);
        if (schema == Schemas.Player && real.Any(c => PlayerLevel.Inputs.Contains(c.Key)))
        {
            var after = new Dictionary<string, object?>(before);
            foreach (var c in real) after[c.Key] = c.Value;
            _conn.Execute("UPDATE player SET level = @level WHERE id = @id",
                new { level = PlayerLevel.Of(col => Convert.ToInt64(after[col], CultureInfo.InvariantCulture)), id }, tx);
        }
        own?.Commit();
    }

    /// <summary>Sets a logged field back to its old value, if nothing changed it since.</summary>
    public void Undo(long editId)
    {
        var e = _conn.QuerySingle<EditLogItem>("""
            SELECT id AS Id, at AS At, origin AS Origin, entity AS Entity, entity_id AS EntityId, '' AS EntityName,
                   field AS Field, old_value AS OldValue, new_value AS NewValue, undone AS UndoneFlag
            FROM edit_log WHERE id = @editId
            """, new { editId });
        if (e.Undone) throw new InvalidOperationException("this change is already undone");
        var schema = Schemas.ByName(e.Entity);
        var field = schema.Field(e.Field);
        var now = Text(Row(schema, e.EntityId)[e.Field]);
        if (now != e.NewValue)
            throw new InvalidOperationException($"{field.Label} was changed again since (now '{now}'); undo the later change first");
        Update(schema, e.EntityId, new Dictionary<string, object?> { [e.Field] = Parse(field, e.OldValue) }, "undo");
        _conn.Execute("UPDATE edit_log SET undone = 1 WHERE id = @editId", new { editId });
    }

    /// <summary>
    /// Deletes leagues with all their clubs and those clubs' players, and everything that points
    /// at them (source links, logged edits, import issues), in one transaction. Not undoable:
    /// take a snapshot first.
    /// </summary>
    public (long Leagues, long Clubs, long Players) DeleteCompetitions(IReadOnlyCollection<long> ids)
    {
        using var tx = _conn.BeginTransaction();
        _conn.Execute("CREATE TEMP TABLE gone (entity TEXT NOT NULL, id INTEGER NOT NULL, PRIMARY KEY (entity, id))", transaction: tx);
        _conn.Execute("INSERT OR IGNORE INTO gone SELECT 'competition', id FROM competition WHERE id = @id", ids.Select(id => new { id }), tx);
        var missing = ids.Distinct().Count() - _conn.ExecuteScalar<long>("SELECT count(*) FROM gone", transaction: tx);
        if (missing > 0) throw new KeyNotFoundException($"{missing} of the leagues no longer exist{(missing == 1 ? "s" : "")}; refresh the list");
        _conn.Execute("""
            INSERT INTO gone SELECT 'club', c.id FROM club c JOIN gone g ON g.entity = 'competition' AND g.id = c.competition_id;
            INSERT INTO gone SELECT 'player', p.id FROM player p JOIN gone g ON g.entity = 'club' AND g.id = p.club_id;
            """, transaction: tx);
        long Delete(string table, string entity) =>
            _conn.Execute($"DELETE FROM {table} WHERE id IN (SELECT id FROM gone WHERE entity = '{entity}')", transaction: tx);
        var players = Delete("player", "player");
        var clubs = Delete("club", "club");
        var leagues = Delete("competition", "competition");
        foreach (var table in new[] { "source_link", "edit_log", "import_issue" })
            _conn.Execute($"DELETE FROM {table} WHERE (entity, entity_id) IN (SELECT entity, id FROM gone)", transaction: tx);
        _conn.Execute("DROP TABLE temp.gone", transaction: tx);
        tx.Commit();
        return (leagues, clubs, players);
    }

    /// <summary>
    /// Adds one record. Fields not given get their empty value; a player's level is worked out.
    /// Returns its id. Runs inside the caller's transaction.
    /// </summary>
    public long Insert(EntitySchema schema, IReadOnlyDictionary<string, object?> values, SqliteTransaction tx)
    {
        var problems = values.Select(v => schema.Field(v.Key).Validate(v.Value)).OfType<string>().ToList();
        if (problems.Count > 0) throw new ArgumentException(string.Join("; ", problems));
        var row = schema.Fields.ToDictionary(f => f.Column, f => values.TryGetValue(f.Column, out var v) ? v : f.Empty);
        if (schema == Schemas.Player) row["level"] = PlayerLevel.Of(c => Convert.ToInt64(row[c] ?? 0, CultureInfo.InvariantCulture));
        // the same statement every time — a record's every field, in the schema's order — so it is
        // compiled once and kept: a summer's intake makes thousands of players of a hundred columns
        // each, and building and compiling the statement again cost more than the writing
        if (!_inserts.TryGetValue(schema, out var cmd))
        {
            var cols = row.Keys.ToList();
            cmd = _conn.CreateCommand();
            cmd.CommandText =
                $"INSERT INTO {schema.Table} ({string.Join(", ", cols)}) VALUES ({string.Join(", ", cols.Select((_, i) => "@p" + i))}) RETURNING id";
            for (var i = 0; i < cols.Count; i++) cmd.Parameters.Add(new SqliteParameter("@p" + i, null));
            _inserts[schema] = cmd;
        }
        cmd.Transaction = tx;
        var at = 0;
        foreach (var value in row.Values)
            cmd.Parameters[at++].Value = value switch { null => DBNull.Value, bool b => b ? 1L : 0L, _ => value };
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    readonly Dictionary<EntitySchema, SqliteCommand> _inserts = [];

    // ---- snapshots ----

    /// <summary>
    /// Separates each club's academy from its senior squad (docs/youth-and-potential.md). FL26
    /// ships one list of names per club with no column saying which is which, so the academy has
    /// always been written into the first team: the average club carried 34 players where a real
    /// one carries 23, and 28% of the world's players were 20 or under.
    /// <para>
    /// Nothing in the data says who is a youth-team player, so it is read off three things at
    /// once, and all three are needed:
    /// </para>
    /// <list type="number">
    /// <item>He is <b>20 or under</b>. An academy is under-19s and, at a stretch, a twenty-year-old.</item>
    /// <item>He is <b>outside his club's best eighteen</b> — not in the matchday squad.</item>
    /// <item>He is <b>more than three levels below that eighteenth man</b>.</item>
    /// </list>
    /// <para>
    /// The third is what stops the rule insulting good players. Age and rank alone put Pau
    /// Cubarsí (79) and Myles Lewis-Skelly (78) in the youth team, because Barcelona and Arsenal
    /// are deep enough that a first-team starter of nineteen ranks twenty-second by ability. A boy
    /// within touching distance of the side IS in the side; a boy five levels adrift of it is not,
    /// however famous the club. With it, Cubarsí and Lewis-Skelly stay senior and Arsenal's
    /// seventeen-year-old Max Dowman (76, five below) is where he belongs.
    /// </para>
    /// <para>
    /// A club with fewer than eighteen players has no eighteenth man, so nobody is taken from it:
    /// a side too thin to play is never made thinner.
    /// </para>
    /// It runs once. After this the academy is a decision somebody makes, not a sum: a boy is
    /// promoted and stays promoted, or he would drop back out of the side the week he played badly.
    /// </summary>
    public int SplitAcademies(SqliteTransaction? tx = null) =>
        _conn.Execute("""
            WITH ranked AS (
                SELECT p.id, p.club_id, p.level,
                       row_number() OVER (PARTITION BY p.club_id ORDER BY p.level DESC, p.id) AS rank
                FROM player p WHERE p.club_id IS NOT NULL),
            side AS (SELECT club_id, max(level) FILTER (WHERE rank = @side) AS eighteenth FROM ranked GROUP BY club_id)
            UPDATE player SET youth = 1
            WHERE club_id IS NOT NULL
              AND cast(strftime('%Y', 'now') AS INTEGER) - cast(substr(birth_date, 1, 4) AS INTEGER) <= @oldest
              AND id IN (SELECT r.id FROM ranked r JOIN side s ON s.club_id = r.club_id
                         WHERE r.rank > @side AND s.eighteenth - r.level > @adrift)
            """, new { oldest = AcademyOldest, side = SeniorSide, adrift = Adrift }, tx);

    /// <summary>
    /// The oldest a boy can be and still be read as one of the academy. An academy is under-19s
    /// and, at a stretch, a twenty-year-old; a man of twenty-two outside the side is a squad
    /// player having a bad season, not a youth-team player, and moving him was wrong.
    /// </summary>
    public const int AcademyOldest = 20;

    /// <summary>The eighteen who would be on the teamsheet: never touched, whatever their age.</summary>
    public const int SeniorSide = 18;

    /// <summary>
    /// How far below the eighteenth man a boy must be before he counts as one of the youth rather
    /// than a young member of the squad. Three levels is about one place in a good side.
    /// </summary>
    public const int Adrift = 3;

    /// <summary>Copies the whole database into <paramref name="dir"/> (SQLite's online backup, consistent while open).</summary>
    public string Snapshot(string dir, string reason)
    {
        Directory.CreateDirectory(dir);
        var name = System.IO.Path.GetFileNameWithoutExtension(Path);
        var file = System.IO.Path.Combine(dir, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}-{Slug(reason)}.fl26db");
        using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        target.Open();
        _conn.BackupDatabase(target);
        return file;
    }

    // ---- values ----

    public static string? Text(object? v) => v switch
    {
        null => null,
        bool b => b ? "1" : "0",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };

    public static object? Parse(FieldDef f, string? text)
    {
        if (text == null) return null;
        return f.Kind is FieldKind.Text or FieldKind.Date ? text : long.Parse(text, CultureInfo.InvariantCulture);
    }

    static object? Normalize(object? v) => v switch
    {
        int i => (long)i,
        bool b => b ? 1L : 0L,
        _ => v,
    };

    static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    static string Slug(string s) => new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
}
