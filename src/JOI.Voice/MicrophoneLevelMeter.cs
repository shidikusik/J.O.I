using System.Runtime.InteropServices;

namespace JOI.Voice;

/// <summary>
/// Captures the default microphone via WinMM (waveIn) and publishes a smoothed
/// loudness level (0..1) at ~30 Hz — used to animate the avatar while listening.
/// No audio packages: raw P/Invoke only.
/// </summary>
public sealed class MicrophoneLevelMeter : IDisposable
{
    private const int WimOpen = 0x3BD;
    private const int WimClose = 0x3BF;
    private const int WimData = 0x3C0;
    private const int FormatPcm16Mono16k = 0x00040001; // WAVE_FORMAT_PCM 16kHz 16-bit mono packed as (samples<<16)|format? no — see below

    // WAVEFORMATEX for PCM 16-bit mono 16 kHz:
    // wFormatTag=1, nChannels=1, nSamplesPerSec=16000, nAvgBytesPerSec=32000,
    // nBlockAlign=2, wBitsPerSample=16, cbSize=0
    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormat
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    private delegate void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwUser, IntPtr lpwvhdr, uint dwParam);

    [DllImport("winmm.dll")]
    private static extern int waveInOpen(out IntPtr hwi, uint uDeviceId, ref WaveFormat pwfx,
        WaveInProc dwCallback, IntPtr dwCallbackInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern int waveInStart(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern int waveInReset(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern int waveInClose(IntPtr hwi);

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    private const int BufferMs = 100;
    private const int SampleRate = 16000;
    private const int Channels = 1;
    private const int Bits = 16;

    private IntPtr _handle;
    private GCHandle _selfHandle;
    private WaveInProc? _callback;   // keep alive — prevent GC of the native callback
    private readonly List<IntPtr> _headers = [];
    private readonly object _gate = new();
    private double _level;
    private volatile bool _running;

    /// <summary>Raised on a background thread with the current level 0..1.</summary>
    public event EventHandler<double>? LevelUpdated;

    public bool IsRunning => _running;

    public void Start()
    {
        lock (_gate)
        {
            if (_running) return;
            try
            {
                var format = new WaveFormat
                {
                    wFormatTag = 1, // PCM
                    nChannels = Channels,
                    nSamplesPerSec = SampleRate,
                    nAvgBytesPerSec = SampleRate * Channels * Bits / 8,
                    nBlockAlign = (ushort)(Channels * Bits / 8),
                    wBitsPerSample = Bits,
                    cbSize = 0
                };

                _selfHandle = GCHandle.Alloc(this);
                _callback = Callback;
                var hr = waveInOpen(out _handle, 0, ref format, _callback, GCHandle.ToIntPtr(_selfHandle), 0);
                if (hr != 0 || _handle == IntPtr.Zero)
                {
                    Cleanup();
                    return; // No microphone — level stays 0.
                }

                var bytes = SampleRate * Channels * Bits / 8 * BufferMs / 1000;
                for (var i = 0; i < 3; i++)
                {
                    var data = Marshal.AllocHGlobal(bytes);
                    var hdr = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHdr>());
                    var waveHdr = new WaveHdr
                    {
                        lpData = data,
                        dwBufferLength = (uint)bytes
                    };
                    Marshal.StructureToPtr(waveHdr, hdr, false);
                    waveInPrepareHeader(_handle, hdr, (uint)Marshal.SizeOf<WaveHdr>());
                    waveInAddBuffer(_handle, hdr, (uint)Marshal.SizeOf<WaveHdr>());
                    _headers.Add(hdr);
                }

                waveInStart(_handle);
                _running = true;
            }
            catch
            {
                Cleanup(); // Any failure → silent meter.
            }
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (!_running && _handle == IntPtr.Zero) return;
            Cleanup();
        }
    }

    private static void Callback(IntPtr hwi, uint uMsg, IntPtr dwUser, IntPtr lpwvhdr, uint dwParam)
    {
        if (uMsg != WimData) return;
        var self = GCHandle.FromIntPtr(dwUser).Target as MicrophoneLevelMeter;
        self?.OnBufferFilled(lpwvhdr);
    }

    private void OnBufferFilled(IntPtr headerPtr)
    {
        try
        {
            var hdr = Marshal.PtrToStructure<WaveHdr>(headerPtr);
            if (hdr.dwBytesRecorded >= 2)
            {
                double sum = 0;
                var samples = hdr.dwBytesRecorded / 2;
                for (var i = 0; i + 1 < hdr.dwBytesRecorded; i += 2)
                {
                    var sample = Marshal.ReadInt16(hdr.lpData, i) / 32768.0;
                    sum += sample * sample;
                }
                var rms = Math.Sqrt(sum / Math.Max(1, samples));
                var raw = Math.Min(1.0, rms * 4.0);
                _level = _level * 0.6 + raw * 0.4;
                LevelUpdated?.Invoke(this, _level);
            }

            // Re-queue the buffer for continuous capture.
            if (_running)
            {
                waveInUnprepareHeader(_handle, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
                waveInPrepareHeader(_handle, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
                waveInAddBuffer(_handle, headerPtr, (uint)Marshal.SizeOf<WaveHdr>());
            }
        }
        catch
        {
            // Never throw into the native callback.
        }
    }

    private void Cleanup()
    {
        _running = false;
        if (_handle != IntPtr.Zero)
        {
            try { waveInReset(_handle); } catch { }
            foreach (var hdr in _headers)
            {
                try
                {
                    var waveHdr = Marshal.PtrToStructure<WaveHdr>(hdr);
                    waveInUnprepareHeader(_handle, hdr, (uint)Marshal.SizeOf<WaveHdr>());
                    if (waveHdr.lpData != IntPtr.Zero) Marshal.FreeHGlobal(waveHdr.lpData);
                    Marshal.FreeHGlobal(hdr);
                }
                catch { }
            }
            _headers.Clear();
            try { waveInClose(_handle); } catch { }
            _handle = IntPtr.Zero;
        }
        if (_selfHandle.IsAllocated) _selfHandle.Free();
        _callback = null;
        _level = 0;
    }

    public void Dispose() => Stop();
}
