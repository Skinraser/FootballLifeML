namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// The people who pay to be there (docs/fans.md).
///
/// <para>
/// A club's gate was a season's takings divided by nineteen, paid out on the day whatever had
/// happened: the same cheque for a derby in a title race as for a dead rubber in February with
/// four straight defeats behind it. Nobody came or stayed away, because there was nobody to come
/// or stay away — the crowd was a line in a spreadsheet.
/// </para>
///
/// <para>
/// This is the fans' side of it. It is kept for <b>your club only</b>, like morale and like the
/// rest of a player's match: the world's clubs keep the flat seasonal gate they always had, and
/// the one ground somebody actually looks at has people in it.
/// </para>
/// </summary>
public static class Fans
{
    /// <summary>
    /// Where confidence sits when nothing has happened. It is the point at which the crowd is
    /// exactly the size the economy always assumed, so a career already running takes the same
    /// money at the gate until something changes.
    /// </summary>
    public const double Settled = 60;

    public const double Least = 0, Most = 100;

    public static double Clamp(double v) => Math.Clamp(v, Least, Most);

    /// <summary>What the supporters make of you, in the words a local paper would use.</summary>
    public static string Word(double confidence) => confidence switch
    {
        >= 85 => "they would carry you out on their shoulders",
        >= 70 => "behind you",
        >= 52 => "patient",
        >= 35 => "restless",
        >= 18 => "turning",
        _ => "they want you out",
    };

    // ---- what moves them ----

    /// <summary>How much of the gap to where a result leaves them they actually travel.</summary>
    const double Pull = 0.22;

    /// <summary>
    /// Where one result leaves them, before the pull: a win is worth more against a better side,
    /// and a beating hurts more from a worse one. A derby is worth double either way — that is
    /// what a derby is.
    /// </summary>
    /// <param name="points">3, 1 or 0.</param>
    /// <param name="yours">Your standing, 0–100.</param>
    /// <param name="theirs">Theirs.</param>
    public static double After(double confidence, int points, int yours, int theirs, bool derby)
    {
        // beating somebody better than you is worth more than beating somebody worse
        var worth = (theirs - yours) / 50.0;
        var move = points switch
        {
            3 => 14 + worth * 10,
            1 => 2 + worth * 6,
            _ => -16 + worth * 10,
        };
        if (derby) move *= 2;
        return Clamp(confidence + move * Pull);
    }

    /// <summary>
    /// And where the table leaves them, read once a week. Supporters forgive a lot if the club is
    /// where it is meant to be, and forgive nothing if it is not.
    /// </summary>
    /// <param name="place">Where you are.</param>
    /// <param name="expected">Where the board said you should be.</param>
    public static double AfterWeek(double confidence, int place, int expected)
    {
        var out_ = expected - place;
        return Clamp(confidence + Math.Clamp(out_ * 1.2, -6, 6) * Pull);
    }

    /// <summary>
    /// A defeat the supporters were not expecting — at home, to a side below you — on top of what
    /// the result cost anyway. Losing at Madrid is a Tuesday; losing at home to the bottom club is
    /// the thing they are still talking about in August.
    /// </summary>
    public static double AfterShock(double confidence, int yours, int theirs, bool atHome)
    {
        var below = yours - theirs;
        if (below < 12) return confidence;
        var move = -(4 + below * 0.18) * (atHome ? 1.6 : 1.0);
        return Clamp(confidence + move * Pull);
    }

    // ---- what they want, which is not what the board wants ----

    /// <summary>Below this the supporters have stopped giving you the benefit of the doubt.</summary>
    public const double Restless = 35;

    /// <summary>And below this they are actively calling for it.</summary>
    public const double WantYouOut = 18;

    /// <summary>
    /// What a crowd adds to a board already wavering. It does not sack anybody on its own — a
    /// board that still backs you is not moved by a bad afternoon's noise — but a board at the
    /// end of its patience and a ground that has turned is a different thing from a board at the
    /// end of its patience and a ground that has not.
    /// </summary>
    /// <returns>Points off the board's confidence, for the purposes of deciding, never stored.</returns>
    public static int Pressure(double confidence) => confidence switch
    {
        >= Restless => 0,
        >= WantYouOut => 3,
        _ => 7,
    };

