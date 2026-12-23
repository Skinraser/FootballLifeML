using FootballLifeModing.Engine.Sim;
namespace FootballLifeModing.Engine;

// What the career's screens show. Plain records; the API sends them as they are.

public sealed record CareerInfo(bool Started, string? Manager = null, long? ClubId = null, string? Club = null, long? CompetitionId = null,
                                string? Competition = null, string? Nation = null, string? Date = null, string? Season = null, int Unread = 0,
                                string? Window = null, int Confidence = 0, bool SeasonOver = false, int? Position = null,
                                // between jobs: the club named above is the one you were last at
                                bool Managing = true,
                                // a career waiting for its first job: the day you take over the club named above
                                string? Arrives = null,
                                // the country you manage beside the club, if you manage one: its team's id and name
                                long? NationTeamId = null, string? NationTeam = null,
                                // clubs have asked for pre-season friendlies and the answer is still yours to give
                                bool Friendlies = false,
                                // your club's B team, if it has one: its id, its name, and whether you play its matches (docs/b-team-plan.md)
                                long? ReserveId = null, string? Reserve = null, bool ReserveYouPlay = false);

/// <summary>
/// A match on a screen. <paramref name="Kind"/> says which competition it belongs to — league,
/// cup or continental. <paramref name="BadgeKind"/> and <paramref name="BadgeId"/> are what its
/// logo is drawn by, whichever of data/badges' folders it is kept in. A cup or continental match has a negative
/// <paramref name="Id"/>: it is a tie of its own table, not a row of <c>fixture</c>, and nothing
/// but the calendar can open it.
/// </summary>
/// <param name="PensHome">The shoot-out, when the match came to one; null when it didn't.</param>
public sealed record FixtureView(long Id, int Round, string Date, long HomeId, string Home, long AwayId, string Away,
                                 int? HomeGoals, int? AwayGoals, string? PlayedBy, bool Yours,
                                 long? CompetitionId = null, string? Competition = null,
                                 string Kind = "league", string? Stage = null,
                                 string? BadgeKind = null, long? BadgeId = null,
                                 int? PensHome = null, int? PensAway = null);

public sealed record GoalView(int Minute, long ClubId, string? Scorer, string? Assist);

public sealed record PlayerLineView(long PlayerId, string Name, long ClubId, string Position, bool Started, int MinuteOn, int MinuteOff,
                                    int Goals, int Assists, int Yellow, int Red, bool Injured, double? Rating);

/// <param name="Kind">yellow, red, injury, or sub (Player comes on for Other).</param>
public sealed record EventView(int Minute, string Kind, long ClubId, string Player, string? Other);

public sealed record MatchStatsView(double HomePossession, int HomeShots, int AwayShots, int HomeOnTarget, int AwayOnTarget,
                                    int HomeCorners, int AwayCorners, int HomeFouls, int AwayFouls, double HomeXg, double AwayXg);

/// <summary>
/// The man in the other dugout: how he has his side play (CareerGame.Managers). Your own club has
/// no style of its own — the side is set up the way you set it up — so yours comes back null.
/// </summary>
/// <param name="Style">"Counter-attack".</param>
/// <param name="How">The sentence that says what that means.</param>
/// <param name="Formation">The shape he sets up in.</param>
/// <param name="Plan">His instructions, said the way the tactics screen says them.</param>
/// <param name="Read">Your staff's line on how to play against him.</param>
/// <param name="ManagerId">The man himself, where the club has one; the rest of his fields are null without him.</param>
public sealed record DugoutView(string Style, string How, string Formation, string Plan, string? Read = null,
                                long? ManagerId = null, string? Name = null, long? NationId = null, string? Nation = null, int? Age = null,
                                bool ExPlayer = false, string? Was = null, string? Since = null, int TitlesHere = 0,
                                string? Board = null, string? BoardTone = null, WdlView? Against = null, string? LastTime = null,
                                WdlView? Record = null);

public sealed record MatchView(FixtureView Fixture, IReadOnlyList<GoalView> Goals, double? HomeStrength, double? AwayStrength,
                               IReadOnlyList<PlayerLineView> Players, IReadOnlyList<EventView> Events, MatchStatsView? Stats = null,
                               DugoutView? HomeManager = null, DugoutView? AwayManager = null,
                               IReadOnlyList<CareerGame.HistoryNote>? Notes = null);

