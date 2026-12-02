using AVALeaderboard.Models;

namespace AVALeaderboard.Engine;

/// <summary>The game's screens: the title and its choices, a round's holes and shots, the leaderboard, and the records.</summary>
public enum GameState { Title, HoleIntro, Address, Swing, Flight, Result, Leaderboard, RoundOver, Paused, EnterInitials, HighScores }

/// <summary>The swing meter's phases: waiting, the backswing (setting power), the downswing (setting the snap).</summary>
public enum MeterPhase { Idle, Back, Down }

/// <summary>Sounds the engine asks for; the host decides how they sound.</summary>
public enum Sfx { Select, Swing, Drive, Iron, Putt, Land, Splash, Sand, Tree, Cup, Applause, Birdie, Bogey, Penalty, RoundOver }

public sealed record Level(string Name, string Blurb, double WindScale, double SnapWindow, double BackSeconds, bool Snap)
{
    public static readonly IReadOnlyList<Level> All =
    [
        new("NOVICE", "NO WIND, NO HOOKS OR SLICES", 0, 0, 1.3, false),
        new("AMATEUR", "WIND, AND A FORGIVING SNAP", 0.7, 0.16, 1.15, true),
        new("PROFESSIONAL", "FULL WIND, A TIGHT SNAP, A QUICK METER", 1, 0.085, 0.95, true),
    ];
}

/// <summary>A golfer: name, ball, and card.</summary>
public sealed class Player
{
    public string Name { get; init; } = "";
    public uint Color { get; init; }
    public bool Computer { get; init; }
    public Vec Ball { get; set; }
    public Surface Lie { get; set; } = Surface.Tee;
    public bool Holed { get; set; }
    public int Strokes { get; set; }
    /// <summary>Strokes on each hole played (0 for not yet).</summary>
    public int[] Card { get; } = new int[18];
    public int Total => Card.Sum();
}

/// <summary>
/// The whole game, with no UI. The player's moves are methods (<see cref="AimBy"/>, <see cref="ChangeClub"/>,
/// <see cref="Press"/>); call <see cref="Update"/> with the elapsed time and draw what it exposes. It runs in fixed 60 Hz
/// steps, so a given seed always plays the same way.
/// </summary>
public sealed partial class GameEngine
{
    public const int MaxStrokes = 10;
    public const double IntroSeconds = 3;
    public const double ResultSeconds = 1.8;
    public const double LeaderboardSeconds = 5;
    public const double TitleIdleSeconds = 20;
    public const double AttractSeconds = 110;
    public const double HighScoreSeconds = 9;
    /// <summary>The downswing runs from the power set down past the snap line to here.</summary>
    public const double MeterBottom = -0.35;
    public const double DownSeconds = 0.7;

    public static readonly uint[] PlayerColors = [0xFFE8E8F0, 0xFFFF6A5A, 0xFF5CB8FF, 0xFFFFD84A];

    private readonly Random _rng;
    private double _accumulator;

    public GameEngine(int seed = 2026, RecordTable? table = null)
    {
        _rng = new Random(seed);
        Records = table ?? RecordTable.Load();
        Course = Course.Get(0);
    }

    public event Action<Sfx>? Sound;
    public bool Silent { get; set; }

    public GameState State { get; private set; } = GameState.Title;
    private GameState _beforePause;
    public double StateTime { get; private set; }
    public RecordTable Records { get; }
    public InitialsEntry? Initials { get; private set; }
    public int NewEntryIndex { get; private set; } = -1;
    /// <summary>The demonstration is playing (a computer golfer, no records).</summary>
    public bool Demo { get; private set; }
    public AttractPilot? Pilot { get; private set; }

    // ----- the title's choices --------------------------------------------------------------------

    public int CourseIndex { get; private set; }
    public int HolesToPlay { get; private set; } = 18;
    public int LevelIndex { get; private set; } = 1;
    public int PlayerCount { get; private set; } = 1;
    /// <summary>The title line under the cursor: course, holes, level, players, start.</summary>
    public int MenuIndex { get; private set; }
    public const int MenuItems = 5;
    public Level Level => Level.All[LevelIndex];

    // ----- the round -----------------------------------------------------------------------------

    public Course Course { get; private set; }
    public List<Player> Players { get; } = [];
    public int HoleIndex { get; private set; }
    public Hole Hole => Course.Holes[HoleIndex];
    public int Turn { get; private set; }
    public Player Current => Players[Turn];
    /// <summary>The wind on this hole at this level.</summary>
    public Vec Wind => Hole.Wind * Level.WindScale;

