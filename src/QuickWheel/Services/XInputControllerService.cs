using System.Runtime.InteropServices;

namespace QuickWheel.Services;

public sealed class ControllerDirectionEventArgs(double x, double y) : EventArgs
{
    public double X { get; } = x;
    public double Y { get; } = y;
}

public sealed class XInputControllerService : IDisposable
{
    private const ushort LeftShoulder = 0x0100;
    private const ushort RightShoulder = 0x0200;
    private const int LeftThumbDeadZone = 7849;
    private const byte TriggerThreshold = 80;

    private readonly Timer _timer;
    private XInputState _previousState;
    private bool _wasConnected;

    public event EventHandler<ControllerDirectionEventArgs>? DirectionChanged;
    public event EventHandler? ConfirmPressed;
    public event Action<int>? WheelSwitchRequested;

    public XInputControllerService()
    {
        _timer = new Timer(Poll, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start() => _timer.Change(0, 16);

    public void Pulse()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                XInputSetState(0, new XInputVibration { LeftMotorSpeed = 6500, RightMotorSpeed = 9500 });
                await Task.Delay(45);
                XInputSetState(0, new XInputVibration());
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        });
    }

    private void Poll(object? state)
    {
        XInputState current;
        uint result;

        try
        {
            result = XInputGetState(0, out current);
        }
        catch (DllNotFoundException)
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            return;
        }
        catch (EntryPointNotFoundException)
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            return;
        }

        if (result != 0)
        {
            _wasConnected = false;
            return;
        }

        var gamepad = current.Gamepad;
        var x = NormalizeStick(gamepad.LeftThumbX, LeftThumbDeadZone);
        var y = NormalizeStick(gamepad.LeftThumbY, LeftThumbDeadZone);

        if (Math.Sqrt(x * x + y * y) >= 0.32)
        {
            DirectionChanged?.Invoke(this, new ControllerDirectionEventArgs(x, -y));
        }

        if (_wasConnected)
        {
            var previous = _previousState.Gamepad;

            if (gamepad.RightTrigger >= TriggerThreshold &&
                previous.RightTrigger < TriggerThreshold)
            {
                ConfirmPressed?.Invoke(this, EventArgs.Empty);
            }

            var leftNow = (gamepad.Buttons & LeftShoulder) != 0;
            var leftBefore = (previous.Buttons & LeftShoulder) != 0;
            if (leftNow && !leftBefore)
            {
                WheelSwitchRequested?.Invoke(-1);
            }

            var rightNow = (gamepad.Buttons & RightShoulder) != 0;
            var rightBefore = (previous.Buttons & RightShoulder) != 0;
            if (rightNow && !rightBefore)
            {
                WheelSwitchRequested?.Invoke(1);
            }
        }

        _previousState = current;
        _wasConnected = true;
    }

    private static double NormalizeStick(short value, int deadZone)
    {
        var absolute = Math.Abs((int)value);
        if (absolute <= deadZone)
        {
            return 0;
        }

        var sign = Math.Sign(value);
        var normalized = (absolute - deadZone) / (32767d - deadZone);
        return Math.Clamp(normalized * sign, -1, 1);
    }

    public void Dispose()
    {
        _timer.Dispose();
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint userIndex, out XInputState state);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputSetState(uint userIndex, XInputVibration vibration);

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputVibration
    {
        public ushort LeftMotorSpeed;
        public ushort RightMotorSpeed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short LeftThumbX;
        public short LeftThumbY;
        public short RightThumbX;
        public short RightThumbY;
    }
}