/// <summary>The manager's instructions, each one an index into its list of choices.</summary>
public sealed record InstructionsView(int Mentality, int Pressing, int Line, int Tempo, int Width, int Passing, bool Counter)
{
    public static readonly IReadOnlyList<string> Mentalities = ["Very defensive", "Defensive", "Balanced", "Attacking", "Very attacking"];
    public static readonly IReadOnlyList<string> Pressings = ["Low press", "Standard press", "High press"];
    public static readonly IReadOnlyList<string> Lines = ["Deep line", "Normal line", "High line"];
    public static readonly IReadOnlyList<string> Tempos = ["Slow", "Normal", "Fast"];
    public static readonly IReadOnlyList<string> Widths = ["Narrow", "Normal", "Wide"];
    public static readonly IReadOnlyList<string> Passings = ["Short passing", "Mixed passing", "Direct passing"];

    /// <summary>The instructions in one line, the way a screen says them: "Defensive · Low press · …".</summary>
    public string Describe() => string.Join(" · ",
        new[] { Mentalities[Mentality], Pressings[Pressing], Lines[Line], $"{Tempos[Tempo]} tempo", Widths[Width], Passings[Passing] }
            .Concat(Counter ? ["Counter-attacks"] : Array.Empty<string>()));
}

/// <summary>A player on the pitch or on the bench while the match is going on.</summary>
/// <param name="Level">His level where he plays (on the pitch) or at his own position (on the bench).</param>
/// <param name="Levels">For a man on the bench: his level at each position the side has on the pitch, by its name,
/// so a change can be weighed against the man going off.</param>
public sealed record LivePlayerView(long PlayerId, string Name, string Position, bool OnPitch, int MinuteOn, int MinuteOff,
                                    int Goals, int Assists, int Yellow, int Red, bool Injured, int Fitness, int Shots,
                                    int Level = 0, IReadOnlyDictionary<string, int>? Levels = null);

public sealed record FeedView(int Minute, string Kind, bool? Home, string Text);

/// <param name="Stopped">Why it is waiting for you: "half-time", "full-time", or null while it runs.</param>
/// <param name="PensHome">The shoot-out, once the match has come to one; null while it hasn't.</param>
public sealed record LiveView(FixtureView Fixture, int Minute, int HomeGoals, int AwayGoals, bool Yours, bool YoursIsHome,
                              IReadOnlyList<FeedView> Feed, MatchStatsView Stats, IReadOnlyList<LivePlayerView> Pitch,
                              IReadOnlyList<LivePlayerView> Bench, int SubsUsed, int SubsLeft, InstructionsView Instructions,
                              bool Finished, string? Stopped, int? PensHome = null, int? PensAway = null);

public sealed record LeaderRow(long PlayerId, string Player, long ClubId, string Club, string Position, int Apps, int Minutes, int Goals, int Assists,
                               int Yellow, int Red, double? Rating);

/// <param name="Year">The season the award belongs to, as a number (2026), beside its label.</param>
/// <param name="Position">The player's own position (CB, CMF…): where the team of the season stands him.</param>
/// <param name="Apps">The player's league season at that club — appearances, goals, assists and mean rating — where it was played in the league you manage in.</param>
public sealed record AwardView(string Season, string Award, long PlayerId, string Player, string? Club, string? Value,
                               int Year = 0, long? ClubId = null, string Position = "", long? NationId = null, int? Age = null,
                               int? Apps = null, int? Goals = null, int? Assists = null, double? Rating = null);

/// <summary>
/// A match as FL26 reports it, in the career's ids: the score, and as much detail as the game
/// link could read (none, until the reader of the game's match data exists).
/// </summary>
public sealed record GameResult(int HomeGoals, int AwayGoals, int? PkHome = null, int? PkAway = null,
                                IReadOnlyList<GamePlayerLine>? Players = null, IReadOnlyList<GameEvent>? Events = null,
                                GameTeamStats? Stats = null);

/// <summary>The two sides' team statistics as the game's post-match screen shows them (what match_stats keeps).</summary>
public sealed record GameTeamStats(double HomePossession, int HomeShots, int AwayShots, int HomeOnTarget, int AwayOnTarget,
                                   int HomeCorners, int AwayCorners, int HomeFouls, int AwayFouls);

public sealed record GamePlayerLine(long PlayerId, long ClubId, bool Started, int MinuteOn, int MinuteOff, int Goals, int Assists, int Yellow, int Red,
                                   bool Injured, double? Rating);

/// <param name="Type">goal, penalty, own_goal, yellow, red, injury or sub.</param>
public sealed record GameEvent(int Minute, string Type, long ClubId, long? PlayerId = null, long? AssistId = null, long? PlayerOff = null, long? PlayerOn = null);

/// <param name="Group">The group of a split, once the league has split; null while it is one table.</param>
public sealed record StandingRow(int Position, long ClubId, string Club, int Played, int Won, int Drawn, int Lost,
                                 int GoalsFor, int GoalsAgainst, int Points, string Form, bool Yours, string? Group = null)
{
    public int GoalDifference => GoalsFor - GoalsAgainst;
}