    /// <summary>Where the player aims: a bearing from the ball, radians (0 is up the course).</summary>
    public double Aim { get; set; }
    public int ClubIndex { get; private set; }
    public Club Club => Club.All[ClubIndex];

    public MeterPhase Meter { get; private set; }
    public double MeterValue { get; private set; }
    public double Power { get; private set; }
    public double Snap { get; private set; }

    public Flight? Flight { get; private set; }
    /// <summary>How far along the flight's path the ball is drawn (in path points).</summary>
    public double FlightPoint { get; private set; }
    public Vec ShotFrom { get; private set; }
    /// <summary>Where the camera looks from, and which way: it stays put while a ball is in the air.</summary>
    public Vec ViewFrom { get; private set; }
    public double ViewBearing { get; private set; }
    /// <summary>Bumped whenever the view moves, so the picture is redrawn only then.</summary>
    public int ViewVersion { get; private set; }

    public string Message { get; private set; } = "";
    public string Message2 { get; private set; } = "";
    public uint MessageColor { get; private set; } = 0xFFF2F2F2;

    private void Play(Sfx s)
    {
        if (!Silent && !Demo) Sound?.Invoke(s);
    }

    public void Update(double dt)
    {
        _accumulator += Math.Min(dt, 0.25);
        while (_accumulator >= Field.Step)
        {
            _accumulator -= Field.Step;
            Step();
        }
    }

    public void Step()
    {
        double dt = Field.Step;
        StateTime += dt;
        if (Demo && Pilot is not null && State is not (GameState.HighScores or GameState.Title)) Pilot.Act(this, dt);
        if (Demo && _demoTime > AttractSeconds && State is GameState.Address or GameState.HoleIntro or GameState.Leaderboard)
        {
            ShowHighScores(-1);
            return;
        }
        _demoTime += dt;
        switch (State)
        {
            case GameState.Title:
                if (StateTime > TitleIdleSeconds) StartDemo();
                break;
            case GameState.HoleIntro:
                if (StateTime > IntroSeconds) BeginHole();
                break;
            case GameState.Swing:
                RunMeter(dt);
                break;
            case GameState.Flight:
                double rate = Club.IsPutter ? 1.0 : 1.7;
                FlightPoint += 60 * dt * rate;
                if (FlightPoint >= Flight!.Path.Count - 1) FinishShot();
                break;
            case GameState.Result:
                if (StateTime > ResultSeconds) NextTurn();
                break;
            case GameState.Leaderboard:
                if (StateTime > LeaderboardSeconds) NextHole();
                break;
            case GameState.RoundOver:
                if (StateTime > 8) EndRound();
                break;
            case GameState.EnterInitials:
                if (Initials is { IsDone: true } done)
                {
                    var best = Leaders().First();
                    int place = Records.Insert(done.Initials, ToPar(best), CourseIndex, HolesToPlay);
                    Records.Save();
                    ShowHighScores(place);
                }
                break;
            case GameState.HighScores:
                if (StateTime > HighScoreSeconds) ReturnToTitle();
                break;
        }
    }

    private double _demoTime;

    private void SetState(GameState s)
    {
        State = s;
        StateTime = 0;
    }

    private void Say(string a, string b = "", uint color = 0xFFF2F2F2)
    {
        Message = a;
        Message2 = b;
        MessageColor = color;
    }

    // ----- the title -----------------------------------------------------------------------------

    public void MenuMove(int delta)
    {
        if (State != GameState.Title) return;
        MenuIndex = (MenuIndex + delta + MenuItems) % MenuItems;
        StateTime = 0;
        Play(Sfx.Select);
    }

    /// <summary>Changes the choice on the title line under the cursor.</summary>
    public void MenuChange(int delta)
    {
        if (State != GameState.Title) return;
        switch (MenuIndex)
        {
            case 0:
                CourseIndex = (CourseIndex + delta + Course.Styles.Count) % Course.Styles.Count;
                Course = Course.Get(CourseIndex);
                break;
            case 1: HolesToPlay = HolesToPlay == 18 ? 9 : 18; break;
            case 2: LevelIndex = (LevelIndex + delta + Level.All.Count) % Level.All.Count; break;
            case 3: PlayerCount = (PlayerCount - 1 + delta + 4) % 4 + 1; break;
            case 4: if (delta > 0) StartRound(); return;
        }
        StateTime = 0;
        Play(Sfx.Select);
    }

