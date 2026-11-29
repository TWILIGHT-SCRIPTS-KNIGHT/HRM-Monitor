using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HRMMonitor.Models;

namespace HRMMonitor.Services;

/// <summary>
/// Finds the Discord application id without the user typing one.
/// Discord has no public "look up an app by name" endpoint, so the id is resolved
/// from ordered sources instead: the manual override, a file shipped beside the
/// exe, a previously cached value, then the project's own relay.
/// </summary>
public static class DiscordAppIdResolver
{
	private const int MinIdLength = 17;

	private const int CacheSeconds = 86400;

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(6)
	};

	public static async Task<string> ResolveAsync(CancellationToken token)
	{
		AppSettings settings = AppSettings.Instance;
		string manual = (settings.DiscordClientId ?? string.Empty).Trim();
		if (settings.DiscordUseManualAppId && IsId(manual))
		{
			return manual;
		}

		string bundled = ReadBundled();
		if (IsId(bundled))
		{
			return bundled;
		}

		string cached = (settings.DiscordAppIdCache ?? string.Empty).Trim();
		long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		if (IsId(cached) && now - settings.DiscordAppIdCachedAt < CacheSeconds)
		{
			return cached;
		}

		string remote = await FetchAsync(settings.DiscordAppIdUrl, token);
		if (IsId(remote))
		{
			settings.DiscordAppIdCache = remote;
			settings.DiscordAppIdCachedAt = (int)Math.Min(now, int.MaxValue);
			return remote;
		}

		return IsId(cached) ? cached : string.Empty;
	}

	/// <summary>A manual id that is present and usable, so Rich Presence can connect unprompted.</summary>
	public static bool HasManualId(AppSettings settings)
	{
		return settings != null && settings.DiscordUseManualAppId && IsId(settings.DiscordClientId);
	}

	public static bool IsId(string value)
	{
		return !string.IsNullOrWhiteSpace(value) && value.Trim().Length >= MinIdLength;
	}

	private static string ReadBundled()
	{
		try
		{
			string path = Path.Combine(AppContext.BaseDirectory, "discord-app.json");
			if (!File.Exists(path))
			{
				return string.Empty;
			}
			using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
			return document.RootElement.TryGetProperty("app_id", out JsonElement id) ? (id.GetString() ?? string.Empty).Trim() : string.Empty;
		}
		catch (Exception)
		{
			return string.Empty;
		}
	}

	private static async Task<string> FetchAsync(string url, CancellationToken token)
	{
		if (string.IsNullOrWhiteSpace(url))
		{
			return string.Empty;
		}
		try
		{
			using HttpResponseMessage response = await Http.GetAsync(url, token);
			if (!response.IsSuccessStatusCode)
			{
				return string.Empty;
			}
			string body = await response.Content.ReadAsStringAsync(token);
			using JsonDocument document = JsonDocument.Parse(body);
			return document.RootElement.TryGetProperty("app_id", out JsonElement id) ? (id.GetString() ?? string.Empty).Trim() : string.Empty;
		}
		catch (Exception)
		{
			return string.Empty;
		}
	}
}
