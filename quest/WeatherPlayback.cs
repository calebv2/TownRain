using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class WeatherPlayback : IDisposable
{
	private const int SamplesPerBuffer = 1024;

	private const int SampleRate = 22050;

	private const float RoofRainGain = 1.2f;

	private const float RoofPatterGain = 0.3f;

	private readonly short[] rain = Load("rain-bed");

	private readonly short[] roof = Load("roof-bed");

	private readonly short[] roofRain = Load("roof-rain");

	internal const int Thunder = 0;

	internal const int Crackle = 1;

	internal const int Crack = 2;

	private readonly short[][] effects = new short[3][]
	{
		Load("thunder"),
		Load("crackle"),
		Load("crack")
	};

	private readonly float[] effectVolume = new float[3];

	private readonly int[] effectStart = new int[3];

	private readonly int[] effectAt = new int[3];

	private readonly Thread worker;

	private volatile bool stop;

	internal volatile float Outside;

	internal volatile float Shelter;

	internal volatile string Error;

	internal volatile bool OutputReady;

	private long heard = Environment.TickCount64;

	/// <summary>The weather is still running. Without this the sound goes quiet, so it stops while the headset sleeps.</summary>
	internal void Alive()
	{
		Interlocked.Exchange(ref heard, Environment.TickCount64);
	}

	internal WeatherPlayback()
	{
		for (int i = 0; i < effects.Length; i++)
		{
			effectAt[i] = effects[i].Length;
		}
		worker = new Thread(Run)
		{
			IsBackground = true,
			Name = "Town Rain audio"
		};
		worker.Start();
	}

	internal void PlayThunder(float volume)
	{
		Play(0, volume);
	}

	internal void Play(int effect, float volume)
	{
		effectVolume[effect] = volume;
		Interlocked.Exchange(ref effectStart[effect], 1);
	}

	private static short[] Load(string name)
	{
		using Stream stream = typeof(WeatherPlayback).Assembly.GetManifestResourceStream(name);
		short[] array = new short[stream.Length / 2];
		stream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(array.AsSpan()));
		return array;
	}

	private void Run()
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
			int r = 0, s = 0, u = 0;
			var pinned = GCHandle.Alloc(mixed, GCHandleType.Pinned);
			try
			{
				while (!stop)
				{
					Mix(mixed, ref r, ref s, ref u);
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

	private static void CheckAndroid(int code, string operation)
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

	public void Dispose()
	{
		stop = true;
	}

	private void Mix(short[] mixed, ref int r, ref int s, ref int u)
	{
		for (int i = 0; i < effects.Length; i++)
		{
			if (Interlocked.Exchange(ref effectStart[i], 0) != 0)
			{
				effectAt[i] = 0;
			}
		}
		if (Environment.TickCount64 - Interlocked.Read(ref heard) > 1500)
		{
			Array.Clear(mixed, 0, mixed.Length);
			return;
		}
		float outside = Outside;
		float shelter = Shelter;
		float num = shelter * 1.2f;
		float num2 = effectVolume[0];
		float num3 = effectVolume[1];
		float num4 = effectVolume[2];
		short[] array = effects[0];
		short[] array2 = effects[1];
		short[] array3 = effects[2];
		int num5 = effectAt[0];
		int num6 = effectAt[1];
		int num7 = effectAt[2];
		for (int j = 0; j < mixed.Length; j++)
		{
			float num8 = (float)rain[r++] * outside + (float)roof[s++] * shelter * 0.3f + (float)roofRain[u++] * num;
			if (num5 < array.Length)
			{
				num8 += (float)array[num5++] * num2;
			}
			if (num6 < array2.Length)
			{
				num8 += (float)array2[num6++] * num3;
			}
			if (num7 < array3.Length)
			{
				num8 += (float)array3[num7++] * num4;
			}
			mixed[j] = (short)Math.Max(-32768f, Math.Min(32767f, num8));
			if (r == rain.Length)
			{
				r = 0;
			}
			if (s == roof.Length)
			{
				s = 0;
			}
			if (u == roofRain.Length)
			{
				u = 0;
			}
		}
		effectAt[0] = num5;
		effectAt[1] = num6;
		effectAt[2] = num7;
	}
}
