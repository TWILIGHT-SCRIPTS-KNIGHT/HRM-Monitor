using System;
using System.Collections.Generic;

namespace HRMMonitor.Services;

/// <summary>
/// Turns a Windows media session app id ("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify",
/// "Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "chrome.exe", …) into
/// something readable for the chatbox and Discord presence.
/// </summary>
public static class MediaAppNames
{
	/// <summary>Only for ids whose readable name or capitalisation cannot be derived.</summary>
	private static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["spotify"] = "Spotify",
		["spotifymusic"] = "Spotify",
		["msedge"] = "Edge",
		["applemusic"] = "Apple Music",
		["zunemusic"] = "Media Player",
		["mediaplayer"] = "Media Player",
		["youtubemusic"] = "YouTube Music",
		["amazonmusic"] = "Amazon Music",
		["vlc"] = "VLC",
		["tidal"] = "TIDAL",
		["soundcloud"] = "SoundCloud",
		["foobar2000"] = "foobar2000"
	};

	public static string Display(string? appId)
	{
		if (string.IsNullOrWhiteSpace(appId))
		{
			return "";
		}
		string raw = appId.Trim();
		if (raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
		{
			raw = raw.Substring(0, raw.Length - 4);
		}
		int bang = raw.LastIndexOf('!');
		if (bang >= 0 && bang < raw.Length - 1)
		{
			raw = raw.Substring(bang + 1);
		}
		int underscore = raw.LastIndexOf('_');
		if (underscore > 0)
		{
			raw = raw.Substring(0, underscore);
		}
		int dot = raw.LastIndexOf('.');
		if (dot >= 0 && dot < raw.Length - 1)
		{
			raw = raw.Substring(dot + 1);
		}
		raw = raw.Trim();
		if (raw.Length == 0)
		{
			return "";
		}
		if (Known.TryGetValue(raw, out string? known))
		{
			return known;
		}
		return char.ToUpperInvariant(raw[0]) + raw.Substring(1);
	}
}