public sealed record ScorerRow(long PlayerId, string Player, string Club, int Goals, int Assists);

/// <param name="Importance">
/// <see cref="CareerGame.Importance"/>: how much it matters, which is what decides whether the
/// calendar runs past it, stops on it, or stops and puts it on the screen.
/// </param>
/// <param name="Data">
/// The figures the message is about (who, what for, by when), for the inbox to draw as a card. Its
/// <c>card</c> field names the shape; null for a message that is only text, and for every message
/// written before saves kept them.
/// </param>
public sealed record MessageView(long Id, string Date, string Kind, string Subject, string Body, bool Read, string? LinkKind, long? LinkId,
                                 string Importance = CareerGame.Importance.Normal, System.Text.Json.JsonElement? Data = null);

/// <param name="Potential">What the staff think he can become, as a range; only for your players.</param>
/// <param name="LevelChange">Since the season began.</param>
/// <param name="Unavailable">Why he can't play now (injured, banned), if he can't.</param>
public sealed record SquadRow(long Id, string Name, string Position, string Line, int Age, int Level, long Value, long Wage,
                              int Goals, int Assists, string? Slot, string? ContractEnds, string? Status, string? Potential, int LevelChange,
                              int Apps = 0, int Minutes = 0, double? Rating = null, int Yellow = 0, int Red = 0, int Fitness = 100, double Form = 6.5,
                              string? Unavailable = null,
                              /// <summary>"On loan from Example FC", or "At Example FC until …" for one of yours who is out.</summary>
                              string? Loan = null,
                              /// <summary>A national squad's: the club he plays for, and that club's id (0 for none).</summary>
                              string? Club = null, long? ClubId = null,
                              /// <summary>
                              /// How his level reads to you, for a team that is not yours: "?" for a man no scout of
                              /// yours has watched, a range for one who has been (CareerGame.SquadAsSeen). Null for
                              /// your own players, whose Level is the truth.
                              /// </summary>
                              string? LevelRead = null,
                              /// <summary>A reserve side of yours: his games this season for the sides above it.</summary>
                              int? FirstTeam = null,
                              /// <summary>A reserve side of yours: over the age limit, so one of the three it may field.</summary>
                              bool OverAge = false,
                              /// <summary>A reserve side of yours: named for your first team's next match.</summary>
                              bool Picked = false,
                              /// <summary>"Joins Example FC on 1 July": he has agreed to leave.</summary>
                              string? Leaving = null);

public sealed record ContractView(long Wage, string Starts, string Ends, long? ReleaseClause, string Status);

/// <summary>What he asks to sign: with you (a transfer) or again (a renewal).</summary>
public sealed record TermsView(long Wage, int MaxYears, string Status, bool Renewal);

/// <param name="Fans">What the supporters would make of the sale, when he is one of their favourites (docs/fans.md).</param>
public sealed record OfferView(long Id, string Date, long PlayerId, string Player, long BuyerId, string Buyer, long Fee, long Value, string Expires,
                               string? Fans = null, DealTerms? Terms = null,
                               /// <summary>What they had offered before they raised it, and the day you told the papers about him.</summary>
                               long? Was = null, string? Leaked = null);

/// <summary>
/// What came back when you asked a bidding club for more: "paid" (he has gone for it), "improved"
/// (they have put <see cref="Fee"/> on the table instead) or "withdrawn" (the bid is gone).
/// </summary>
public sealed record CounterResult(string Answer, long Fee, string Message);

public sealed record LabelValue(string Label, int Value);

public sealed record PlayerCard(long Id, string Name, string Position, int Age, string BirthDate, int Level, long? ClubId, string? Club, string? Nation,
                                long Value, long Wage, int Height, string Foot, IReadOnlyList<LabelValue> Abilities,
                                IReadOnlyList<LabelValue> Positions, IReadOnlyList<string> Skills, int Goals, int Assists,
                                bool Yours, bool Shortlisted, long? Asking, ContractView? Contract, TermsView? Terms,
                                string? Potential, int LevelChange, bool Retired, int Apps = 0, int Minutes = 0, double? Rating = null,
                                int Fitness = 100, double Form = 6.5, string? Unavailable = null,
                                /// <summary>How his level reads: a number for a man you know, a range for one you do not.</summary>
                                string LevelRead = "",
                                /// <summary>
                                /// Your best single guess at his level, which is what a screen draws when it
                                /// has room for one number. <see cref="Level"/> beside it is the TRUTH, which
                                /// the engine needs and nothing on screen should ever show.
                                /// </summary>
                                int Reckon = 0, 
                                /// <summary>0–100, how well you know him (docs/scouting.md).</summary>
                                int Known = 100, string Word = "known",
                                /// <summary>What he is worth as you see him, which is what a screen shows; <see cref="Value"/> is the truth.</summary>
                                long ValueRead = 0,
                                /// <summary>The move he has agreed and is waiting for the window to make, if any.</summary>
                                AgreedDealView? Agreed = null,
                                /// <summary>Another club's man in the last six months of his contract: terms can be agreed with him now.</summary>
                                SummerView? Summer = null);

