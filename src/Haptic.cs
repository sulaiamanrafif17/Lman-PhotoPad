using System;
using System.Threading;
using System.Runtime.InteropServices;
using Windows.Gaming.Input;

enum Pulse
{
    Delete,
    Undo,
    Last
}

sealed class Rumble
{
    readonly object gate = new object ();
    Timer timer;
    Func<double, double, bool> send;
    int generation;
    void Clear()
    {
        generation++;
        if (timer != null)
        {
            timer.Dispose();
            timer = null;
        }

        if (send != null)
        {
            try
            {
                send(0, 0);
            }
            catch
            {
            }

            send = null;
        }
    }

    public void Stop()
    {
        lock (gate)
            Clear();
    }

    public bool Play(Func<double, double, bool> motor, Pulse pulse)
    {
        lock (gate)
        {
            Clear();
            if (motor == null)
                return false;
            send = motor;
            int token = generation;
            try
            {
                bool success = pulse == Pulse.Delete ? send(.75, .4) : pulse == Pulse.Undo ? send(.30, .55) : send(.46, .48);
                if (!success)
                {
                    Clear();
                    return false;
                }

                int stage = 0;
                // Stop even when the UI is busy loading photos.
                timer = new Timer(_ =>
                {
                    lock (gate)
                    {
                        if (token != generation)
                            return;
                        try
                        {
                            if (pulse == Pulse.Last && stage < 2)
                            {
                                bool gap = stage++ == 0;
                                if (send(gap ? 0 : .46, gap ? 0 : .48))
                                {
                                    timer.Change(gap ? 85 : 95, Timeout.Infinite);
                                    return;
                                }
                            }
                        }
                        catch
                        {
                        }

                        Clear();
                    }
                }, null, pulse == Pulse.Delete ? 235 : pulse == Pulse.Undo ? 115 : 95, Timeout.Infinite);
                return true;
            }
            catch
            {
                Clear();
                return false;
            }
        }
    }
}

partial class PadHub
{
    [StructLayout(LayoutKind.Sequential)]
    struct Motors
    {
        public ushort low, high;
    }

    [DllImport("xinput1_4.dll")]
    static extern uint XInputSetState(uint slot, ref Motors motors);
    public readonly Rumble rumble = new Rumble();
    Func<double, double, bool> Motor(string id)
    {
        if (!choices.ContainsKey(id))
            return null;
        if (id[0] == 'x')
        {
            uint slot = uint.Parse(id.Substring(1));
            return (l, r) =>
            {
                var m = new Motors
                {
                    low = (ushort)(l * 65535),
                    high = (ushort)(r * 65535)
                };
                return XInputSetState(slot, ref m) == 0;
            };
        }

        Gamepad pad;
        if (id[0] == 'g')
            pad = gamepads[id];
        else if (id[0] == 'r')
            pad = Gamepad.FromGameController(rawPads[id]);
        else
            return null;
        if (pad == null)
            return null;
        return (l, r) =>
        {
            pad.Vibration = new GamepadVibration
            {
                LeftMotor = l,
                RightMotor = r
            };
            return true;
        };
    }

    public bool Buzz(string id, Pulse p, bool preview = false)
    {
        if ((!prefs.vibration && !preview) || String.IsNullOrEmpty(id))
            return false;
        try
        {
            return rumble.Play(Motor(id), p);
        }
        catch
        {
            return false;
        }
    }
}
