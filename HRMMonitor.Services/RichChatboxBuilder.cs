using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HeartixOSC;
using HRMMonitor.Models;

namespace HRMMonitor.Services;

public static class RichChatboxBuilder
{
	private const int CharLimit = 144;

	private sealed record Segment(string Text, int Priority);

	public static string Build(int? bpm, string? trend, int? avg, NowPlayingInfo? nowPlaying, string? status, bool statusEnabled, FeatureSettings s, DateTime? time, WeatherInfo? weather, IpLocationInfo? town, string? lyric, string? devTag = null, int limit = CharLimit, HardwareInfo? hardware = null, IReadOnlyList<VrDeviceStat>? vrStats = null)
	{
		limit = Math.Clamp(limit, 16, CharLimit);
		List<Segment> segments = new List<Segment>();
		if (bpm.HasValue && bpm.Value > 0)
		{
			segments.Add(new Segment(FormatBpm(bpm.Value, trend, avg, s), Priority(s, "HeartRate", 10)));
		}
		if (statusEnabled && !string.IsNullOrWhiteSpace(status))
		{
			segments.Add(new Segment(FormatStatus(status, s), Priority(s, "Status", 15)));
		}
		if (nowPlaying != null && nowPlaying.HasTrack && s.ShowNowPlaying)
		{
			segments.Add(new Segment(FormatNowPlaying(nowPlaying, s), Priority(s, "NowPlaying", 25)));
		}
		if (nowPlaying != null && nowPlaying.HasTrack && s.ShowMusicProgress && nowPlaying.Duration > TimeSpan.Zero)
		{
			segments.Add(new Segment(FormatMusicProgress(nowPlaying, s), Priority(s, "MusicProgress", 27)));
		}
		if (hardware != null && s.SendHardwareSpecs)
		{
			string hardwareLine = HardwareLineBuilder.Build(hardware, s);
			if (!string.IsNullOrWhiteSpace(hardwareLine))
			{
				segments.Add(new Segment(hardwareLine, Priority(s, "HardwareSpecs", 80)));
			}
		}
		if (vrStats != null && s.VrStatsEnabled && s.VrStatsChatbox)
		{
			string vrLine = FormatVrStats(vrStats, s);
			if (!string.IsNullOrWhiteSpace(vrLine))
			{
				segments.Add(new Segment(vrLine, Priority(s, "VrStats", 50)));
			}
		}
		if (!string.IsNullOrWhiteSpace(lyric))
		{
			segments.Add(new Segment(FormatLyric(lyric, s).Truncate(CharLimit), Priority(s, "Lyrics", 22)));
		}
		if (town != null && !string.IsNullOrWhiteSpace(town.City) && s.ShowTown)
		{
			segments.Add(new Segment(FormatTown(town, s).Truncate(64), Priority(s, "Town", 60)));
		}
		if (time.HasValue)
		{
			segments.Add(new Segment(FormatTime(time.Value, s), Priority(s, "Time", 90)));
		}
		if (weather != null && s.ShowWeather)
		{
			segments.Add(new Segment(FormatWeather(weather, s).Truncate(72), Priority(s, "Weather", 85)));
		}
		if (!string.IsNullOrWhiteSpace(devTag))
		{
			segments.Add(new Segment(FormatDevTag(devTag), Priority(s, "DevTag", 5)));
		}
		List<Segment> working = segments.OrderBy(segment => segment.Priority).ToList();
		while (working.Count > 1 && MessageLen(working) > limit)
		{
			int index = 0;
			for (int i = 1; i < working.Count; i++)
			{
				if (working[i].Priority > working[index].Priority)
				{
					index = i;
				}
			}
			working.RemoveAt(index);
		}
		StringBuilder builder = new StringBuilder();
		for (int j = 0; j < working.Count; j++)
		{
			if (j > 0)
			{
				builder.Append('\n');
			}
			builder.Append(working[j].Text);
		}
		string text = builder.ToString();
		if (text.Length > limit)
		{
			text = text.Substring(0, limit);
		}
		return text;
		static int MessageLen(List<Segment> list)
		{
			int num = 0;
			for (int k = 0; k < list.Count; k++)
			{
				num += list[k].Text.Length;
			}
			return num + Math.Max(0, list.Count - 1);
		}
	}

