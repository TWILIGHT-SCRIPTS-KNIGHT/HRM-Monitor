using System;

namespace HeartixOSC.Core.Lyrics;

public readonly record struct LyricCursor(LyricCursorKind Kind, int Index, string Text, TimeSpan LineStart, TimeSpan LineEnd)
{
	public TimeSpan LineDuration
	{
		get
		{
			if (!(LineEnd > LineStart))
			{
				return TimeSpan.Zero;
			}
			return LineEnd - LineStart;
		}
	}

	public static readonly LyricCursor None = new LyricCursor(LyricCursorKind.None, -1, "", TimeSpan.Zero, TimeSpan.Zero);
}