/// <param name="Levels">What each man of the squad would be worth in this place, by id: who plays here, best first.</param>
public sealed record SlotView(int Index, string Position, int X, int Y, SquadRow? Player, int? LevelThere,
                              IReadOnlyDictionary<long, int>? Levels = null);

public sealed record FormationView(string Name, IReadOnlyList<SlotView> Slots);

public sealed record TacticsView(string Formation, IReadOnlyList<string> Formations, IReadOnlyList<SlotView> Slots, double Strength,
                                 IReadOnlyList<SquadRow> Bench, int StrengthRank, int Clubs, InstructionsView Instructions,
                                 IReadOnlyList<LabelValue> Shape,
                                 /// <summary>The bench, in order: the men you named, the places you left filled with the best left.</summary>
                                 IReadOnlyList<SquadRow>? Subs = null,
                                 /// <summary>Who has the armband and each set piece in the XI as it stands.</summary>
                                 SetPiecesView? SetPieces = null,
                                 /// <summary>How well the side knows each shape, in percent; null for a country.</summary>
                                 IReadOnlyDictionary<string, int>? Drill = null);

/// <param name="Job">captain, penalties, free_kicks or corners.</param>
/// <param name="Chosen">Whether he is the man you named; otherwise he is the best on the pitch for it.</param>
/// <param name="Why">The one thing that says why him: the skill, or the number.</param>
/// <param name="Note">Something to know, such as the man you named not being in the eleven.</param>
public sealed record SetPieceLine(string Job, string Title, long? PlayerId, string? Name, bool Chosen, string Why, string? Note = null);

public sealed record SetPiecesView(IReadOnlyList<SetPieceLine> Lines);

/// <param name="Values">The numbers in the order of the popup's columns.</param>
/// <param name="Skill">He has the skill the job asks for (Captaincy, Penalty Specialist).</param>
/// <param name="Auto">He is the one the job falls to when nobody is named.</param>
public sealed record TakerCandidate(long Id, string Name, string Position, IReadOnlyList<int> Values, bool Skill, bool Chosen, bool Auto);

/// <param name="Next">For the armband: who takes it when the captain comes off.</param>
public sealed record TakerChoiceView(string Job, string Title, IReadOnlyList<string> Columns, IReadOnlyList<TakerCandidate> Eleven,
                                     long? Chosen, long? Auto, string? Next);

/// <param name="Level">What you RECKON he is, not what he is: your guess narrows as he is watched.</param>
/// <param name="LevelRead">How that reads — "68" for a man you know, "61–75" for one you do not.</param>
/// <param name="Known">0–100, how well you know him (docs/scouting.md).</param>
/// <param name="Value">What he would be worth if your guess were right.</param>
public sealed record TransferTarget(long Id, string Name, string Position, int Age, int Level, long? ClubId, string? Club, string? Nation,
                                    long Value, bool Shortlisted, string LevelRead = "", int Known = 100, string Word = "known");

public sealed record TransferRecordView(long Id, string Date, long PlayerId, string Player, string? From, string? To, long Fee);

/// <param name="Answer">accepted, countered, rejected, or terms (the club agreed, the player wants more).</param>
/// <param name="Answer">accepted, countered, terms, refused or broken.</param>
/// <param name="Asking">What the other side wants now, which moves as you argue (docs/negotiation.md).</param>
/// <param name="Talk">The negotiation as it stands, when there is one on the table.</param>
/// <param name="Ask">The terms his club would take your fee with, when it asked for some (CareerGame.DealClauses).</param>
/// <param name="Clause">The release clause he would sign with, when he will not sign without one (CareerGame.ContractExtras).</param>
public sealed record OfferResult(string Answer, long Asking, string Message, TermsView? Terms = null, NegotiationView? Talk = null,
                                 string? Due = null, DealTerms? Ask = null, long? Clause = null);

/// <param name="Stadium">What the ground holds.</param>
/// <param name="GateMatch">What a home match brings in.</param>
/// <param name="Ticket">What one head through the turnstile is worth.</param>
/// <param name="Income">What the club is reckoned to earn over a whole season.</param>
/// <param name="Season">What it has actually taken and spent since the season began.</param>
/// <param name="ReserveWages">What the club's reserve sides cost a week in wages, included in the wage bill (docs/b-team-plan.md).</param>
public sealed record FinanceView(long Balance, long TransferBudget, long WageBudget, long WageBill, long SquadValue,
                                 int Stadium, long GateMatch, long Ticket, IncomeView Income, LedgerView Season, long ReserveWages = 0);