    public void SetChoices(int course, int holes, int level, int players)
    {
        CourseIndex = course;
        Course = Course.Get(course);
        HolesToPlay = holes;
        LevelIndex = level;
        PlayerCount = players;
    }

    /// <summary>"Press start": from the title, the tables or the demonstration, a new round.</summary>
    public void PressStart()
    {
        switch (State)
        {
            case GameState.Title:
                StartRound();
                break;
            case GameState.HighScores:
                ReturnToTitle();
                break;
            case GameState.Paused:
                Resume();
                break;
            default:
                if (Demo) ReturnToTitle();
                break;
        }
    }

    public void StartRound()
    {
        Demo = false;
        Pilot = null;
        Players.Clear();
        for (int i = 0; i < PlayerCount; i++)
            Players.Add(new Player { Name = $"PLAYER {i + 1}", Color = PlayerColors[i] });
        BeginRound();
    }

    private void StartDemo()
    {
        Demo = true;
        Pilot = new AttractPilot(_rng.Next()) { Spread = 1 };
        CourseIndex = _rng.Next(Course.Styles.Count);
        Course = Course.Get(CourseIndex);
        HolesToPlay = 18;
        Players.Clear();
        Players.Add(new Player { Name = "AVA", Color = PlayerColors[0], Computer = true });
        Players.Add(new Player { Name = "HAL", Color = PlayerColors[2], Computer = true });
        _demoTime = 0;
        BeginRound();
    }

    private void BeginRound()
    {
        HoleIndex = 0;
        NewEntryIndex = -1;
        foreach (var p in Players) Array.Clear(p.Card);
        StartHole();
    }

    public void ReturnToTitle()
    {
        Demo = false;
        Pilot = null;
        CourseIndex = Math.Clamp(CourseIndex, 0, Course.Styles.Count - 1);
        Course = Course.Get(CourseIndex);
        SetState(GameState.Title);
    }

    private void ShowHighScores(int place)
    {
        Demo = false;
        Pilot = null;
        NewEntryIndex = place;
        SetState(GameState.HighScores);
    }

    public void Pause()
    {
        if (State is GameState.Paused or GameState.Title or GameState.HighScores or GameState.EnterInitials || Demo) return;
        _beforePause = State;
        State = GameState.Paused;
    }

    public void Resume()
    {
        if (State == GameState.Paused) State = _beforePause;
    }

    // ----- holes and turns -----------------------------------------------------------------------

    private void StartHole()
    {
        foreach (var p in Players)
        {
            p.Ball = Hole.Tee;
            p.Lie = Surface.Tee;
            p.Holed = false;
            p.Strokes = 0;
        }
        // The honour: the best score on the last hole tees off first.
        Turn = HoleIndex == 0 ? 0 : Players.IndexOf(Players.OrderBy(p => p.Card[HoleIndex - 1]).ThenBy(p => Players.IndexOf(p)).First());
        SetState(GameState.HoleIntro);
        Say($"HOLE {Hole.Number}", $"PAR {Hole.Par}   {Hole.Yards} YARDS");
    }

    private void BeginHole() => Address();

    /// <summary>Ready to play: the camera behind the ball, aimed at the pin, with the club for the distance.</summary>
    private void Address()
    {
        var p = Current;
        Aim = (Hole.Pin - p.Ball).Bearing;
        ClubIndex = SuggestClub(p.Ball, p.Lie);
        Meter = MeterPhase.Idle;
        MeterValue = 0;
        MoveView();
        SetState(GameState.Address);
        // With more than one golfer, whose turn it is; alone, nothing to say.
        if (Players.Count > 1 || Demo) Say(p.Name, $"STROKE {p.Strokes + 1}");
        else Say("", "");
    }

    private void MoveView()
    {
        ViewFrom = Current.Ball;
        ViewBearing = Aim;
        ViewVersion++;
    }

    /// <summary>The club whose full shot from this lie reaches the pin, or the longest; the putter on the green.</summary>
    public int SuggestClub(Vec ball, Surface lie)
    {
        double d = Vec.Distance(ball, Hole.Pin);
        if (lie == Surface.Green || lie == Surface.Fringe && d < 25) return Club.All.Count - 1;
        int best = lie == Surface.Tee ? 0 : 1;
        for (int i = Club.All.Count - 2; i >= 0; i--)
            if (Club.All[i].CarryFrom(lie) >= d * 0.93) { best = Math.Max(i, lie == Surface.Tee ? 0 : 1); break; }
        return best;
    }

    /// <summary>Turns the aim (radians; negative is left).</summary>
    public void AimBy(double radians)
    {
        if (State != GameState.Address) return;
        Aim += radians;
        ViewBearing = Aim;
        ViewVersion++;
    }

