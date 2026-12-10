using FootballLifeModing.Api;
using Silk.NET.SDL;

namespace FootballLifeModing.Shell;

public enum PadButton
{
    Up, Down, Left, Right,
    A, B, X, Y,
    LB, RB, LT, RT,
    Start, View,
    PageUp, PageDown,
    /// <summary>The left stick pressed in (LS, L3 on a PlayStation pad): back to the screen before.</summary>
    LS,
}

/// <summary>
/// Reads game controllers through SDL2 (Xbox, PlayStation and generic pads, on macOS and
/// Windows alike) and publishes each press to <see cref="PadEvents"/>, which the UI listens to.
/// Directions, from the D-pad or the left stick, repeat while held; the right stick pages
/// through long lists. SDL is polled on the window's thread (macOS wants its event loop there).
/// </summary>
public sealed unsafe class GamepadService : IDisposable
{
    const short StickThreshold = 16000;
    const short TriggerThreshold = 12000;
    static readonly TimeSpan RepeatDelay = TimeSpan.FromMilliseconds(380);
    static readonly TimeSpan RepeatEvery = TimeSpan.FromMilliseconds(85);

    readonly Sdl? _sdl;
    readonly Timer? _timer;
    readonly PadEvents _events;
    readonly Dictionary<int, nint> _pads = [];
    readonly Dictionary<PadButton, DateTime> _held = [];
    readonly HashSet<PadButton> _axisDown = [];

    /// <param name="onWindowThread">Runs an action on the window's thread.</param>
    public GamepadService(PadEvents events, Action<Action> onWindowThread)
    {
        _events = events;
        try
        {
            _sdl = Sdl.GetApi();
            _sdl.SetHint(Sdl.HintJoystickAllowBackgroundEvents, "1");
            if (_sdl.Init(Sdl.InitGamecontroller) < 0)
            {
                SetStatus("Gamepad unavailable: " + _sdl.GetErrorS());
                _sdl = null;
                return;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            SetStatus("Gamepad unavailable: SDL2 couldn't be loaded");
            _sdl = null;
            return;
        }
        _timer = new Timer(_ => onWindowThread(Poll), null, 100, 16);
    }

    void SetStatus(string s) => _events.Status = s;

    void Poll()
    {
        if (_sdl == null) return;
        Event ev;
        while (_sdl.PollEvent(&ev) != 0)
        {
            switch ((EventType)ev.Type)
            {
                case EventType.Controllerdeviceadded:
                    var pad = _sdl.GameControllerOpen(ev.Cdevice.Which);
                    if (pad != null)
                    {
                        _pads[_sdl.JoystickInstanceID(_sdl.GameControllerGetJoystick(pad))] = (nint)pad;
                        SetStatus("🎮 " + _sdl.GameControllerNameS(pad));
                    }
                    break;
                case EventType.Controllerdeviceremoved:
                    if (_pads.Remove(ev.Cdevice.Which, out var gone)) _sdl.GameControllerClose((GameController*)gone);
                    if (_pads.Count == 0) SetStatus("No gamepad");
                    break;
                case EventType.Controllerbuttondown:
                    if (Map((GameControllerButton)ev.Cbutton.Button) is { } down) Press(down);
                    break;
                case EventType.Controllerbuttonup:
                    if (Map((GameControllerButton)ev.Cbutton.Button) is { } up) _held.Remove(up);
                    break;
                case EventType.Controlleraxismotion:
                    Axis((GameControllerAxis)ev.Caxis.Axis, ev.Caxis.Value);
                    break;
            }
        }

        // directions repeat while held
        var now = DateTime.UtcNow;
        foreach (var (b, next) in _held.ToList())
            if (now >= next)
            {
                _held[b] = now + RepeatEvery;
                Fire(b);
            }
    }

    void Press(PadButton b)
    {
        if (b is PadButton.Up or PadButton.Down or PadButton.Left or PadButton.Right or PadButton.PageUp or PadButton.PageDown)
            _held[b] = DateTime.UtcNow + RepeatDelay;
        Fire(b);
    }

    // the UI drops presses while its window isn't the active one (FL26 may have the pad)
    void Fire(PadButton b) => _events.Publish(b.ToString());

    void Axis(GameControllerAxis axis, short value)
    {
        switch (axis)
        {
            case GameControllerAxis.Leftx:
                Digital(PadButton.Left, value < -StickThreshold);
                Digital(PadButton.Right, value > StickThreshold);
                break;
            case GameControllerAxis.Lefty:
                Digital(PadButton.Up, value < -StickThreshold);
                Digital(PadButton.Down, value > StickThreshold);
                break;
            case GameControllerAxis.Righty:
                Digital(PadButton.PageUp, value < -StickThreshold);
                Digital(PadButton.PageDown, value > StickThreshold);
                break;
            case GameControllerAxis.Triggerleft:
                Digital(PadButton.LT, value > TriggerThreshold);
                break;
            case GameControllerAxis.Triggerright:
                Digital(PadButton.RT, value > TriggerThreshold);
                break;
        }
    }

    /// <summary>Turns an analog axis into a button: pressed when it crosses the threshold, released when it comes back.</summary>
    void Digital(PadButton b, bool on)
    {
        if (on && _axisDown.Add(b)) Press(b);
        else if (!on && _axisDown.Remove(b)) _held.Remove(b);
    }

    static PadButton? Map(GameControllerButton b) => b switch
    {
        GameControllerButton.DpadUp => PadButton.Up,
        GameControllerButton.DpadDown => PadButton.Down,
        GameControllerButton.DpadLeft => PadButton.Left,
        GameControllerButton.DpadRight => PadButton.Right,
        GameControllerButton.A => PadButton.A,
        GameControllerButton.B => PadButton.B,
        GameControllerButton.X => PadButton.X,
        GameControllerButton.Y => PadButton.Y,
        GameControllerButton.Leftshoulder => PadButton.LB,
        GameControllerButton.Rightshoulder => PadButton.RB,
        GameControllerButton.Start => PadButton.Start,
        GameControllerButton.Back => PadButton.View,
        GameControllerButton.Leftstick => PadButton.LS,
        _ => null,
    };

    public void Dispose()
    {
        _timer?.Dispose();
        if (_sdl == null) return;
        foreach (var p in _pads.Values) _sdl.GameControllerClose((GameController*)p);
        _sdl.Quit();
    }
}