/// <param name="Club">The club he is at, for a player of yours out on loan; the club that owns him for one you have in.</param>
/// <param name="OptionTaken">The borrower's answer to an option to buy: true taken, false let go, null not yet.</param>
/// <param name="Obligation">Whether the borrower must buy him when the loan ends.</param>
public sealed record LoanView(long PlayerId, string Name, string Position, int Level, int Age, string Club,
                              string Until, int WageShare, long? OptionFee, bool? OptionTaken = null, bool Obligation = false);

public sealed record LoansView(IReadOnlyList<LoanView> Out, IReadOnlyList<LoanView> In);

/// <param name="Quality">What his staff are worth at the job on their own.</param>
/// <param name="Effective">What they are worth with the assistant's help.</param>
/// <param name="Wages">What the men doing this job cost the club a week.</param>
/// <param name="Standard">What a club of this standing would normally have at the job: the number
/// the rest of the world is given, so you can see whether your backroom is better than your
/// position says it should be, or worse.</param>
/// <param name="Best">The best man out of work at this job, 0 when nobody is.</param>
public sealed record StaffRoleView(string Role, string Title, string What, int Quality, int Effective, int Have, int Room,
                                   long Wages, int Standard, int Best);

public sealed record StaffMember(long Id, string Role, string Name, string Title, int Quality, long Wage, int Age,
                                 string? ContractEnds, bool Yours);

/// <summary>
/// What employing these people actually does to the squad, in the numbers the player would
/// otherwise have to take on trust (docs/training-and-staff.md). Everything is shown against a
/// club with nobody at all, which is the only honest baseline: the point of a staff screen is to
/// answer "what am I getting for this wage bill?".
/// </summary>
/// <param name="Growth">How fast outfield players come on, as a percentage of a club with nobody.</param>
/// <param name="GrowthKeeper">The same for the keepers.</param>
/// <param name="GrowthYoung">The same for a player of 21 or under, where the head of youth counts too.</param>
/// <param name="Recovery">Fitness a player gets back in a day.</param>
/// <param name="InjuryRisk">The chance in a week that somebody is hurt in training, per player, in tenths of a percent.</param>
/// <param name="InjuryWeeks">How long an injury keeps him out once the physio has seen him, as a percentage of what the injury itself was worth.</param>
/// <param name="PotentialSpread">How wide the potential range you are shown is, either side of the truth.</param>
public sealed record StaffEffectView(int Growth, int GrowthKeeper, int GrowthYoung, double Recovery,
                                     double InjuryRisk, int InjuryWeeks, int PotentialSpread);

/// <param name="Wages">What the backroom costs a week.</param>
/// <param name="WageBill">The club's whole weekly wage bill, players and staff.</param>
/// <param name="WageBudget">What the board allows it to be.</param>
/// <param name="Effect">What this staff do to the squad, against a club with nobody.</param>
public sealed record StaffScreen(IReadOnlyList<StaffRoleView> Roles, IReadOnlyList<StaffMember> Mine,
                                 IReadOnlyList<StaffMember> Market, long Wages, long WageBill, long WageBudget,
                                 StaffEffectView Effect);

/// <summary>
/// A boy in the academy (docs/youth-and-potential.md): what he is now, what your staff think he
/// could become, and what his first professional contract would cost a week.
/// </summary>
/// <param name="Ready">He is already better than the worst of the eighteen who would play.</param>
public sealed record AcademyPlayer(long Id, string Name, string Position, string Line, int Age, int Level,
                                   string Potential, long Wage, bool Ready);

/// <param name="Senior">How many are in the senior squad, which is what promoting adds to.</param>
/// <param name="Years">How long a first professional contract runs.</param>
/// <param name="Rating">How good the academy is, 0-100 (docs/youth.md, part 3).</param>
/// <param name="Standing">The club's standing, which the academy drifts back to without money.</param>
/// <param name="Spend">What you put into the academy a season, paid each summer.</param>
/// <param name="Ordinary">An ordinary season's spending for a club like yours: it keeps the academy where it is.</param>
/// <param name="Focus">What your head of youth looks for first; null for whatever the squad will need.</param>
/// <param name="Focuses">The focuses he can be given.</param>
public sealed record AcademyScreen(IReadOnlyList<AcademyPlayer> Players, int Senior, long WageBill, long WageBudget, int Years,
                                   int Rating = 0, int Standing = 0, long Spend = 0, long Ordinary = 0, string? Focus = null,
                                   IReadOnlyList<string>? Focuses = null);

