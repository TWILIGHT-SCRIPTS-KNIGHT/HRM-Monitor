using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HeartixOSC;

public sealed class LyricsReader
{
	private record CacheEntry(LyricTrack? Track, DateTime At);

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(10.0)
	};

	private readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);

	private readonly object _lock = new object();

	private DateTime _nextAllowed = DateTime.MinValue;

	private DateTime _backoffUntil = DateTime.MinValue;

	private static readonly TimeSpan MinSpacing = TimeSpan.FromMilliseconds(350.0);

	public async Task<LyricTrack?> GetLyricsAsync(string title, string artist, TimeSpan duration = default(TimeSpan), CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return null;
		}
		string text = NormalizeForKey(title);
		string text2 = NormalizeForKey(artist);
		string key = text2 + "|" + text;
		if (duration > TimeSpan.Zero)
		{
			key += $"|{(int)(Math.Round(duration.TotalSeconds / 2.0) * 2.0)}";
		}
		lock (_lock)
		{
			if (_cache.TryGetValue(key, out CacheEntry value))
			{
				if (value.Track == null && DateTime.UtcNow - value.At < TimeSpan.FromHours(24.0))
				{
					return null;
				}
				if (value.Track != null)
				{
					return value.Track;
				}
			}
		}
		if (DateTime.UtcNow < _backoffUntil)
		{
			return null;
		}
		List<string> list = BuildSteps(title, artist, duration);
		foreach (string url in list)
		{
			await RespectSpacingAsync(ct);
			LyricTrack lyricTrack = await TryFetchAsync(url, ct);
			if (lyricTrack != null && lyricTrack.IsSynced)
			{
				lock (_lock)
				{
					if (_cache.Count >= 128)
					{
						EvictOldest();
					}
					_cache[key] = new CacheEntry(lyricTrack, DateTime.UtcNow);
				}
				return lyricTrack;
			}
			if (DateTime.UtcNow < _backoffUntil)
			{
				break;
			}
		}
		lock (_lock)
		{
			if (_cache.Count >= 128)
			{
				EvictOldest();
			}
			_cache[key] = new CacheEntry(null, DateTime.UtcNow);
		}
		return null;
	}

	public static LyricTrack? GetCurrentLine(LyricTrack track, TimeSpan position)
	{
		if (track == null || !track.IsSynced)
		{
			return null;
		}
		return track;
	}

	private static List<string> BuildSteps(string title, string artist, TimeSpan dur)
	{
		List<string> list = new List<string>();
		int num = ((dur > TimeSpan.Zero) ? ((int)Math.Round(dur.TotalSeconds)) : 0);
		Add(Direct(title, artist, num));
		if (num > 0)
		{
			Add(Direct(title, artist, 0));
		}
		Add(Search(title, artist));
		Add(Q(artist + " " + title));
		string text = StripParens(title);
		if (!string.Equals(text, title, StringComparison.OrdinalIgnoreCase) && text.Length > 0)
		{
			Add(Search(text, artist));
			Add(Q(artist + " " + text));
		}
		return list;
		void Add(string u)
		{
			if (!list.Contains(u))
			{
				list.Add(u);
			}
		}
		static string Direct(string t, string a, int d)
		{
			return "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(t) + "&artist_name=" + Uri.EscapeDataString(a) + ((d > 0) ? $"&duration={d}" : "");
		}
		static string Q(string q)
		{
			return "https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q);
		}
		static string Search(string t, string a)
		{
			return "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(t) + "&artist_name=" + Uri.EscapeDataString(a);
		}
	}

	private static string StripParens(string t)
	{
		return Regex.Replace(t, "\\s*[\\(\\[].*?[\\)\\]]\\s*", " ").Trim();
	}

	private static string NormalizeForKey(string s)
	{
		return Regex.Replace((s ?? "").Trim().ToLowerInvariant(), "\\s+", " ");
	}

	private async Task<LyricTrack?> TryFetchAsync(string url, CancellationToken ct)
	{
		_ = 1;
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			req.Headers.TryAddWithoutValidation("User-Agent", "HeartixOSC/1.0 (VRChat chatbox tool; lrclib)");
			req.Headers.TryAddWithoutValidation("Accept", "application/json");
			using HttpResponseMessage resp = await Http.SendAsync(req, ct);
			_nextAllowed = DateTime.UtcNow + MinSpacing;
			if (resp.StatusCode == HttpStatusCode.TooManyRequests || resp.StatusCode == HttpStatusCode.ServiceUnavailable)
			{
				TimeSpan timeSpan = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5.0);
				_backoffUntil = DateTime.UtcNow + timeSpan;
				return null;
			}
			if (!resp.IsSuccessStatusCode)
			{
				return null;
			}
			return ParseResponse(await resp.Content.ReadAsStringAsync(ct));
		}
		catch
		{
			return null;
		}
	}

	private static LyricTrack? ParseResponse(string body)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(body);
		JsonElement rootElement = jsonDocument.RootElement;
		List<JsonElement> list = new List<JsonElement>();
		if (rootElement.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in rootElement.EnumerateArray())
			{
				list.Add(item);
			}
		}
		else if (rootElement.ValueKind == JsonValueKind.Object)
		{
			list.Add(rootElement);
		}
		if (list.Count == 0)
		{
			return null;
		}
		foreach (JsonElement item2 in list)
		{
			if (item2.TryGetProperty("syncedLyrics", out var value) && !string.IsNullOrWhiteSpace(value.GetString()))
			{
				LyricTrack lyricTrack = LrcParser.Parse(value.GetString(), "LRCLIB");
				if (lyricTrack != null && lyricTrack.IsSynced)
				{
					return lyricTrack;
				}
			}
		}
		foreach (JsonElement item3 in list)
		{
			if (!item3.TryGetProperty("plainLyrics", out var value2) || string.IsNullOrWhiteSpace(value2.GetString()))
			{
				continue;
			}
			List<string> list2 = (from s in value2.GetString().Split('\n')
				where !string.IsNullOrWhiteSpace(s)
				select s.Trim()).ToList();
			if (list2.Count > 0)
			{
				return new LyricTrack(list2.Select((string l, int i) => new LyricLine(TimeSpan.FromSeconds(i * 6), TimeSpan.FromSeconds((i + 1) * 6), l)).ToList());
			}
		}
		return null;
	}

	private async Task RespectSpacingAsync(CancellationToken ct)
	{
		DateTime utcNow = DateTime.UtcNow;
		if (utcNow < _nextAllowed)
		{
			await Task.Delay(_nextAllowed - utcNow, ct);
		}
	}

	private void EvictOldest()
	{
		string text = null;
		DateTime dateTime = DateTime.MaxValue;
		foreach (KeyValuePair<string, CacheEntry> item in _cache)
		{
			if (item.Value.At < dateTime)
			{
				dateTime = item.Value.At;
				text = item.Key;
			}
		}
		if (text != null)
		{
			_cache.Remove(text);
		}
	}
}
