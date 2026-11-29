using System;
using System.Collections.Generic;

namespace HeartixOSC;

public sealed class LyricTrack
{
	public IReadOnlyList<LyricLine> Lines { get; }

	public TimeSpan EmbeddedOffset { get; init; } = TimeSpan.Zero;

	public string ProviderName { get; init; } = "LRCLIB";

	public bool IsSynced => Lines.Count > 0;

	public static LyricTrack Empty => new LyricTrack(Array.Empty<LyricLine>());

	public string StatusText
	{
		get
		{
			if (!IsSynced)
			{
				return "No synced lyrics";
			}
			return $"{Lines.Count} lines";
		}
	}

	public LyricTrack(IReadOnlyList<LyricLine> lines)
	{
		Lines = lines;
	}

	public string? GetLineAt(TimeSpan pos)
	{
		LyricLine lyricLine = null;
		foreach (LyricLine line in Lines)
		{
			if (pos >= line.Start && pos < line.End)
			{
				return line.Text;
			}
			if (pos >= line.Start)
			{
				lyricLine = line;
			}
		}
		return lyricLine?.Text;
	}
}