    // ---- what it costs to put them off ----

    /// <summary>The most a price rise moves them, at double the going rate.</summary>
    const double PriceBite = 22;

    /// <summary>
    /// What charging more than the going rate does to them. Charging less buys a little goodwill
    /// and not much: they notice being gouged far more than being given a discount.
    /// </summary>
    public static double AfterPrice(double confidence, long asked, long going)
    {
        if (going <= 0) return confidence;
        var over = asked / (double)going - 1;
        var move = over > 0 ? -Math.Min(PriceBite, over * PriceBite) : -over * 4;
        return Clamp(confidence + move * Pull);
    }

    // ---- who comes ----

    /// <summary>How full the ground is at the settled point, which is what the economy assumed.</summary>
    public const double Ordinary = ClubFinance.FillRate;

    /// <summary>
    /// How full the ground is for one match.
    ///
    /// <para>
    /// Four things move it and none of them on its own fills or empties a ground: what the
    /// supporters make of you, who is visiting, what you are charging, and whether it is the one
    /// match of the season they would not miss. A sell-out is a sell-out — the ground cannot hold
    /// more than it holds — and even at their angriest some of them still come.
    /// </para>
    /// </summary>
    /// <param name="confidence">0–100.</param>
    /// <param name="yours">Your standing.</param>
    /// <param name="visitors">Theirs.</param>
    /// <param name="asked">What you are charging a head.</param>
    /// <param name="going">What a ticket is reckoned to be worth here.</param>
    public static double Fill(double confidence, int yours, int visitors, long asked, long going, bool derby)
    {
        var fill = Ordinary;
        // the mood, anchored at the settled point so that it is EXACTLY 1 there: a career already
        // running has to take the same money at the gate until something actually changes, and a
        // factor that happened to come to 1.04 at 60 would have handed every club a raise for
        // nothing the day this shipped
        fill *= Mood(confidence);
        // who is coming: a big name brings people who do not come every week
        fill *= 1 + Math.Clamp((visitors - yours) / 120.0, -0.06, 0.22);
        if (derby) fill *= 1.25;
        // Even at their angriest some of them still come — but that floor is about the MOOD, and
        // the price is applied after it. Floored together, charging a hundred times the going rate
        // cost you 40% of the crowd and made you rich: a ground empties when nobody can afford it.
        fill = Math.Clamp(fill, 0.22, 1.0) * Price(asked, going);
        return Math.Clamp(fill, 0, 1.0);
    }

    /// <summary>
    /// What charging over the going rate does to the crowd. It has no floor: a ticket nobody can
    /// afford is a ground nobody is in, and there is no price at which a club gets rich off an
    /// empty stadium.
    /// </summary>
    public static double Price(long asked, long going)
    {
        if (going <= 0) return 1;
        var over = asked / (double)going - 1;
        // The square term is what makes gouging a mistake rather than merely rude. With a linear
        // fall-off the takings converge instead of dropping, so charging a hundred times the rate
        // was revenue-neutral and cost you only the fans' goodwill. This way the money peaks about
        // 13% over the going rate and falls away after it: there is a right price, and it is near
        // the going one.
        return over > 0 ? 1 / (1 + over * 0.9 + over * over * 0.35) : Math.Min(1.12, 1 - over * 0.2);
    }

    /// <summary>
    /// What the mood alone does to a gate, either side of the settled point: about a third off at
    /// their angriest, a fifth on at their happiest, and exactly nothing at <see cref="Settled"/>.
    /// </summary>
    public static double Mood(double confidence) =>
        1 + (Clamp(confidence) - Settled) / 100.0 * (confidence >= Settled ? 0.5 : 0.62);

    /// <summary>The crowd itself.</summary>
    public static int Crowd(int capacity, double fill) => (int)Math.Round(Math.Max(0, capacity) * fill);

    // ---- the noise they make ----

    /// <summary>
    /// What is left of the crowd's part of the home edge with nobody in the ground. The
    /// empty-stadium seasons of 2020–21 are the measurement: across 4,844 matches in eleven
    /// countries the home side's edge fell from 0.39 points a match to 0.22 — a little over half
    /// of it stayed, the part that is the pitch, the journey and the bed you slept in. The engine
    /// has some of that already outside the duels (a side at home takes 0.12 points a match more
    /// with no edge in them at all), so the duel edge falls further than the points do: at 0.4 of
    /// it, 0.29 points a match comes down to 0.16 — 55% kept, measured over 12,000 matches.
    /// </summary>
    public const double EmptyGround = 0.4;

