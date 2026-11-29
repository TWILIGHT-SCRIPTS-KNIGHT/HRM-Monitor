using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace HeartixOSC;

public static class LrcParser
{
	private static readonly Regex TimestampRegex = new Regex("\\[(\\d{1,2}):(\\d{2})(?:[.:](\\d{1,3}))?\\]", RegexOptions.Compiled);

	private static readonly Regex OffsetRegex = new Regex("\\[offset:\\s*([+-]?\\d+)\\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static LyricTrack? Parse(string lrc, string source)
	{
		int result = 0;
		Match match = OffsetRegex.Match(lrc);
		if (match.Success)
		{
			int.TryParse(match.Groups[1].Value, out result);
		}
		List<(TimeSpan, string)> list = new List<(TimeSpan, string)>();
		string[] array = lrc.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (string.IsNullOrWhiteSpace(text) || text.StartsWith("[ti:") || text.StartsWith("[ar:") || text.StartsWith("[al:") || text.StartsWith("[by:") || text.StartsWith("[offset:"))
			{
				continue;
			}
			MatchCollection matchCollection = TimestampRegex.Matches(text);
			if (matchCollection.Count == 0)
			{
				continue;
			}
			int startIndex = matchCollection[matchCollection.Count - 1].Index + matchCollection[matchCollection.Count - 1].Length;
			string text2 = text.Substring(startIndex).Trim();
			if (string.IsNullOrWhiteSpace(text2))
			{
				continue;
			}
			foreach (Match item2 in matchCollection)
			{
				int minutes = int.Parse(item2.Groups[1].Value);
				int seconds = int.Parse(item2.Groups[2].Value);
				int milliseconds = 0;
				if (item2.Groups[3].Success)
				{
					milliseconds = int.Parse(item2.Groups[3].Value.PadRight(3, '0').Substring(0, 3));
				}
				TimeSpan timeSpan = new TimeSpan(0, 0, minutes, seconds, milliseconds) + TimeSpan.FromMilliseconds(result);
				if (timeSpan < TimeSpan.Zero)
				{
					timeSpan = TimeSpan.Zero;
				}
				list.Add((timeSpan, text2));
			}
		}
		if (list.Count == 0)
		{
			return null;
		}
		list.Sort(((TimeSpan at, string text) a, (TimeSpan at, string text) b) => a.at.CompareTo(b.at));
		List<LyricLine> list2 = new List<LyricLine>();
		for (int num = 0; num < list.Count; num++)
		{
			TimeSpan item = list[num].Item1;
			TimeSpan e = ((num + 1 < list.Count) ? list[num + 1].Item1 : (item + TimeSpan.FromSeconds(8.0)));
			list2.Add(new LyricLine(item, e, list[num].Item2));
		}
		return new LyricTrack(list2);
	}
}
