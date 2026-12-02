using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AVALeaderboard.Engine;

namespace AVALeaderboard.Views;

/// <summary>
/// The screen: a fixed 1024×768 picture scaled to fit the window. The view from behind the golfer fills the top, and
/// the panel below holds the player and hole, the club and swing meter, the wind, and a map of the hole. Runs the
/// engine from a 60 Hz timer and turns the keys, mouse and gamepad into moves.
/// </summary>
public sealed partial class GameCanvas : Control
{
    public const double ScreenWidth = 1024;
    public const double ScreenHeight = 768;
    /// <summary>Aiming speed with a key held, radians a second (Shift turns faster).</summary>
    public const double TurnSpeed = 0.35;

    private readonly DispatcherTimer? _timer;
    private DateTime _last = DateTime.Now;
    private double _clock;
    private readonly HashSet<Key> _held = [];
    private readonly Dictionary<string, bool> _padPrev = [];

    public GameEngine Engine { get; }
    public SoundManager Sound { get; }
    public InputHandler Input { get; } = new();
    /// <summary>The big map of the hole, shown over the view (Tab).</summary>
    public bool ShowMap { get; set; }

    public GameCanvas(bool silent = false) : this(new GameEngine(Environment.TickCount), new SoundManager(silent), startTimer: true) { }

    public GameCanvas(GameEngine engine, SoundManager sound, bool startTimer)
    {
        Engine = engine;
        Sound = sound;
        Engine.Sound += Sound.Play;
        Focusable = true;
        ClipToBounds = true;
        if (startTimer)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += (_, _) => Tick();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer?.Start();
        Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer?.Stop();
        Sound.Dispose();
        Input.Dispose();
    }

    public void Tick()
    {
        var now = DateTime.Now;
        double dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        _clock += dt;
        Input.Update();
        HandlePad();
        // Held keys (or the stick) turn the aim smoothly.
        if (Engine.State == GameState.Address && !Engine.Demo)
        {
            double turn = (_held.Contains(Key.Right) || _held.Contains(Key.D) ? 1 : 0) - (_held.Contains(Key.Left) || _held.Contains(Key.A) ? 1 : 0) + Input.Turn;
            bool fast = _held.Contains(Key.LeftShift) || _held.Contains(Key.RightShift);
            if (turn != 0) Engine.AimBy(Math.Clamp(turn, -1, 1) * TurnSpeed * (fast ? 3 : 1) * (Engine.Club.IsPutter ? 0.4 : 1) * dt);
        }
        Engine.Update(dt);
        InvalidateVisual();
    }

    public void SetClock(double seconds) => _clock = seconds;

    // ----- the gamepad -------------------------------------------------------------------------

    private bool Edge(string name, bool now)
    {
        _padPrev.TryGetValue(name, out bool prev);
        _padPrev[name] = now;
        return now && !prev;
    }

    private void HandlePad()
    {
        var g = Engine;
        var i = Input;
        bool up = Edge("up", i.PadUp), down = Edge("down", i.PadDown), left = Edge("left", i.PadLeft), right = Edge("right", i.PadRight);
        bool swing = Edge("swing", i.PadSwing), b = Edge("b", i.PadBack2), start = Edge("start", i.PadStart), back = Edge("back", i.PadBack);
        switch (g.State)
        {
            case GameState.Title:
                if (up) g.MenuMove(-1);
                if (down) g.MenuMove(1);
                if (left) g.MenuChange(-1);
                if (right) g.MenuChange(1);
                if (swing || start) g.PressStart();
                break;
            case GameState.Paused:
                if (start) g.Resume();
                if (back) (TopLevel.GetTopLevel(this) as Window)?.Close();
                break;
            case GameState.EnterInitials when g.Initials is { } entry:
                if (up) entry.Cycle(1);
                if (down) entry.Cycle(-1);
                if (left) entry.Back();
                if (right) entry.Move(1);
                if (swing || b) entry.Advance();
                if (start) entry.Finish();
                break;
            default:
                if (g.Demo) { if (swing || start) g.PressStart(); break; }
                if (start) { g.Pause(); break; }
                if (up) g.ChangeClub(-1);
                if (down) g.ChangeClub(1);
                if (swing) g.Press();
                break;
        }
    }