    /// <summary>The loudest a ground gets, against a settled one of ordinary size.</summary>
    public const double LoudestGround = 1.15;

    /// <summary>
    /// How much of the home side's edge a crowd gives it, as a multiple of what the engine has
    /// always assumed: exactly 1 at <see cref="Settled"/> with the ordinary crowd in, so every
    /// match already calibrated against real results still is. Fewer of them, or angrier ones,
    /// and it falls toward what an empty ground leaves; a full ground behind you lifts it a little.
    /// </summary>
    /// <param name="fill">How full the ground is, 0–1.</param>
    public static double HomeCrowd(double fill, double confidence)
    {
        var loud = Math.Max(0, fill) / Ordinary * Mood(confidence);
        return Math.Clamp(EmptyGround + (1 - EmptyGround) * loud, EmptyGround, LoudestGround);
    }

    /// <summary>
    /// What the reception at a home match does to the men who played in it, before their own
    /// temperament scales it: a ground behind you sends you home a little taller, one that has
    /// turned sends you home quieter. Small next to the result itself, which is what it should be.
    /// </summary>
    public static double Reception(double confidence) => Math.Clamp((confidence - Settled) / 40, -1, 1) * 0.6;

    /// <summary>What being jeered by your own crowd does to a man's morale, on top of the reception.</summary>
    public const double Jeered = -1.6;

    /// <summary>
    /// What a favourite sold to the derby rival hears when he comes back to the ground he left: the
    /// jeers of his old crowd, which shake him more than the ones a man hears at home. Only his
    /// morale pays; the crowd's own mood was spent the day he was sold.
    /// </summary>
    public const double JeeredOnReturn = -2.4;

    // ---- the people who buy the shirt ----

    /// <summary>
    /// What the mood does to what a sponsor offers: a company is buying the people who look at the
    /// shirt, and a ground that has turned is a worse advertisement than one that sings. Exactly 1
    /// at <see cref="Settled"/>; a seventh off at their angriest, a tenth on at their happiest.
    /// Deals already signed are signed — this reaches only the next offer.
    /// </summary>
    public static double Commercial(double confidence)
    {
        var c = Clamp(confidence);
        return c >= Settled ? 1 + (c - Settled) / (Most - Settled) * 0.10 : 1 - (Settled - c) / Settled * 0.15;
    }

    // ---- what other clubs hear ----

    /// <summary>Whether the crowd you have, or the one you left, is something a club hiring hears about.</summary>
    /// <returns>Points on the job-size scale, and how your assistant would put it; 0 and null when it says nothing.</returns>
    public static (int Points, string? Read) Heard(double confidence, string club, bool left) => Clamp(confidence) switch
    {
        >= 85 => (3, left ? $"The {club} supporters were sorry to see you go — they would have carried you out on their shoulders"
                          : $"The {club} supporters would carry you out on their shoulders"),
        >= 70 => (2, left ? $"You left {club} with the supporters behind you" : $"The {club} supporters are behind you"),
        < WantYouOut => (-3, left ? $"The {club} supporters wanted you out, and everybody saw it" : $"The {club} supporters want you out, and everybody can see it"),
        < Restless => (-2, left ? $"You left {club} with the crowd turned against you" : $"The crowd at {club} has turned against you"),
        _ => (0, null),
    };

    // ---- the ones they care about ----

    /// <summary>How much the supporters think of a player before he is one of theirs.</summary>
    public const double Favourite = 38;

    /// <summary>The most favourites a crowd has at once: a favourite is one of a few, or he is nobody's.</summary>
    public const int MostFavourites = 3;

