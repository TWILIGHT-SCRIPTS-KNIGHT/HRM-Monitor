using System;
using System.Collections.Generic;
using System.Text;

namespace HeartixOSC.Core.Lyrics;

public static class LyricSegmentFormatter
{
	public const string Ellipsis = "…";

	public const string GapMark = "♪";

	public static string Build(LyricCursor cursor, TimeSpan position, int budget, bool showNoteIcon = true, bool showGapMarker = true, int minimumChars = 12)
	{
		if (budget <= 0)
		{
			return "";
		}
		switch (cursor.Kind)
		{
		case LyricCursorKind.BeforeFirstLine:
		case LyricCursorKind.InstrumentalGap:
		{
			if (!showGapMarker)
			{
				return "";
			}
			string text3 = "♪";
			if (text3.Length > budget)
			{
				return "";
			}
			return text3;
		}
		case LyricCursorKind.Line:
		{
			if (budget < minimumChars)
			{
				return "";
			}
			string text = PrepareLine(cursor.Text);
			if (text.Length == 0)
			{
				return "";
			}
			string text2 = (showNoteIcon ? "♪ " : "");
			int num = budget - text2.Length;
			if (num < 4)
			{
				return "";
			}
			return text2 + Fit(text, num, cursor, position);
		}
		default:
			return "";
		}
	}

	public static string PrepareLine(string? raw)
	{
		return Sanitize(raw);
	}

	public static string Sanitize(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(text.Length);
		foreach (char c in text)
		{
			if (c == '\n' || c == '\r' || c == '\t')
			{
				stringBuilder.Append(' ');
			}
			else
			{
				stringBuilder.Append(c);
			}
		}
		return CollapseSpaces(stringBuilder.ToString()).Trim();
	}

	public static string Fit(string text, int budget, LyricCursor cursor, TimeSpan position)
	{
		if (budget <= 0)
		{
			return "";
		}
		if (text.Length <= budget)
		{
			return text;
		}
		IReadOnlyList<string> readOnlyList = Chunk(text, Math.Max(4, budget - "…".Length * 2));
		if (readOnlyList.Count == 0)
		{
			return "";
		}
		int num = SelectChunk(readOnlyList.Count, cursor, position);
		string text2 = readOnlyList[num];
		string obj = ((num > 0) ? "…" : "");
		string text3 = ((num < readOnlyList.Count - 1) ? "…" : "");
		string text4 = obj + text2 + text3;
		if (text4.Length > budget)
		{
			return text4.Substring(0, budget);
		}
		return text4;
	}

	public static int SelectChunk(int chunkCount, LyricCursor cursor, TimeSpan position)
	{
		if (chunkCount <= 1)
		{
			return 0;
		}
		TimeSpan lineDuration = cursor.LineDuration;
		if (lineDuration <= TimeSpan.Zero || cursor.LineEnd == TimeSpan.MaxValue)
		{
			return 0;
		}
		return Math.Clamp((int)Math.Floor((position - cursor.LineStart).TotalMilliseconds / lineDuration.TotalMilliseconds * (double)chunkCount), 0, chunkCount - 1);
	}

	public static IReadOnlyList<string> Chunk(string text, int size)
	{
		List<string> list = new List<string>();
		if (size <= 0 || text.Length == 0)
		{
			return list;
		}
		StringBuilder stringBuilder = new StringBuilder();
		string[] array = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		foreach (string text2 in array)
		{
			string text3 = ((stringBuilder.Length == 0) ? text2 : (stringBuilder.ToString() + " " + text2));
			if (text3.Length <= size)
			{
				stringBuilder.Clear().Append(text3);
				continue;
			}
			if (stringBuilder.Length > 0)
			{
				list.Add(stringBuilder.ToString());
				stringBuilder.Clear();
			}
			if (text2.Length <= size)
			{
				stringBuilder.Append(text2);
				continue;
			}
			for (int j = 0; j < text2.Length; j += size)
			{
				list.Add(text2.Substring(j, Math.Min(size, text2.Length - j)));
			}
		}
		if (stringBuilder.Length > 0)
		{
			list.Add(stringBuilder.ToString());
		}
		return list;
	}

	private static string CollapseSpaces(string text)
	{
		StringBuilder stringBuilder = new StringBuilder(text.Length);
		bool flag = false;
		foreach (char c in text)
		{
			bool flag2 = c == ' ';
			if (!(flag2 && flag))
			{
				stringBuilder.Append(c);
				flag = flag2;
			}
		}
		return stringBuilder.ToString();
	}
}