	private static string FormatBpm(int bpm, string? trend, int? avg, FeatureSettings s)
	{
		string icon = (s.UseEmojis ? "♥ " : "");
		string trendText = (string.IsNullOrEmpty(trend) ? "" : (" " + trend));
		string avgText = (avg.HasValue ? $" · {avg.Value} avg" : "");
		if (s.Cyberpunk)
		{
			string label = ((bpm < 120) ? ((bpm < 60) ? "LOW-IDLE" : ((bpm >= 90) ? "ELEVATED" : "STABLE")) : ((bpm >= 150) ? "REDLINE" : "COMBAT-READY"));
			return $"{icon}[BIOMON] PULSE {bpm} BPM :: {label}{trendText}{avgText}";
		}
		return $"{icon}{bpm} bpm{trendText}{avgText}";
	}

	private static string FormatStatus(string status, FeatureSettings s)
	{
		string text = status.Trim();
		string icon = (s.StatusIcon ? "◈ " : "");
		return (icon + text).Trim();
	}

	private static string FormatNowPlaying(NowPlayingInfo nowPlaying, FeatureSettings s)
	{
		string title = nowPlaying.Title ?? "";
		string artist = nowPlaying.Artist ?? "";
		if (s.CleanTitle)
		{
			title = TitleCleaner.Clean(title, artist);
		}
		string text = (string.IsNullOrWhiteSpace(artist) ? title : (artist + " - " + title));
		string icon = (s.UseEmojis ? ((nowPlaying.IsPlaying ? "♪ " : "∥ ")) : "");
		string tag = (s.Cyberpunk ? "[AUDIO] " : "");
		string app = (s.ShowNowPlayingApp ? MediaAppNames.Display(nowPlaying.AppName) : "");
		string appText = ((app.Length == 0) ? "" : " · " + app);
		return icon + tag + text + appText;
	}

	private static string FormatMusicProgress(NowPlayingInfo nowPlaying, FeatureSettings s)
	{
		int width = Math.Clamp(s.MusicProgressWidth, 4, 24);
		TimeSpan position = nowPlaying.Position;
		TimeSpan duration = nowPlaying.Duration;
		if (position < TimeSpan.Zero)
		{
			position = TimeSpan.Zero;
		}
		if (position > duration)
		{
			position = duration;
		}
		int filled = Math.Clamp((int)Math.Round(position.TotalSeconds / duration.TotalSeconds * width), 0, width);
		var (filledChar, emptyChar) = MusicBarChars(s);
		string bar = new string(filledChar, filled) + new string(emptyChar, width - filled);
		string icon = (s.UseEmojis ? (nowPlaying.IsPlaying ? "♪ " : "∥ ") : "");
		string tag = (s.Cyberpunk ? "[PLAY] " : "");
		string time = (s.MusicProgressShowTime ? $" {FormatClock(position)}/{FormatClock(duration)}" : "");
		return $"{icon}{tag}[{bar}]{time}";
	}

	private static (char Filled, char Empty) MusicBarChars(FeatureSettings s)
	{
		string style = (s.MusicProgressStyle ?? "").Trim().ToLowerInvariant();
		return style switch
		{
			"classic" => ('=', '-'), 
			"dots" => ('\u25CF', '\u25CB'), 
			"bars" => ('\u25B0', '\u25B1'), 
			"line" => ('\u2501', '\u2500'), 
			"hearts" => ('\u2665', '\u2661'), 
			"arrows" => ('\u25B6', '\u25B7'), 
			"custom" => (FirstChar(s.MusicProgressCustomFilled, '='), FirstChar(s.MusicProgressCustomEmpty, '-')), 
			_ => ('\u2588', '\u2591'), 
		};
	}

	private static char FirstChar(string? value, char fallback)
	{
		if (string.IsNullOrEmpty(value))
		{
			return fallback;
		}
		return value[0];
	}

