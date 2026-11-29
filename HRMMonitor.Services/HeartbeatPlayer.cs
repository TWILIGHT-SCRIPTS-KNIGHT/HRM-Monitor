using System;
using System.IO;
using System.Media;
using System.Text;
using System.Windows.Threading;

namespace HRMMonitor.Services;

public class HeartbeatPlayer : IDisposable
{
	private readonly SoundPlayer _player;

	private readonly MemoryStream _wav;

	private readonly DispatcherTimer _timer = new DispatcherTimer();

	private bool _enabled = true;

	private int _lastBpm;

	public bool Enabled
	{
		get
		{
			return _enabled;
		}
		set
		{
			_enabled = value;
			if (!value)
			{
				_timer.Stop();
			}
		}
	}

	public HeartbeatPlayer()
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_000b: Expected Obj, but got Unknown
		_wav = new MemoryStream(GenerateHeartbeatWav());
		_player = new SoundPlayer(_wav);
		_player.Load();
		_timer.Tick += (object? _, EventArgs _) =>
		{
			PlayBeat();
		};
	}

	public void SetBpm(int bpm)
	{
		_lastBpm = bpm;
		if (!_enabled || bpm <= 0)
		{
			_timer.Stop();
			return;
		}
		double value = 60000.0 / (double)bpm;
		_timer.Interval = TimeSpan.FromMilliseconds(value);
		if (!_timer.IsEnabled)
		{
			_timer.Start();
		}
	}

	public void Stop()
	{
		_timer.Stop();
	}

	private void PlayBeat()
	{
		if (!_enabled)
		{
			return;
		}
		try
		{
			_wav.Position = 0L;
			_player.Play();
		}
		catch
		{
		}
	}

	private static byte[] GenerateHeartbeatWav()
	{
		int num = 22050;
		short[] array = new short[num];
		AddThump(array, 44100, 0.0, 0.1, 65.0, 0.8);
		AddThump(array, 44100, 0.18, 0.09, 58.0, 0.55);
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		int num2 = num * 2;
		binaryWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
		binaryWriter.Write(36 + num2);
		binaryWriter.Write(Encoding.ASCII.GetBytes("WAVE"));
		binaryWriter.Write(Encoding.ASCII.GetBytes("fmt "));
		binaryWriter.Write(16);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)1);
		binaryWriter.Write(44100);
		binaryWriter.Write(88200);
		binaryWriter.Write((short)2);
		binaryWriter.Write((short)16);
		binaryWriter.Write(Encoding.ASCII.GetBytes("data"));
		binaryWriter.Write(num2);
		short[] array2 = array;
		foreach (short value in array2)
		{
			binaryWriter.Write(value);
		}
		return memoryStream.ToArray();
	}

	private static void AddThump(short[] buf, int rate, double startSec, double durSec, double freqHz, double amp)
	{
		int num = (int)(startSec * (double)rate);
		int num2 = (int)(durSec * (double)rate);
		for (int i = 0; i < num2 && num + i < buf.Length; i++)
		{
			double num3 = (double)i / (double)rate;
			double num4 = Math.Exp((0.0 - num3) * 30.0);
			int num5 = (int)(Math.Sin(Math.PI * 2.0 * freqHz * num3) * num4 * amp * 32767.0);
			buf[num + i] = (short)Math.Clamp(buf[num + i] + num5, -32768, 32767);
		}
	}

	public void Dispose()
	{
		_timer.Stop();
		_player.Dispose();
		_wav.Dispose();
	}
}
