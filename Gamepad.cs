using System;
using System.Runtime.InteropServices;

namespace GameDock;

/// <summary>Lettura dei controller Xbox (XInput), con i tasti appena premuti e la ripetizione delle direzioni.</summary>
internal sealed class Gamepad
{
    [Flags]
    public enum Buttons : ushort
    {
        None = 0, Up = 0x1, Down = 0x2, Left = 0x4, Right = 0x8, Start = 0x10, Back = 0x20,
        LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern int XInputGetState(int index, out XInputState state);

    private const short StickThreshold = 16000;
    private const int RepeatDelayMs = 380, RepeatEveryMs = 130;

    private int _slot = -1;
    private DateTime _nextScan = DateTime.MinValue;
    private Buttons _held;
    private Buttons _repeating;
    private DateTime _repeatAt;
    private bool _available = true;

    private readonly DualSense _playStation = new();

    public Gamepad() => _playStation.Start();

    public bool Connected => _slot >= 0 || _playStation.State != null;

    /// <summary>
    /// Tasti premuti da questo controllo (le direzioni tenute premute si ripetono), da un controller Xbox (XInput)
    /// o PlayStation (letto direttamente). None se nessun controller.
    /// </summary>
    public Buttons Poll(out Buttons held)
    {
        held = ReadXInput() | (_playStation.State ?? Buttons.None);

        var pressed = held & ~_held;
        _held = held;

        const Buttons directions = Buttons.Up | Buttons.Down | Buttons.Left | Buttons.Right;
        var dir = held & directions;
        if ((pressed & directions) != 0)
        {
            _repeating = dir;
            _repeatAt = DateTime.Now.AddMilliseconds(RepeatDelayMs);
        }
        else if (dir != Buttons.None && dir == _repeating && DateTime.Now >= _repeatAt)
        {
            pressed |= dir;
            _repeatAt = DateTime.Now.AddMilliseconds(RepeatEveryMs);
        }
        else if (dir == Buttons.None) _repeating = Buttons.None;

        return pressed;
    }

    private Buttons ReadXInput()
    {
        if (!_available) return Buttons.None;
        try
        {
            if (_slot < 0)
            {
                // Cercare controller scollegati è lento: al massimo ogni 2 secondi
                if (DateTime.Now < _nextScan) return Buttons.None;
                _nextScan = DateTime.Now.AddSeconds(2);
                for (int i = 0; i < 4 && _slot < 0; i++)
                    if (XInputGetState(i, out _) == 0) _slot = i;
                if (_slot < 0) return Buttons.None;
            }

            if (XInputGetState(_slot, out var s) != 0)
            {
                _slot = -1;
                return Buttons.None;
            }

            var held = (Buttons)s.Buttons;
            // La levetta sinistra vale come croce direzionale
            if (s.ThumbLX < -StickThreshold) held |= Buttons.Left;
            if (s.ThumbLX > StickThreshold) held |= Buttons.Right;
            if (s.ThumbLY > StickThreshold) held |= Buttons.Up;
            if (s.ThumbLY < -StickThreshold) held |= Buttons.Down;
            return held;
        }
        catch (DllNotFoundException)
        {
            _available = false; // XInput non disponibile
            return Buttons.None;
        }
    }
}