	private static string FormatVrStats(IReadOnlyList<VrDeviceStat> stats, FeatureSettings s)
	{
		List<string> list = new List<string>();
		foreach (VrDeviceStat stat in stats)
		{
			bool enabled = VrRoleEnabled(s.VrChatboxRoles, stat.RoleKey, stat.RoleKey == VrStatsRoles.Headset);
			if (!enabled || (!stat.BatteryPercent.HasValue && !stat.IsConnected))
			{
				continue;
			}
			string name = (string.IsNullOrWhiteSpace(stat.DisplayName) ? stat.RoleKey : stat.DisplayName.Trim());
			string battery = (stat.BatteryPercent.HasValue ? $"{stat.BatteryPercent.Value}%" : "connected");
			string charging = ((stat.IsCharging && s.VrStatsShowCharging) ? (s.UseEmojis ? "\u26A1" : "+") : "");
			list.Add($"{name} {battery}{charging}");
		}
		if (list.Count == 0)
		{
			return "";
		}
		string icon = (s.UseEmojis ? "\uD83D\uDD0B " : "");
		string tag = (s.Cyberpunk ? "[VR] " : "VR ");
		return (icon + tag + string.Join(" | ", list)).Truncate(120);
	}

	private static bool VrRoleEnabled(Dictionary<string, bool>? map, string key, bool fallback)
	{
		if (map != null && map.TryGetValue(key, out var value))
		{
			return value;
		}
		return fallback;
	}

	private static string FormatClock(TimeSpan value)
	{
		if (value.TotalHours >= 1.0)
		{
			return $"{(int)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}";
		}
		return $"{(int)value.TotalMinutes}:{value.Seconds:00}";
	}

	private static string FormatTime(DateTime localTime, FeatureSettings s)
	{
		string icon = (s.UseEmojis ? "◐ " : "");
		string text = localTime.ToString("h:mm tt");
		return (s.Cyberpunk ? (icon + "[CHRONO] " + text) : (icon + text));
	}

	private static string FormatWeather(WeatherInfo weather, FeatureSettings s)
	{
		string icon = (s.UseEmojis ? "☀ " : "");
		double value = (s.Fahrenheit ? weather.TempFahrenheit : weather.TempCelsius);
		string unit = (s.Fahrenheit ? "F" : "C");
		string city = ((s.ShowCity && !string.IsNullOrWhiteSpace(weather.City)) ? (" - " + weather.City) : "");
		if (s.Cyberpunk)
		{
			return $"{icon}[ENVSCAN] {value:F0}°{unit} :: {weather.Condition.ToUpperInvariant()}{city}";
		}
		return $"{icon}{value:F0}°{unit} {weather.Condition}{city}";
	}

	private static string FormatTown(IpLocationInfo town, FeatureSettings s)
	{
		string icon = (s.UseEmojis ? "⌂ " : "");
		string tag = (s.Cyberpunk ? "[LOC] " : "");
		string text = (string.IsNullOrWhiteSpace(town.Region) ? town.City : (town.City + " - " + town.Region));
		if (!string.IsNullOrWhiteSpace(town.Zip))
		{
			text = text + " " + town.Zip;
		}
		return (icon + tag + text).Trim();
	}

	private static string FormatDevTag(string devTag)
	{
		return "[DEV] " + devTag.Trim();
	}

	private static int Priority(FeatureSettings s, string key, int fallback)
	{
		if (s.Priorities != null && s.Priorities.TryGetValue(key, out int value))
		{
			return value;
		}
		return fallback;
	}

	private static string FormatLyric(string lyric, FeatureSettings s)
	{
		string icon = ((s.UseEmojis && s.ShowLyricsIcon) ? "♫ " : "");
		string tag = (s.Cyberpunk ? "[LYRIC] " : "");
		return icon + tag + lyric.Trim();
	}

	private static string Truncate(this string text, int budget)
	{
		if (string.IsNullOrEmpty(text) || text.Length <= budget)
		{
			return text;
		}
		return text.Substring(0, Math.Max(0, budget - 1)).TrimEnd() + "…";
	}
}