public sealed record TrainingPlayer(long Id, string Name, string Position, int Age, int Level, string? Potential, string Focus);

/// <param name="Recovery">Fitness your players get back in a day.</param>
/// <param name="InjuryRisk">The chance, in a week, that somebody in the squad is hurt in training, as a percentage.</param>
public sealed record TrainingView(string Emphasis, string Intensity, IReadOnlyList<string> Emphases,
                                  IReadOnlyList<string> Intensities, IReadOnlyList<string> Focuses,
                                  IReadOnlyList<TrainingPlayer> Squad, int Coaching, int Goalkeeping, int Fitness,
                                  int Physio, int Youth, int Assistant, double Recovery, double InjuryRisk);

/// <param name="Talk">The negotiation as it stands, when one is on the table (docs/negotiation.md).</param>
public sealed record LoanResult(bool Done, string Text, NegotiationView? Talk = null, string? Due = null);

public sealed record IncomeView(long Gate, long Tv, long Commercial, long Total);

/// <param name="Profit">What is left of the season's takings once it has paid for itself.</param>
public sealed record LedgerView(long Gate, long Tv, long Commercial, long Prize, long TransfersIn,
                                long Wages, long Running, long TransfersOut, long Profit);

/// <summary>One season of a club's books, and where its prize money came from (docs/economy.md).</summary>
/// <param name="Year">The season's key: the year it starts in.</param>
/// <param name="Current">The season under way, whose books are still open.</param>
/// <param name="League">Where the club finished and what that paid; null while the season runs, or for a season not managed.</param>
/// <param name="Cups">Each domestic cup: how far the club went, and what it earned there.</param>
/// <param name="Continental">Each continental competition: what it paid. It is counted with broadcasting, as UEFA's is.</param>
/// <param name="Earned">Each competition: the gate at its home matches and the prize money it paid.</param>
public sealed record SeasonBooksView(int Year, bool Current, SeasonFinanceView Figures, LeaguePrizeView? League,
                                     IReadOnlyList<PrizeLineView> Cups, IReadOnlyList<PrizeLineView> Continental,
                                     IReadOnlyList<EarnedView> Earned);

/// <param name="Of">How many clubs the league had; 0 when not known.</param>
public sealed record LeaguePrizeView(string Competition, int Position, int Of, int Points, long Prize);

/// <param name="Reached">How far the club went: "Winners", "Final", "Quarter-finals" ….</param>
public sealed record PrizeLineView(string Name, string Reached, long Amount);

public sealed record SeasonFinanceView(string Season, long Income, long Gate, long Tv, long Commercial, long Prize, long TransfersIn,
                                       long Costs, long Wages, long Running, long TransfersOut, long Profit, long Balance);

/// <summary>
/// The board: how it feels about you, and what it has asked of you this season. Expectation and
/// TargetPosition are the league objective's own words and number, read back as the board wrote
/// them rather than worked out afresh here; Objectives carries all of them, the cups and Europe
/// included (docs/objectives.md).
/// </summary>
public sealed record BoardView(int Confidence, string Mood, string Expectation, int TargetPosition, int? Position,
                               int StrengthRank, int Clubs, IReadOnlyList<ObjectiveView> Objectives,
                               // the season shown, its label, the seasons the board has asked you for
                               // something here (newest first), and what moved its confidence, oldest first
                               int Season, string SeasonLabel, IReadOnlyList<int> Seasons, IReadOnlyList<ConfidenceMove> Moves);

public sealed record ClubView(long Id, string Name, string? Nation, string? Competition, FinanceView Finances, BoardView Board, int Squad);

/// <param name="Left">The day you left the club during the season, when you did: the row is then where it stood that day, not where it finished.</param>
/// <param name="Why">Why you left: sacked, resigned, or "left for" the next club.</param>
/// <param name="Played">The league matches the club had played by the day you left.</param>
public sealed record SeasonRow(string Season, string Club, string Competition, int Position, int Points, int Confidence,
                               string? Left = null, string? Why = null, int? Played = null);

/// <param name="Reputation">How big a manager you are, 0-100, on the same scale as a club's.</param>
/// <param name="Within">Whether the job is within your reach, so you may apply for it.</param>
/// <param name="Verdict">Your assistant's read of an application made today: "yes", "close" or "no".</param>
/// <param name="Read">That read in a sentence, with what would tip a close call.</param>
/// <param name="Factors">What the club weighs, one line each, as your assistant sees it.</param>
/// <param name="Decides">The day they would answer an application made today.</param>
/// <param name="TurnedDownUntil">Set while a club that turned you down will not read you again.</param>
/// <param name="Opened">The day the job fell open.</param>
/// <param name="BetterFrom">For a close call against you: the first day an application would lean your way.</param>
public sealed record VacancyView(long ClubId, string Club, string? Competition, string? Nation, string Reason,
                                 string Closes, int Reputation, bool Within, bool Talking, string Kind = "club",
                                 string Confederation = "",
                                 string Verdict = "no", string? Read = null,
                                 IReadOnlyList<CareerGame.JobFactor>? Factors = null,
                                 string? Decides = null, string? TurnedDownUntil = null,
                                 string? Opened = null, string? BetterFrom = null,
                                 string? Need = null, string? NeedTitle = null, string? Wants = null,
                                 IReadOnlyList<CareerGame.ShortlistEntry>? Shortlist = null, long? Interview = null);

