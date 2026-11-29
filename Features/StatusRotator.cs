using System;
using System.Collections.Generic;
using System.Linq;

namespace HeartixOSC;

public sealed class StatusRotator
{
	private readonly List<string> _statuses = new List<string>();

	private readonly List<DateTime> _lastUsed = new List<DateTime>();

	private readonly Random _rng = new Random();

	private int _index;

	public IReadOnlyList<string> Statuses => _statuses;

	public bool RandomMode { get; set; }

	public bool WeightedRandom { get; set; }

	public string? Current
	{
		get
		{
			if (_statuses.Count != 0)
			{
				return _statuses[_index % _statuses.Count];
			}
			return null;
		}
	}

	public void SetStatuses(IEnumerable<string> statuses)
	{
		_statuses.Clear();
		_statuses.AddRange(statuses.Where((string s) => !string.IsNullOrWhiteSpace(s)));
		_lastUsed.Clear();
		_lastUsed.AddRange(Enumerable.Repeat(DateTime.UtcNow, _statuses.Count));
		_index = 0;
	}

	public string? Advance()
	{
		if (_statuses.Count == 0)
		{
			return null;
		}
		if (!RandomMode)
		{
			string result = _statuses[_index % _statuses.Count];
			_lastUsed[_index % _statuses.Count] = DateTime.UtcNow;
			_index = (_index + 1) % _statuses.Count;
			return result;
		}
		if (WeightedRandom && _statuses.Count > 1)
		{
			DateTime utcNow = DateTime.UtcNow;
			double num = double.NegativeInfinity;
			int index = 0;
			for (int i = 0; i < _statuses.Count; i++)
			{
				double num2 = (utcNow - _lastUsed[i]).TotalSeconds * _rng.NextDouble();
				if (num2 > num)
				{
					num = num2;
					index = i;
				}
			}
			_lastUsed[index] = utcNow;
			_index = index;
			return _statuses[index];
		}
		int index2 = _rng.Next(_statuses.Count);
		_lastUsed[index2] = DateTime.UtcNow;
		_index = index2;
		return _statuses[index2];
	}
}
