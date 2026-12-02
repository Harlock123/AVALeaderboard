namespace AVALeaderboard.Engine;

/// <summary>
/// The gamepad, read through SDL2 (the keyboard and mouse are handled event by event in the view): left and right aim,
/// up and down change the club, A swings.
/// </summary>
public sealed class InputHandler : IDisposable
{
    private readonly ControllerManager _controller = new();

    public void Update() => _controller.Update();

    public bool IsControllerConnected => _controller.IsConnected;

    /// <summary>The stick or D-pad across, from −1 to 1, for turning the aim smoothly.</summary>
    public float Turn => _controller.DPadLeft ? -1 : _controller.DPadRight ? 1 : Math.Abs(_controller.LeftStickX) < 0.2f ? 0 : _controller.LeftStickX;
    public bool PadUp => _controller.DPadUp || _controller.LeftStickY < -0.5f;
    public bool PadDown => _controller.DPadDown || _controller.LeftStickY > 0.5f;
    public bool PadLeft => _controller.DPadLeft || _controller.LeftStickX < -0.5f;
    public bool PadRight => _controller.DPadRight || _controller.LeftStickX > 0.5f;
    /// <summary>A or the right trigger: swing.</summary>
    public bool PadSwing => _controller.ButtonA || _controller.RightTrigger > 0.5f;
    /// <summary>B: back (on the title).</summary>
    public bool PadBack2 => _controller.ButtonB;
    public bool PadStart => _controller.ButtonStart;
    public bool PadBack => _controller.ButtonBack;

    public void Dispose() => _controller.Dispose();
}
