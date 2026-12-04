using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class WeatherPlayback : IDisposable
{
    const int SamplesPerBuffer = 1024;
    const int SampleRate = 22050;
    const float RoofRainGain = .8f; // recorded tile-roof rain under the synthesized roof patter
#if !QUEST
    const uint Done = 1;
#endif
    readonly short[] rain = Load("rain-bed"), roof = Load("roof-bed"), roofRain = Load("roof-rain"), thunder = Load("thunder");
    readonly Thread worker;
    volatile bool stop;
    internal volatile float Outside, Shelter;
    internal volatile string Error;
    internal volatile bool OutputReady;
    volatile float rumbleVolume;
    int newThunder;

    internal WeatherPlayback()
    {
        worker = new Thread(Run) { IsBackground = true, Name = "Town Rain audio" };
        worker.Start();
    }

    internal void PlayThunder(float volume)
    {
        rumbleVolume = volume;
        Interlocked.Exchange(ref newThunder, 1);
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

#if QUEST
    void Run()
    {
        IntPtr builder = IntPtr.Zero, stream = IntPtr.Zero;
        try
        {
            CheckAndroid(AAudio_createStreamBuilder(out builder), "create");
            AAudioStreamBuilder_setSampleRate(builder, SampleRate);
            AAudioStreamBuilder_setChannelCount(builder, 1);
            AAudioStreamBuilder_setFormat(builder, 1); // 16-bit PCM
            AAudioStreamBuilder_setBufferCapacityInFrames(builder, 4 * SamplesPerBuffer);
            CheckAndroid(AAudioStreamBuilder_openStream(builder, out stream), "open");
            CheckAndroid(AAudioStream_requestStart(stream), "start");
            var mixed = new short[SamplesPerBuffer];
            int r = 0, s = 0, u = 0, t = thunder.Length;
            var pinned = GCHandle.Alloc(mixed, GCHandleType.Pinned);
            try
            {
                while (!stop)
                {
                    Mix(mixed, ref r, ref s, ref u, ref t);
                    int offset = 0;
                    while (!stop && offset < mixed.Length)
                    {
                        IntPtr samples = IntPtr.Add(pinned.AddrOfPinnedObject(), offset * sizeof(short));
                        int written = AAudioStream_write(stream, samples, mixed.Length - offset, 250000000);
                        CheckAndroid(written, "write");
                        if (written == 0) { Thread.Sleep(5); continue; }
                        offset += written;
                        OutputReady = true;
                    }
                }
            }
            finally { pinned.Free(); }
        }
        catch (Exception ex) { Error = ex.Message; }
        finally
        {
            OutputReady = false;
            if (stream != IntPtr.Zero) { AAudioStream_requestStop(stream); AAudioStream_close(stream); }
            if (builder != IntPtr.Zero) AAudioStreamBuilder_delete(builder);
        }
    }

    static void CheckAndroid(int code, string operation)
    {
        if (code < 0) throw new InvalidOperationException($"Quest weather audio could not {operation} ({code}).");
    }

    [DllImport("libaaudio.so")] static extern int AAudio_createStreamBuilder(out IntPtr builder);
    [DllImport("libaaudio.so")] static extern void AAudioStreamBuilder_setSampleRate(IntPtr builder,int rate);
    [DllImport("libaaudio.so")] static extern void AAudioStreamBuilder_setChannelCount(IntPtr builder,int count);
    [DllImport("libaaudio.so")] static extern void AAudioStreamBuilder_setFormat(IntPtr builder,int format);
    [DllImport("libaaudio.so")] static extern void AAudioStreamBuilder_setBufferCapacityInFrames(IntPtr builder,int frames);
    [DllImport("libaaudio.so")] static extern int AAudioStreamBuilder_openStream(IntPtr builder,out IntPtr stream);
    [DllImport("libaaudio.so")] static extern int AAudioStreamBuilder_delete(IntPtr builder);
    [DllImport("libaaudio.so")] static extern int AAudioStream_requestStart(IntPtr stream);
    [DllImport("libaaudio.so")] static extern int AAudioStream_requestStop(IntPtr stream);
    [DllImport("libaaudio.so")] static extern int AAudioStream_close(IntPtr stream);
    [DllImport("libaaudio.so")] static extern int AAudioStream_write(IntPtr stream,IntPtr samples,int frames,long timeout);
#else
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
            int r = 0, s = 0, u = 0, t = thunder.Length;
            int slot = 0;
            int queued = 0;
            while (!stop)
            {
                var header = (Header)Marshal.PtrToStructure(slots[slot], typeof(Header));
                if (queued >= slots.Length && (header.Flags & Done) == 0) { Thread.Sleep(5); continue; }
                Mix(mixed, ref r, ref s, ref u, ref t);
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
#endif

    public void Dispose() { stop = true; }

    void Mix(short[] mixed, ref int r, ref int s, ref int u, ref int t)
    {
        if (Interlocked.Exchange(ref newThunder, 0) != 0) t = 0;
        float outside = Outside, shelter = Shelter, roofRainVolume = shelter * RoofRainGain, volume = rumbleVolume;
        for (int i = 0; i < mixed.Length; i++)
        {
            float value = rain[r++] * outside + roof[s++] * shelter + roofRain[u++] * roofRainVolume;
            if (t < thunder.Length) value += thunder[t++] * volume;
            mixed[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, value));
            if (r == rain.Length) r = 0;
            if (s == roof.Length) s = 0;
            if (u == roofRain.Length) u = 0;
        }
    }
}
