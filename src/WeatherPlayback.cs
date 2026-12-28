using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class WeatherPlayback : IDisposable
{
    const int SamplesPerBuffer = 1024;
    const int SampleRate = 22050;
    // Under a roof the CC0 tile-roof recording leads and the synthesized patter only adds a little texture.
    // Both beds have the same loudness, so the total stays about where it was (1.0 and 0.8 before).
    const float RoofRainGain = 1.2f, RoofPatterGain = .3f;
    const uint Done = 1;
    readonly short[] rain = Load("rain-bed"), roof = Load("roof-bed"), roofRain = Load("roof-rain");
    internal const int Thunder = 0, Crackle = 1, Crack = 2;
    // One-shot effects. The game thread sets a volume and a start flag; the audio thread owns the positions.
    readonly short[][] effects = { Load("thunder"), Load("crackle"), Load("crack") };
    readonly float[] effectVolume = new float[3];
    readonly int[] effectStart = new int[3], effectAt = new int[3];
    readonly Thread worker;
    volatile bool stop;
    internal volatile float Outside, Shelter;
    internal volatile string Error;
    internal volatile bool OutputReady;

    internal WeatherPlayback()
    {
        for (int i = 0; i < effects.Length; i++) effectAt[i] = effects[i].Length;
        worker = new Thread(Run) { IsBackground = true, Name = "Town Rain audio" };
        worker.Start();
    }

    internal void PlayThunder(float volume) => Play(Thunder, volume);

    internal void Play(int effect, float volume)
    {
        effectVolume[effect] = volume;
        Interlocked.Exchange(ref effectStart[effect], 1);
    }

    static short[] Load(string name)
    {
        using (var stream = typeof(WeatherPlayback).Assembly.GetManifestResourceStream(name))
        using (var reader = new BinaryReader(stream))
        {
            var samples = new short[stream.Length / 2];
            for (int i = 0; i < samples.Length; i++) samples[i] = reader.ReadInt16();
            return samples;
        }
    }

    void Run()
    {
        IntPtr handle = IntPtr.Zero;
        var slots = new IntPtr[4];
        var data = new IntPtr[slots.Length];
        var prepared = new bool[slots.Length];
        int bytes = SamplesPerBuffer * sizeof(short);
        int headerSize = Marshal.SizeOf(typeof(Header));
        try
        {
            var format = new Format { Tag = 1, Channels = 1, SampleRate = SampleRate,
                AverageBytes = SampleRate * 2, Alignment = 2, Bits = 16 };
            Check(waveOutOpen(out handle, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0), "open");
            for (int i = 0; i < slots.Length; i++)
            {
                data[i] = Marshal.AllocHGlobal(bytes);
                slots[i] = Marshal.AllocHGlobal(headerSize);
                Marshal.StructureToPtr(new Header { Data = data[i], Length = (uint)bytes }, slots[i], false);
                Check(waveOutPrepareHeader(handle, slots[i], (uint)headerSize), "prepare");
                prepared[i] = true;
            }
            var mixed = new short[SamplesPerBuffer];
            int r = 0, s = 0, u = 0;
            int slot = 0;
            int queued = 0;
            while (!stop)
            {
                var header = (Header)Marshal.PtrToStructure(slots[slot], typeof(Header));
                if (queued >= slots.Length && (header.Flags & Done) == 0) { Thread.Sleep(5); continue; }
                Mix(mixed, ref r, ref s, ref u);
                Marshal.Copy(mixed, 0, data[slot], mixed.Length);
                Check(waveOutWrite(handle, slots[slot], (uint)headerSize), "play");
                if (queued < slots.Length) queued++;
                OutputReady = true;
                slot = (slot + 1) % slots.Length;
            }
        }
        catch (Exception ex) { Error = ex.Message; }
        finally
        {
            OutputReady = false;
            if (handle != IntPtr.Zero) waveOutReset(handle);
            for (int i = 0; i < slots.Length; i++)
            {
                if (prepared[i]) waveOutUnprepareHeader(handle, slots[i], (uint)headerSize);
                if (slots[i] != IntPtr.Zero) Marshal.FreeHGlobal(slots[i]);
                if (data[i] != IntPtr.Zero) Marshal.FreeHGlobal(data[i]);
            }
            if (handle != IntPtr.Zero) waveOutClose(handle);
        }
    }

    static void Check(uint code, string action)
    {
        if (code != 0) throw new InvalidOperationException("Windows weather audio could not " + action + " (code " + code + ").");
    }



    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format
    {
        public ushort Tag, Channels;
        public uint SampleRate, AverageBytes;
        public ushort Alignment, Bits, ExtraSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr Data;
        public uint Length, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }
    [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr handle, uint device, ref Format format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr handle, IntPtr header, uint size);
    [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr handle);

    public void Dispose() { stop = true; }

    void Mix(short[] mixed, ref int r, ref int s, ref int u)
    {
        for (int e = 0; e < effects.Length; e++)
            if (Interlocked.Exchange(ref effectStart[e], 0) != 0) effectAt[e] = 0;
        float outside = Outside, shelter = Shelter, roofRainVolume = shelter * RoofRainGain;
        float thunderVolume = effectVolume[Thunder], crackleVolume = effectVolume[Crackle], crackVolume = effectVolume[Crack];
        short[] thunder = effects[Thunder], crackle = effects[Crackle], crack = effects[Crack];
        int t = effectAt[Thunder], c = effectAt[Crackle], k = effectAt[Crack];
        for (int i = 0; i < mixed.Length; i++)
        {
            float value = rain[r++] * outside + roof[s++] * shelter * RoofPatterGain +roofRain[u++] * roofRainVolume;
            if (t < thunder.Length) value += thunder[t++] * thunderVolume;
            if (c < crackle.Length) value += crackle[c++] * crackleVolume;
            if (k < crack.Length) value += crack[k++] * crackVolume;
            mixed[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, value));
            if (r == rain.Length) r = 0;
            if (s == roof.Length) s = 0;
            if (u == roofRain.Length) u = 0;
        }
        effectAt[Thunder] = t; effectAt[Crackle] = c; effectAt[Crack] = k;
    }
}
