using JetBlackEngineLib.Data.Sound;
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace WorldExplorer;

/// <summary>
/// Plays a <see cref="SoundMix"/> on the computer's sound device, through Windows' own waveOut functions. A thread of its own keeps the device in sound,
/// so what the window does can't make it stutter. It can be used from any thread.
/// </summary>
internal sealed class SoundOutput : IDisposable
{
    /// <summary>What is given to the device at a time: five pieces of a fiftieth of a second. A change is heard a tenth of a second later.</summary>
    private const int Pieces = 5, PieceSamples = SoundMix.Rate / 50, PieceBytes = PieceSamples * 4;

    private const uint AnyDevice = 0xFFFFFFFF, CallbackEvent = 0x00050000, TimeInSamples = 2, TimeInBytes = 4, InQueue = 0x10;

    /// <summary>A device whose count hasn't gone on for this long has gone, in milliseconds.</summary>
    private const int StandsStill = 1500;

    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly IntPtr[] _headers = new IntPtr[Pieces];
    private readonly IntPtr[] _data = new IntPtr[Pieces];
    private readonly short[] _samples = new short[PieceSamples * 2];

    private IntPtr _device;
    private Thread? _thread;
    private bool _plays, _closed, _lost;
    private int _next;
    private long _from, _rendered;
    private long _heard, _heardAt; // the device's own count of samples, and when that last went on
    private SoundMix? _mix;
    private double _volume = 1;

    /// <summary>False when the last <see cref="Play"/> found no sound device. The next one looks again.</summary>
    public bool Works { get; private set; } = true;

    /// <summary>How loud it is, 1 as the game has it.</summary>
    public double Volume
    {
        set
        {
            lock (_gate) _volume = value;
        }
    }

    /// <summary>Plays a mix from a place in it, in seconds. What was played before stops.</summary>
    public void Play(SoundMix mix, double from)
    {
        lock (_gate)
        {
            if (_closed) return;
            if (_lost) CloseDevice(); // it was unplugged: there may be another one now
            if (!Open()) return;
            waveOutReset(_device);
            (_mix, _plays, _next) = (mix, true, 0);
            (_heard, _heardAt) = (-1, Environment.TickCount64);
            _from = _rendered = (long)(Math.Max(0, from) * SoundMix.Rate);
            Feed();
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (!_plays) return;
            _plays = false;
            waveOutReset(_device);
        }
    }

    /// <summary>What is heard now, in seconds of the mix; null when nothing plays.</summary>
    public double? Position
    {
        get
        {
            lock (_gate)
            {
                if (!_plays || _lost) return null;
                var time = new MmTime { Type = TimeInSamples };
                if (waveOutGetPosition(_device, ref time, (uint)Marshal.SizeOf<MmTime>()) != 0) return null;
                var samples = time.Type switch { TimeInSamples => time.Value, TimeInBytes => time.Value / 4, _ => (long?)null };
                if (samples is not { } heard) return null;

                // one that is gone without saying so stands still, and would hold up the picture, which goes by it
                var now = Environment.TickCount64;
                if (heard != _heard) (_heard, _heardAt) = (heard, now);
                else if (now - _heardAt > StandsStill)
                {
                    _lost = true;
                    return null;
                }

                return (_from + heard) / (double)SoundMix.Rate;
            }
        }
    }

    private bool Open()
    {
        if (_device != IntPtr.Zero) return true;
        var format = new WaveFormat
        {
            Tag = 1, Channels = 2, SamplesPerSecond = SoundMix.Rate, BytesPerSecond = SoundMix.Rate * 4, BlockAlign = 4, BitsPerSample = 16
        };
        if (waveOutOpen(out _device, AnyDevice, ref format, _wake.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CallbackEvent) != 0)
        {
            _device = IntPtr.Zero;
            Works = false;
            return false;
        }

        for (var i = 0; i < Pieces; i++)
        {
            _data[i] = Marshal.AllocHGlobal(PieceBytes);
            _headers[i] = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHeader>());
            Marshal.StructureToPtr(new WaveHeader { Data = _data[i], Length = PieceBytes }, _headers[i], false);
            waveOutPrepareHeader(_device, _headers[i], (uint)Marshal.SizeOf<WaveHeader>());
        }

        Works = true;
        if (_thread != null) return true;
        _thread = new Thread(KeepInSound) { IsBackground = true, Name = "Sound", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        return true;
    }

    private void CloseDevice()
    {
        _lost = false;
        if (_device == IntPtr.Zero) return;
        waveOutReset(_device);
        for (var i = 0; i < Pieces; i++)
        {
            waveOutUnprepareHeader(_device, _headers[i], (uint)Marshal.SizeOf<WaveHeader>());
            Marshal.FreeHGlobal(_headers[i]);
            Marshal.FreeHGlobal(_data[i]);
        }

        waveOutClose(_device);
        _device = IntPtr.Zero;
    }

    private void KeepInSound()
    {
        while (true)
        {
            _wake.WaitOne(200);
            lock (_gate)
            {
                if (_closed) return;
                if (_plays && !_lost) Feed();
            }
        }
    }

    /// <summary>Gives the device every piece that it is through with.</summary>
    private void Feed()
    {
        for (var i = 0; i < Pieces; i++)
        {
            var header = _headers[_next];
            if ((Marshal.ReadInt32(header, FlagsAt) & InQueue) != 0) return;
            _mix!.Render(_rendered, _samples, _volume);
            Marshal.Copy(_samples, 0, _data[_next], _samples.Length);
            if (waveOutWrite(_device, header, (uint)Marshal.SizeOf<WaveHeader>()) != 0)
            {
                _lost = true; // the device has gone: the picture goes on by itself
                return;
            }

            _rendered += PieceSamples;
            _next = (_next + 1) % Pieces;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed) return;
            (_closed, _plays) = (true, false);
            _wake.Set();
            CloseDevice();
        }
    }

    // ───────────────────────────── winmm.dll ─────────────────────────────

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint SamplesPerSecond, BytesPerSecond;
        public ushort BlockAlign, BitsPerSample, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public uint Length, Recorded;
        public IntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }

    private static readonly int FlagsAt = (int)Marshal.OffsetOf<WaveHeader>(nameof(WaveHeader.Flags));

    [StructLayout(LayoutKind.Sequential)]
    private struct MmTime
    {
        public uint Type, Value, More;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveOutOpen(out IntPtr device, uint id, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);

    [DllImport("winmm.dll")]
    private static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);

    [DllImport("winmm.dll")]
    private static extern uint waveOutReset(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern uint waveOutClose(IntPtr device);

    [DllImport("winmm.dll")]
    private static extern uint waveOutGetPosition(IntPtr device, ref MmTime time, uint size);
}