    public void ChangeClub(int delta)
    {
        if (State != GameState.Address) return;
        ClubIndex = Math.Clamp(ClubIndex + delta, 0, Club.All.Count - 1);
        Play(Sfx.Select);
    }

    public void SetClub(int index)
    {
        if (State == GameState.Address) ClubIndex = Math.Clamp(index, 0, Club.All.Count - 1);
    }

    /// <summary>
    /// The swing button. First press starts the backswing; the second sets the power and starts the downswing; the
    /// third, as the marker passes the snap line, sets the snap (early hooks left, late slices right). Novices and
    /// putts swing on the second press.
    /// </summary>
    public void Press()
    {
        switch (State)
        {
            case GameState.Address:
                SetState(GameState.Swing);
                Meter = MeterPhase.Back;
                MeterValue = 0;
                Play(Sfx.Select);
                break;
            case GameState.Swing when Meter == MeterPhase.Back:
                SetPower(MeterValue);
                break;
            case GameState.Swing when Meter == MeterPhase.Down:
                Strike(Math.Clamp(-MeterValue / Level.SnapWindow, -2.5, 2.5));
                break;
            case GameState.HoleIntro:
                BeginHole();
                break;
            case GameState.Result:
                NextTurn();
                break;
            case GameState.Leaderboard:
                NextHole();
                break;
            case GameState.RoundOver:
                EndRound();
                break;
            case GameState.Title or GameState.HighScores:
                PressStart();
                break;
        }
    }

    private void RunMeter(double dt)
    {
        if (Meter == MeterPhase.Back)
        {
            MeterValue += dt / Level.BackSeconds;
            if (MeterValue >= 1) SetPower(1);
        }
        else if (Meter == MeterPhase.Down)
        {
            MeterValue -= dt / DownSeconds;
            if (MeterValue <= MeterBottom) Strike(Math.Clamp(-MeterBottom / Level.SnapWindow, -2.5, 2.5));
        }
    }

    private void SetPower(double power)
    {
        Power = Math.Clamp(power, 0.02, 1);
        MeterValue = Power;
        if (!Level.Snap || Club.IsPutter)
        {
            Strike(0);
            return;
        }
        Meter = MeterPhase.Down;
    }

    private void Strike(double snap)
    {
        Snap = snap;
        Meter = MeterPhase.Idle;
        var p = Current;
        ShotFrom = p.Ball;
        Flight = Physics.Fly(Hole, p.Ball, p.Lie, new Shot(Club, Power, Snap, Aim), Wind);
        p.Strokes++;
        FlightPoint = 0;
        SetState(GameState.Flight);
        Say("", "");
        Play(Club.IsPutter ? Sfx.Putt : ClubIndex <= 2 ? Sfx.Drive : Sfx.Iron);
    }

