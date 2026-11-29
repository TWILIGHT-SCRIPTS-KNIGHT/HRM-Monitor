using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HRMShared;

public sealed class ReleaseInfo
{
	public string Version { get; init; } = "";

	public string Tag { get; init; } = "";

	public string PageUrl { get; init; } = "";

	public string ZipUrl { get; init; } = "";

	/// <summary>Direct download for the standalone app asset, empty when the release has none.</summary>
	public string ExeUrl { get; init; } = "";
}

/// <summary>
/// Looks up the newest published build on GitHub. Every source is checked and the highest
/// version wins, so releases can move between repositories without losing the update path.
/// </summary>
public static class ReleaseCheck
{
	public static readonly (string Owner, string Repo)[] Sources =
	{
		("twilightknight869", "Multi-Purpose-HRM-Monitor-For-VRC"),
		("TWILIGHT-SCRIPTS-KNIGHT", "HRM-Monitor")
	};

	/// <summary>Releases page of the repository new builds are published to.</summary>
	public static string LatestPageUrl
	{
		get
		{
			(string owner, string repo) = Sources[^1];
			return $"https://github.com/{owner}/{repo}/releases/latest";
		}
	}

	public static async Task<ReleaseInfo?> LatestAsync(HttpClient http, CancellationToken token = default)
	{
		ReleaseInfo? best = null;
		Version? bestVersion = null;

		foreach ((string owner, string repo) in Sources)
		{
			try
			{
				string url = $"https://api.github.com/repos/{owner}/{repo}/releases/latest";
				using JsonDocument document = JsonDocument.Parse(await http.GetStringAsync(url, token).ConfigureAwait(false));
				JsonElement root = document.RootElement;
				string tag = root.TryGetProperty("tag_name", out JsonElement tagElement) ? (tagElement.GetString() ?? "") : "";
				if (!Version.TryParse(tag.TrimStart('v', 'V'), out Version? parsed))
				{
					continue;
				}
				if (bestVersion != null && parsed <= bestVersion)
				{
					continue;
				}
				bestVersion = parsed;
				best = new ReleaseInfo
				{
					Version = parsed.ToString(3),
					Tag = tag,
					PageUrl = root.TryGetProperty("html_url", out JsonElement page) ? (page.GetString() ?? "") : "",
					ZipUrl = root.TryGetProperty("zipball_url", out JsonElement zip) ? (zip.GetString() ?? "") : "",
					ExeUrl = FindExeUrl(root, owner, repo, tag)
				};
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch
			{
				// Offline or rate limited: the remaining sources may still answer.
			}
		}

		return best;
	}

	private static string FindExeUrl(JsonElement release, string owner, string repo, string tag)
	{
		if (release.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement asset in assets.EnumerateArray())
			{
				string name = asset.TryGetProperty("name", out JsonElement assetName) ? (assetName.GetString() ?? "") : "";
				if (name.Equals("HRMMonitor.exe", StringComparison.OrdinalIgnoreCase)
					&& asset.TryGetProperty("browser_download_url", out JsonElement url))
				{
					return url.GetString() ?? "";
				}
			}
		}
		return $"https://github.com/{owner}/{repo}/releases/download/{tag}/HRMMonitor.exe";
	}

	public static bool IsNewer(string latest, string current)	{
		return Version.TryParse((latest ?? "").TrimStart('v', 'V'), out Version? newer)
			&& Version.TryParse((current ?? "").TrimStart('v', 'V'), out Version? older)
			&& newer > older;
	}
}
