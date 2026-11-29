using System;
using System.Text.RegularExpressions;

namespace HeartixOSC;

public static class TitleCleaner
{
	private static readonly Regex ProductionNoise = new Regex("[\\(\\[\\{]\\s*(official|music|lyric|audio|video|hd|hq|4k|explicit|remaster(ed)?|20\\d{2})\\b[^\\)\\]\\}]*[\\)\\]\\}]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex TrailingOfficial = new Regex("\\s*[-|:]\\s*(official|music|lyric).*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex Featured = new Regex("\\s*\\(?\\s*(feat\\.?|ft\\.?)\\s+[^\\)]*\\)?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex MultiSpace = new Regex("\\s{2,}", RegexOptions.Compiled);

	public static string Clean(string title, string? artist = null)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return "";
		}
		string text = title.Trim();
		text = ProductionNoise.Replace(text, "");
		text = TrailingOfficial.Replace(text, "");
		if (!string.IsNullOrWhiteSpace(artist))
		{
			string prefix = artist.Trim() + " - ";
			if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			{
				text = text.Substring(prefix.Length).Trim();
			}
		}
		text = MultiSpace.Replace(text, " ").Trim();
		return text;
	}

	public static string StripFeatured(string title)
	{
		return Featured.Replace(title, "").Trim();
	}
}