    /// <summary>
    /// How much the crowd thinks of one of your players, 0 to 100: the years he has given the
    /// club, whether he is one of their own, and whether he is the one they come to watch.
    /// Nothing about it is drawn — it is read off what he has done, where.
    /// </summary>
    /// <param name="seasons">Seasons he has played for the club, this one included.</param>
    /// <param name="academy">Whether he came through the club's own youth side.</param>
    /// <param name="rank">Where he stands in the squad, 1 being the best player in it.</param>
    /// <param name="involved">Goals and assists for the club, this season and last.</param>
    public static double Love(int seasons, bool academy, int rank, int involved)
    {
        var love = Math.Min(8, Math.Max(0, seasons)) * 8.0;
        if (academy) love += 25;
        love += rank switch { 1 => 30, <= 3 => 18, <= 5 => 9, _ => 0 };
        love += Math.Min(20, Math.Max(0, involved));
        return Math.Clamp(love, 0, 100);
    }

    /// <summary>
    /// What letting a favourite go costs, felt the day he leaves rather than eased in like a
    /// result. How loved he was sets it; three things soften it, each of them something the
    /// supporters can see: he asked to go, he is at the end of his best years, or the fee is the
    /// kind they would have taken themselves. Leaving on a free when his contract ran out costs
    /// less than a sale — nobody chose to cash him in — but it is not nothing.
    /// </summary>
    /// <param name="fee">What was paid; 0 when he left on a free.</param>
    /// <param name="value">What he was reckoned to be worth.</param>
    /// <param name="toRival">
    /// He went to the derby rival. That costs more, and no fee makes up for it: the crowd does not
    /// care what the rival paid.
    /// </param>
    public static double AfterDeparture(double confidence, double love, bool askedToGo, int age, long fee, long value, bool free,
                                        bool toRival = false)
    {
        if (love < Favourite) return confidence;
        var hit = (love - 30) * 0.35;
        if (toRival) hit *= RivalSale;
        if (askedToGo) hit *= 0.4;
        hit *= age >= 34 ? 0.4 : age >= 31 ? 0.6 : 1;
        if (!toRival && !free && value > 0 && fee > value * 1.3)
            hit *= Math.Max(0.5, 1 - (fee / (double)value - 1.3) * 0.4);
        if (free) hit *= 0.5;
        return Clamp(confidence - hit);
    }

    /// <summary>How much more a favourite going to the derby rival costs than one going anywhere else.</summary>
    public const double RivalSale = 1.6;

    /// <summary>The assistant's read of what selling him would do, with no number in it.</summary>
    public static string? DepartureRead(double love, bool askedToGo, string? rival = null) => love < Favourite ? null
        : rival != null ? askedToGo
            ? $"He asked to go, but to {rival}? The crowd will not forgive that easily."
            : $"Selling him to {rival} is the one thing the crowd will not forgive."
        : askedToGo ? "The crowd love him, but they know he asked to go. They will be sorry rather than angry."
        : love >= 75 ? "He is the one they come to watch. Selling him will not be forgiven quickly."
        : "The crowd think a lot of him. They will not take this well.";

    // ---- a man coming in ----

    /// <summary>What the supporters can see of a signing, the day he joins.</summary>
    /// <param name="BestInSquad">Better than anybody already in the squad.</param>
    /// <param name="ClubRecord">The most the club has paid since the career began, and a lot by its own standards.</param>
    /// <param name="Returning">He played three seasons or more for the club before, and is back.</param>
    /// <param name="Homecoming">He started at the club and comes home (Wishes.HisClub), though he never played here in the career.</param>
    /// <param name="FromRival">He comes from the derby rival.</param>
    /// <param name="Good">He would be one of the three best in the squad.</param>
    /// <param name="OldOnBigWage">32 or older, on a wage well over what the squad earns.</param>
    /// <param name="Overpaid">The fee is far over what he is reckoned to be worth.</param>
    /// <param name="BelowSquad">He is not as good as the squad he joins.</param>
    public sealed record Signing(bool BestInSquad, bool ClubRecord, bool Returning, bool Homecoming, bool FromRival, bool Good,
                                 bool OldOnBigWage, bool Overpaid, bool BelowSquad);

    /// <summary>A mood under this has stopped being patient: they wanted better, and notice when they do not get it.</summary>
    public const double Patient = 52;