/// <param name="Kind">application (you asked them) or approach (they asked you).</param>
/// <param name="By">The day they answer, for an application; the day it is off the table, for an offer.</param>
/// <param name="Job">"club" or "nation".</param>
/// <param name="Place">The club's place in its league this season, when it has played enough to have one.</param>
/// <param name="Status">"open" while you talk; "rejected" for an application turned down, whose By is then the day they will read you again.</param>
public sealed record JobOfferView(long Id, long ClubId, string Club, string? Competition, string Kind, string Date,
                                  string By, int Reputation, string? Note, string Job = "club",
                                  int? Place = null, string Status = "open");

/// <param name="Why">How the spell ended: resigned, sacked, left for another club; empty while it goes on.</param>
public sealed record SpellView(string Club, string Started, string? Ended, string Why, SpellRecord Record,
                               string Kind = "club", long ClubId = 0);

/// <summary>
/// A spell's matches. A record and not a tuple: the API's JSON leaves a tuple's fields out, and
/// the manager screen showed every spell as played nothing.
/// </summary>
public sealed record SpellRecord(int Played, int Won, int Drawn, int Lost)
{
    public static implicit operator SpellRecord((int Played, int Won, int Drawn, int Lost) t) => new(t.Played, t.Won, t.Drawn, t.Lost);
}

/// <param name="UnemployedSince">The day you left your last job, while you are between jobs.</param>
/// <param name="Country">The country you manage as well, if you manage one.</param>
/// <param name="Ceiling">
/// The biggest job that will look at you today: your reputation plus the reach your form has
/// earned you (<see cref="CareerGame.ReachFor"/>).
/// </param>
/// <param name="ClubSize">How big your club's job is, on the job-size scale; with ClubPlace and League, what an offer is set against.</param>
/// <param name="Board">Your board's confidence in you, 0-100.</param>
/// <param name="FormRead">How your side is doing against what its squad promised, as every board reads it today.</param>
/// <param name="RecordRead">What you have won lately and how your name is moving.</param>
/// <param name="Biggest">The biggest job you have held.</param>
/// <param name="Refused">Applications turned down by a club that will not read you again yet.</param>
/// <param name="LookingForClub">Whether clubs may come to you with their jobs; off, only those you told you would listen do.</param>
/// <param name="LookingForNation">The same for countries.</param>
public sealed record JobsView(bool Managing, string? Club, int Reputation, string? UnemployedSince,
                              IReadOnlyList<VacancyView> Vacancies, IReadOnlyList<JobOfferView> Talking,
                              IReadOnlyList<SpellView> Spells, string? Country = null, int Ceiling = 0,
                              long? ClubId = null, int ClubSize = 0, int? ClubPlace = null, string? League = null,
                              int Board = 50, string? FormRead = null, string? RecordRead = null, int Biggest = 0,
                              IReadOnlyList<JobOfferView>? Refused = null,
                              bool LookingForClub = true, bool LookingForNation = true,
                              ManagerContractView? Contract = null);

/// <param name="Window">The international window open today, if one is; null the rest of the year.</param>
/// <param name="Since">The day you took the country.</param>
/// <param name="Picked">The players in the squad for the open window.</param>
/// <param name="Next">The window open now, or the next one to open: what the call-ups are for.</param>
/// <param name="Shape">How many of each line a squad is meant to have.</param>
/// <param name="LastSquad">The squad named for the window before, to start again from.</param>
/// <param name="WindowMatches">The country's matches in that window.</param>
/// <param name="PoolTotal">How many players could be picked at all; the pool is the best of them.</param>
public sealed record CountryView(long Id, string Name, int Rank, double Points, string? Window, string? Since,
                                 RecordView Record,
                                 IReadOnlyList<CareerGame.NationalPlayerView> Pool, IReadOnlyList<long> Picked,
                                 IReadOnlyList<CareerGame.InternationalView> Matches,
                                 CallUpWindowView? Next = null, IReadOnlyList<LabelValue>? Shape = null,
                                 IReadOnlyList<long>? LastSquad = null, string? LastWindow = null, long? MyClubId = null,
                                 IReadOnlyList<CareerGame.InternationalView>? WindowMatches = null, int PoolTotal = 0,
                                 IReadOnlyList<long>? SelectorsPick = null);

