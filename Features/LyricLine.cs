using System;

namespace HeartixOSC;

public sealed class LyricLine
{
	public TimeSpan Start { get; }

	public TimeSpan End { get; }

	public string Text { get; }

	public LyricLine(TimeSpan s, TimeSpan e, string t)
	{
		Start = s;
		End = e;
		Text = t;
	}
}