    /// <summary>
    /// What a signing does to them. Most signings do nothing: the crowd only reacts to what it can
    /// see — a star, a record fee, one of theirs coming back, a man taken from the rival — or to
    /// what looks like money thrown away. At most about a win's worth either way, felt through the
    /// same pull as everything else, so nothing is a cliff.
    /// </summary>
    /// <returns>Where it leaves them, and what they make of it in words; null words when they make nothing of it.</returns>
    public static (double After, string? Read) OnSigning(double confidence, Signing s, string? rival = null)
    {
        var move = 0.0;
        var good = new List<string>();
        var bad = new List<string>();
        if (s.Returning) { move += 12; good.Add("one of theirs is back"); }
        else if (s.Homecoming) { move += 6; good.Add("he started here, and wanted to come home"); }
        if (s.BestInSquad) { move += 10; good.Add("he is the best player they have now"); }
        if (s.ClubRecord) { move += 6; good.Add("a club record says the club means it"); }
        if (s.FromRival && s.Good) { move += 8; good.Add($"taking him from {rival ?? "the rival"} is a coup"); }
        if (s.FromRival && !s.Good) { move -= 8; bad.Add($"he comes from {rival ?? "the rival"}, and he is not good enough to make up for it"); }
        if (s.OldOnBigWage) { move -= 5; bad.Add("a lot of money for a man his age"); }
        if (s.Overpaid) { move -= 4; bad.Add("the club paid far too much"); }
        if (s.BelowSquad && confidence < Patient) { move -= 5; bad.Add("they wanted better than this"); }
        if (good.Count == 0 && bad.Count == 0) return (confidence, null);
        move = Math.Clamp(move, -10, 14);

        static string Sentence(List<string> parts) =>
            char.ToUpperInvariant(parts[0][0]) + string.Join("; ", parts)[1..] + ".";
        var read = move > 0
            ? "The supporters like it. " + Sentence(good) + (bad.Count > 0 ? " Not everybody: " + string.Join("; ", bad) + "." : "")
            : move < 0
                ? "The supporters are not convinced. " + Sentence(bad) + (good.Count > 0 ? " Even if " + string.Join("; ", good) + "." : "")
                : "The supporters are split. " + Sentence(good.Concat(bad).ToList());
        return (Clamp(confidence + move * Pull), read);
    }

    // ---- the ones they turn on ----

    /// <summary>The matches a crowd judges a man on: his last six for the club.</summary>
    public const int FormWindow = 6;

    /// <summary>Fewer than this and they have not seen enough of him to turn.</summary>
    public const int FormSeen = 4;

    /// <summary>The most players a crowd is on at once: past that it is the team they are angry with, not a man.</summary>
    public const int MostOnHim = 2;

    /// <summary>
    /// How far below the others in his line he has to fall, over his last six, before his own
    /// supporters get on him. A favourite gets more rope; a big signing gets less, because they
    /// know what was paid for him. A rating's own noise over six matches is about a seventh of a
    /// point, so an ordinary player is only turned on for a real slump, never for a bad afternoon.
    /// </summary>
    public static double Patience(bool favourite, bool bigSigning) =>
        favourite ? 0.85 : bigSigning ? 0.4 : 0.6;

    /// <summary>How far back toward the others he has to come before they leave him alone again.</summary>
    const double ForgivenWithin = 0.25;

    /// <summary>
    /// Whether the crowd is on him after this match. Once they have turned it takes more than one
    /// decent afternoon to bring them round — they come back when he is near the others again,
    /// not the moment he is above the line they turned at.
    /// </summary>
    /// <param name="gap">His average over his last six, less his line's for the club this season.</param>
    /// <param name="already">Whether they were on him before this match.</param>
    public static bool OnHim(double gap, int seen, bool favourite, bool bigSigning, bool already)
    {
        if (seen < FormSeen) return already;
        var patience = Patience(favourite, bigSigning);
        return already ? gap < -(patience - ForgivenWithin) : gap <= -patience;
    }

    // ---- the one match of the season ----
    //
    // Who a club's rivals are is NOT decided here any more, and not decided at all unless the
    // data says so: a derby is another club in the same town (Domain.Places), and a club without
    // one has none. There used to be an invented pairing — the division shuffled by the career's
    // seed — and it was mutual, stable and free, and still wrong: it told you a fixture was the
    // one match of the season when it was nothing of the kind, swung the crowd and the mood
    // double on it, and put it in the papers. A made-up rivalry is worse than no rivalry.
}
