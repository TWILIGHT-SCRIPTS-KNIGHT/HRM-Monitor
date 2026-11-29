using System;
using System.Collections.Generic;

namespace HeartixOSC.Core.Lyrics;

public static class LyricScheduler
{
	public static LyricCursor Resolve(LyricTrack track, TimeSpan position, TimeSpan userOffset, TimeSpan gapThreshold, TimeSpan lineHold)
	{
		if (track == null || track.Lines.Count == 0)
		{
			return LyricCursor.None;
		}
		TimeSpan timeSpan = position + userOffset + track.EmbeddedOffset;
		int num = FindLineIndex(track, timeSpan);
		if (num < 0)
		{
			return new LyricCursor(LyricCursorKind.BeforeFirstLine, -1, "", TimeSpan.Zero, track.Lines[0].Start);
		}
		LyricLine lyricLine = track.Lines[num];
		TimeSpan timeSpan2 = ((num + 1 < track.Lines.Count) ? track.Lines[num + 1].Start : TimeSpan.MaxValue);
		TimeSpan timeSpan3 = timeSpan - lyricLine.Start;
		if (timeSpan2 != TimeSpan.MaxValue && timeSpan2 - lyricLine.Start > gapThreshold && timeSpan3 > lineHold)
		{
			return new LyricCursor(LyricCursorKind.InstrumentalGap, num, "", lyricLine.Start, timeSpan2);
		}
		return new LyricCursor(LyricCursorKind.Line, num, lyricLine.Text, lyricLine.Start, timeSpan2);
	}

	public static int FindLineIndex(LyricTrack track, TimeSpan at)
	{
		IReadOnlyList<LyricLine> lines = track.Lines;
		int num = 0;
		int num2 = lines.Count - 1;
		int result = -1;
		while (num <= num2)
		{
			int num3 = num + (num2 - num) / 2;
			if (lines[num3].Start <= at)
			{
				result = num3;
				num = num3 + 1;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		return result;
	}
}
