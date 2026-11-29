using System;
using System.Collections.Generic;
using System.Linq;

namespace HeartixOSC;

public sealed class HeartRateSmoother
{
	private readonly Queue<(DateTime at, int bpm)> _history = new Queue<(DateTime, int)>();

	private readonly int _maxSamples = 12;

	private readonly TimeSpan _window = TimeSpan.FromSeconds(45.0);

	public int? Smoothed
	{
		get
		{
			if (_history.Count == 0)
			{
				return null;
			}
			return (int)Math.Round((from x in _history.TakeLast(Math.Min(5, _history.Count))
				select x.bpm).Average());
		}
	}

	public string TrendArrow
	{
		get
		{
			if (_history.Count < 3)
			{
				return "";
			}
			(DateTime at, int bpm)[] source = _history.ToArray();
			double num = source.Take(3).Average(((DateTime at, int bpm) x) => x.bpm);
			double num2 = source.TakeLast(3).Average(((DateTime at, int bpm) x) => x.bpm) - num;
			if (num2 > 4.0)
			{
				return "↑";
			}
			if (num2 < -4.0)
			{
				return "↓";
			}
			return "→";
		}
	}

	public (int avg, int min, int max)? Stats
	{
		get
		{
			if (_history.Count == 0)
			{
				return null;
			}
			int[] source = _history.Select(((DateTime at, int bpm) x) => x.bpm).ToArray();
			return ((int)source.Average(), source.Min(), source.Max());
		}
	}

	public void Add(int bpm)
	{
		DateTime utcNow = DateTime.UtcNow;
		_history.Enqueue((utcNow, bpm));
		while (_history.Count > _maxSamples)
		{
			_history.Dequeue();
		}
		while (_history.Count > 0 && utcNow - _history.Peek().at > _window)
		{
			_history.Dequeue();
		}
	}

	public void Clear()
	{
		_history.Clear();
	}
}
