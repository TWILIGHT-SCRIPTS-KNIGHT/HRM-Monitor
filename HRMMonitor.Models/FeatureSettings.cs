using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace HRMMonitor.Models;

public sealed class FeatureSettings
{
	public bool UseRichLayout { get; set; } = true;

	public bool StatusEnabled { get; set; } = true;

	public string Statuses { get; set; } = "running silent, running deep\nneon flickers, signal holds\njacked in, all systems nominal\nghosting the grid tonight\nchrome warm, mind sharp\nwatching the rain fall in binary\nlow profile, high voltage\noffline soon, don't wait up";

	public bool StatusRandom { get; set; }

	public bool StatusWeighted { get; set; }

	public bool UseEmojis { get; set; } = true;

	public bool Cyberpunk { get; set; } = true;

	public bool StatusIcon { get; set; } = true;

	public bool ShowNowPlaying { get; set; } = true;

	public bool ShowNowPlayingApp { get; set; } = true;

	public bool ShowMusicProgress { get; set; } = true;

	public string MusicProgressStyle { get; set; } = "Blocks";

	public int MusicProgressWidth { get; set; } = 10;

	public bool MusicProgressShowTime { get; set; } = true;

	public string MusicProgressCustomFilled { get; set; } = "";

	public string MusicProgressCustomEmpty { get; set; } = "";

	public bool CleanTitle { get; set; } = true;

	public bool ShowTime { get; set; }

	public bool ShowWeather { get; set; }

	public bool Fahrenheit { get; set; } = true;

	public bool ShowCity { get; set; } = true;

	public bool ShowTown { get; set; }

	public bool UseManualLocation { get; set; }

	public string Zip { get; set; } = "";

	public string State { get; set; } = "";

	public bool ShowLyrics { get; set; }

	public bool ShowLyricsIcon { get; set; } = true;

	public bool ShowTrend { get; set; } = true;

	public bool ShowAverage { get; set; }

	public int StatusRotateSeconds { get; set; } = 15;

	public bool SendHardwareSpecs { get; set; }

	public bool ShowCpuUsage { get; set; } = true;

	public bool ShowCpuTemp { get; set; } = true;

	public bool ShowGpuUsage { get; set; } = true;

	public bool ShowGpuTemp { get; set; } = true;

	public bool ShowGpuPower { get; set; }

	public bool ShowRamUsage { get; set; } = true;

	public bool ShowVramUsage { get; set; } = true;

	public bool ShowMemoryTotals { get; set; } = true;

	public bool ShowCpuName { get; set; } = true;

	public bool ShowGpuName { get; set; } = true;

	public bool ShowBothTempUnits { get; set; }

	public bool ShowWholeNumbers { get; set; } = true;

	public string CpuCustomName { get; set; } = "";

	public string GpuCustomName { get; set; } = "";

	public bool VrStatsEnabled { get; set; }

	public bool VrStatsChatbox { get; set; } = true;

	public bool VrStatsOsc { get; set; }

	public bool VrStatsOscPercent { get; set; }

	public bool VrStatsShowCharging { get; set; } = true;

	public bool VrStatsChargingOsc { get; set; }

	public string VrChargingParam { get; set; } = "/avatar/parameters/VRCharging";

	public Dictionary<string, string> VrDeviceNames { get; set; } = new Dictionary<string, string>();

	public Dictionary<string, string> VrBatteryParams { get; set; } = new Dictionary<string, string>();

	public Dictionary<string, bool> VrShowRoles { get; set; } = new Dictionary<string, bool>();

	public Dictionary<string, bool> VrChatboxRoles { get; set; } = new Dictionary<string, bool>();

	public Dictionary<string, bool> VrOscRoles { get; set; } = new Dictionary<string, bool>();

	public Dictionary<string, int>? Priorities { get; set; }
}

public static class FeatureStore
{
	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private static readonly object Sync = new object();

	public static string FilePath
	{
		get
		{
			string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HRMMonitor");
			return Path.Combine(folder, "extras.json");
		}
	}

	public static FeatureSettings Load()
	{
		lock (Sync)
		{
			try
			{
				if (!File.Exists(FilePath))
				{
					return new FeatureSettings();
				}
				string json = File.ReadAllText(FilePath);
				return JsonSerializer.Deserialize<FeatureSettings>(json, Options) ?? new FeatureSettings();
			}
			catch
			{
				return new FeatureSettings();
			}
		}
	}

	public static void Save(FeatureSettings settings)
	{
		lock (Sync)
		{
			try
			{
				string folder = Path.GetDirectoryName(FilePath) ?? "";
				Directory.CreateDirectory(folder);
				string json = JsonSerializer.Serialize(settings, Options);
				string temp = FilePath + ".tmp";
				File.WriteAllText(temp, json);
				File.Move(temp, FilePath, overwrite: true);
			}
			catch
			{
			}
		}
	}
}