    // ----- the keyboard --------------------------------------------------------------------------

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _held.Remove(e.Key);
        if (e.Key == Key.Tab) ShowMap = false;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _held.Clear();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        var g = Engine;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.S && ctrl)
        {
            SaveScreenshot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), $"AVALeaderboard_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png"));
            return;
        }
        if (g.State == GameState.EnterInitials && g.Initials is { } entry)
        {
            InitialsKey(entry, e.Key);
            return;
        }
        if (e.Key == Key.M) { Sound.IsMuted = !Sound.IsMuted; return; }
        _held.Add(e.Key);
        if (e.Key == Key.Tab) { ShowMap = true; return; }
        switch (g.State)
        {
            case GameState.Title:
                switch (e.Key)
                {
                    case Key.Up or Key.W: g.MenuMove(-1); break;
                    case Key.Down or Key.S: g.MenuMove(1); break;
                    case Key.Left or Key.A: g.MenuChange(-1); break;
                    case Key.Right or Key.D: g.MenuChange(1); break;
                    case Key.Enter or Key.Space: g.PressStart(); break;
                    case Key.Escape: (TopLevel.GetTopLevel(this) as Window)?.Close(); break;
                }
                return;
            case GameState.HighScores:
                if (e.Key is Key.Enter or Key.Space) g.PressStart();
                else if (e.Key == Key.Escape) g.ReturnToTitle();
                return;
            case GameState.Paused:
                if (e.Key == Key.Escape) g.ReturnToTitle();
                else g.Resume();
                return;
        }
        if (g.Demo)
        {
            if (e.Key is Key.Enter or Key.Space or Key.Escape) g.PressStart();
            return;
        }
        switch (e.Key)
        {
            case Key.Up or Key.W: g.ChangeClub(-1); break;
            case Key.Down or Key.S: g.ChangeClub(1); break;
            case Key.Space or Key.Enter: g.Press(); break;
            case Key.P or Key.Escape: g.Pause(); break;
        }
    }

    private static void InitialsKey(InitialsEntry entry, Key key)
    {
        switch (key)
        {
            case Key.Up: entry.Cycle(1); break;
            case Key.Down: entry.Cycle(-1); break;
            case Key.Left or Key.Back: entry.Back(); break;
            case Key.Right: entry.Move(1); break;
            case Key.Space: entry.Advance(); break;
            case Key.Enter: entry.Finish(); break;
            case Key.OemPeriod or Key.Decimal: entry.Type('.'); break;
            case >= Key.A and <= Key.Z: entry.Type((char)('A' + (key - Key.A))); break;
            case >= Key.D0 and <= Key.D9: entry.Type((char)('0' + (key - Key.D0))); break;
            case >= Key.NumPad0 and <= Key.NumPad9: entry.Type((char)('0' + (key - Key.NumPad0))); break;
        }
    }

    // ----- the mouse -----------------------------------------------------------------------------

    private Point ToScreen(Point p)
    {
        var (s, ox, oy) = Fit();
        return s <= 0 ? default : new Point((p.X - ox) / s, (p.Y - oy) / s);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (Engine.State == GameState.Address && !Engine.Demo) Engine.ChangeClub(e.Delta.Y > 0 ? -1 : 1);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        Click(ToScreen(e.GetPosition(this)));
    }

    /// <summary>A click: on the title, a choice; on the course, the swing button.</summary>
    public void Click(Point p)
    {
        var g = Engine;
        switch (g.State)
        {
            case GameState.Title:
                for (int i = 0; i < GameEngine.MenuItems; i++)
                    if (MenuRect(i).Contains(p))
                    {
                        while (g.MenuIndex != i) g.MenuMove(1);
                        g.MenuChange(1);
                        return;
                    }
                return;
            case GameState.Paused:
                g.Resume();
                return;
            case GameState.EnterInitials:
                return;
        }
        if (g.Demo) { g.PressStart(); return; }
        if (g.State == GameState.Address && ClubUpRect.Contains(p)) { g.ChangeClub(-1); return; }
        if (g.State == GameState.Address && ClubDownRect.Contains(p)) { g.ChangeClub(1); return; }
        g.Press();
    }

    // ----- screenshots and fitting ---------------------------------------------------------------

    public void SaveScreenshot(string path)
    {
        var size = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size);
        bitmap.Render(this);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }

    private (double Scale, double X, double Y) Fit()
    {
        double s = Math.Min(Bounds.Width / ScreenWidth, Bounds.Height / ScreenHeight);
        return (s, (Bounds.Width - ScreenWidth * s) / 2, (Bounds.Height - ScreenHeight * s) / 2);
    }

    public override void Render(DrawingContext dc)
    {
        dc.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        var (s, ox, oy) = Fit();
        if (s <= 0) return;
        using (dc.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(ox, oy)))
        using (dc.PushClip(new Rect(0, 0, ScreenWidth, ScreenHeight)))
            DrawScreen(dc);
    }
}