/// <summary>Played, won, drawn, lost. A record type rather than a tuple: the JSON writer sends a tuple as {}.</summary>
public sealed record RecordView(int Played, int Won, int Drawn, int Lost);

/// <param name="Open">The squad can be named today.</param>
/// <param name="Locked">The country has played in it, so the squad is fixed.</param>
/// <param name="LocksOn">The day of its first match, when the squad is fixed.</param>
public sealed record CallUpWindowView(string Id, string From, string To, bool Open, bool Locked, string? LocksOn);

/// <summary>You as the football world sees you: no number, but what you did, where it is known and what it says about you.</summary>
/// <param name="Known">Where you are known, best first, then the rest of each continent you worked on.</param>
/// <param name="Labels">What you are known for; the bad ones fade.</param>
/// <param name="Record">Every season and campaign, newest first, against what was asked.</param>
/// <param name="Lately">What the last twelve months changed in how you are seen.</param>
/// <param name="Watching">How many clubs are keeping an eye on you.</param>
public sealed record ManagerView(string Name, string Club, string StartedAt, string Since, IReadOnlyList<SeasonRow> Seasons,
                                 int Played, int Won, int Drawn, int Lost, bool Managing = true,
                                 IReadOnlyList<SpellView>? Spells = null,
                                 IReadOnlyList<CareerGame.KnownView>? Known = null,
                                 IReadOnlyList<CareerGame.ManagerLabel>? Labels = null,
                                 IReadOnlyList<CareerGame.RecordLine>? Record = null,
                                 IReadOnlyList<string>? Lately = null, int Watching = 0,
                                 IReadOnlyList<CareerGame.ManagerHonourView>? Awards = null);

public sealed record HomeView(CareerInfo Career, FixtureView? Next, MatchView? Last, IReadOnlyList<FixtureView> Recent,
                              IReadOnlyList<StandingRow> Table, IReadOnlyList<MessageView> Messages, BoardView? Board, FinanceView? Finances);

/// <param name="Stopped">
/// Why time stopped: "match" (your match is today), "day" (a matchday without you), "news"
/// (something you should act on, such as a contract running out) or "season-end".
/// </param>
/// <param name="Alerts">
/// The warnings raised on the day it stopped — <see cref="CareerGame.Importance.Alert"/> — for the
/// screen to put in front of you. Empty on an ordinary day.
/// </param>
/// <param name="More">It stopped only because it was asked for one day at a time (ContinueStep), and the
/// same Continue goes on from here: the screen shows the day and asks for the next.</param>
/// <param name="Fixture">
/// The match it stopped for, when it stopped for one: the screen opens that match day rather than
/// the fixture list, which is where you would have had to go and find it yourself.
/// </param>
public sealed record ContinueResult(string Date, string Stopped, int Simulated, string Text,
                                    IReadOnlyList<MessageView>? Alerts = null, bool More = false,
                                    long? Fixture = null, IReadOnlyList<MessageView>? News = null);

public sealed record NationChoice(long Id, string Name, string? Code, int Leagues, long Clubs);

public sealed record LeagueChoice(long Id, string Name, string Nation, long Clubs, long NationId = 0, string? NationCode = null);

public sealed record ClubChoice(long Id, string Name, int Players, int Strength, long SquadValue, string Expectation);

/// <summary>
/// The side for one match (CareerGame.TodayXi): Side is how it plays today, the pick or the sheet;
/// SheetXi (by place) and SheetBench are the tactics sheet's, to tell the changes by.
/// </summary>
public sealed record TodayXiView(long FixtureId, bool Nation, bool Picked, bool Started, TacticsView Side,
                                 IReadOnlyList<long?> SheetXi, IReadOnlyList<long> SheetBench);

/// <summary>One of your reserve sides: its name, league, coach, and whether you play its matches yourself.</summary>
public sealed record LowerSideView(long Id, string Name, string? League, string? Coach, bool YouPlay, int Depth, long AboveId);

/// <summary>
/// Moving a man between your sides (docs/b-team-plan.md, part 3): who, from where to where, when
/// he can go, his contract (which stays as it is), the over-age count below, and the coach's word.
/// Blocked says why he cannot go, when he cannot.
/// </summary>
public sealed record SideMoveView(long PlayerId, string Player, string Position, int Age, int Level, long FromId, string From,
                                  long ToId, string To, bool Down, bool UnderAge, bool Now, string When, string Contract,
                                  int OverAge, int OverAgeLimit, string Coach, string Says, string? Blocked);