    /// <summary>The ball has stopped: penalties, a drop, or a ball in the cup.</summary>
    private void FinishShot()
    {
        var p = Current;
        var f = Flight!;
        FlightPoint = f.Path.Count - 1;
        switch (f.Outcome)
        {
            case Outcome.Holed:
                p.Holed = true;
                p.Ball = Hole.Pin;
                int diff = p.Strokes - Hole.Par;
                string name = p.Strokes == 1 ? "HOLE IN ONE!" : diff switch
                {
                    <= -3 => "ALBATROSS!",
                    -2 => "EAGLE!",
                    -1 => "BIRDIE!",
                    0 => "PAR",
                    1 => "BOGEY",
                    2 => "DOUBLE BOGEY",
                    _ => $"{diff} OVER PAR",
                };
                Say(name, $"{p.Name} HOLES OUT IN {p.Strokes}", diff < 0 ? 0xFFFFD84A : diff == 0 ? 0xFF6CF07A : 0xFFFF9A6A);
                Play(Sfx.Cup);
                Play(diff < 0 ? Sfx.Birdie : diff == 0 ? Sfx.Applause : Sfx.Bogey);
                break;
            case Outcome.Water:
                p.Strokes++;
                var drop = f.Drop + (ShotFrom - f.Drop).Normalized * 2;
                if (Hole.At(drop) is Surface.Water or Surface.OutOfBounds) drop = ShotFrom;
                p.Ball = drop;
                p.Lie = Hole.At(drop);
                Say("IN THE WATER", "PENALTY STROKE: DROP WHERE IT WENT IN", 0xFF5CB8FF);
                Play(Sfx.Splash);
                break;
            case Outcome.OutOfBounds:
                p.Strokes++;
                Say("OUT OF BOUNDS", "STROKE AND DISTANCE: PLAY AGAIN", 0xFFFF6A5A);
                Play(Sfx.Penalty);
                break;
            default:
                p.Ball = f.Rest;
                p.Lie = f.Lie;
                double toPin = Vec.Distance(p.Ball, Hole.Pin);
                string where = f.Lie switch
                {
                    Surface.Green => "ON THE GREEN",
                    Surface.Fringe => "ON THE FRINGE",
                    Surface.Fairway => "FAIRWAY",
                    Surface.Rough => "IN THE ROUGH",
                    Surface.Bunker => "IN THE BUNKER",
                    _ => f.Lie.ToString().ToUpperInvariant(),
                };
                string travelled = Club.IsPutter ? $"{Feet(toPin)} FEET TO GO" : $"{Math.Round(Vec.Distance(ShotFrom, f.Rest))} YARDS   {Math.Round(toPin)} TO THE PIN";
                Say(f.HitTree ? "OFF THE TREES!" : where, travelled, f.Lie is Surface.Green or Surface.Fairway ? 0xFF6CF07A : 0xFFFFD84A);
                Play(f.HitTree ? Sfx.Tree : f.Lie == Surface.Bunker ? Sfx.Sand : Sfx.Land);
                break;
        }
        if (!p.Holed && p.Strokes >= MaxStrokes)
        {
            p.Holed = true;
            p.Strokes = MaxStrokes;
            Say("PICKED UP", $"{p.Name} TAKES {MaxStrokes}", 0xFFFF9A6A);
        }
        if (p.Holed) p.Card[HoleIndex] = p.Strokes;
        SetState(GameState.Result);
    }

    public static int Feet(double yards) => Math.Max(1, (int)Math.Round(yards * 3));

    /// <summary>The next to play is the one furthest from the hole; when all are in, the leaderboard.</summary>
    private void NextTurn()
    {
        if (Players.All(p => p.Holed))
        {
            SetState(GameState.Leaderboard);
            Play(Sfx.Applause);
            return;
        }
        Turn = Players.IndexOf(Players.Where(p => !p.Holed).OrderByDescending(p => Vec.Distance(p.Ball, Hole.Pin)).First());
        Address();
    }

    private void NextHole()
    {
        if (HoleIndex + 1 >= HolesToPlay)
        {
            SetState(GameState.RoundOver);
            Play(Sfx.RoundOver);
            return;
        }
        HoleIndex++;
        StartHole();
    }

    private void EndRound()
    {
        if (Demo) { ShowHighScores(-1); return; }
        var best = Leaders().First();
        if (Records.Qualifies(ToPar(best)))
        {
            Initials = new InitialsEntry(Records.LastInitials);
            SetState(GameState.EnterInitials);
            return;
        }
        ShowHighScores(-1);
    }

    /// <summary>Strokes against par over the holes played so far.</summary>
    public int ToPar(Player p) => Enumerable.Range(0, HolesToPlay).Where(i => p.Card[i] > 0).Sum(i => p.Card[i] - Course.Holes[i].Par);

    public int Thru(Player p) => Enumerable.Range(0, HolesToPlay).Count(i => p.Card[i] > 0);

    /// <summary>The players, best first.</summary>
    public List<Player> Leaders() => Players.OrderBy(ToPar).ThenBy(p => Players.IndexOf(p)).ToList();

    // ----- for the tests ------------------------------------------------------------------------

    public void Idle(int steps)
    {
        for (int i = 0; i < steps; i++) Step();
    }

    /// <summary>Puts the current player's ball somewhere (for the tests and screenshots), and addresses it.</summary>
    public void PlaceBall(Vec at)
    {
        Current.Ball = at;
        Current.Lie = Hole.At(at);
        Address();
    }

    /// <summary>Skips to a hole (for the tests and screenshots).</summary>
    public void GoToHole(int index)
    {
        HoleIndex = index;
        StartHole();
        BeginHole();
    }

    /// <summary>Plays a shot directly, with no meter (for the tests).</summary>
    public void Hit(double power, double snap = 0)
    {
        if (State != GameState.Address) return;
        Power = power;
        Strike(snap);
    }

    /// <summary>Runs until the ball comes to rest and the result is shown.</summary>
    public void RunShot(int max = 60 * 60)
    {
        for (int i = 0; i < max && State == GameState.Flight; i++) Step();
    }

    public void SetMessage(string a, string b) => Say(a, b);
}
