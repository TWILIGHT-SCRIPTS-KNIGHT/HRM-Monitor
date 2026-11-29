using System;
using System.Collections.Generic;
using HRMMonitor.Models;

namespace HRMMonitor.Services;

public static class HardwareLineBuilder
{
	private const int MaxLength = 104;

	public static string Build(HardwareInfo? hardware, FeatureSettings s)
	{
		if (hardware == null || !s.SendHardwareSpecs)
		{
			return "";
		}
		List<string> parts = new List<string>();
		string cpu = BuildCpu(hardware, s);
		if (!string.IsNullOrEmpty(cpu))
		{
			parts.Add(cpu);
		}
		string gpu = BuildGpu(hardware, s);
		if (!string.IsNullOrEmpty(gpu))
		{
			parts.Add(gpu);
		}
		if (s.ShowRamUsage && hardware.RamUsagePercent.HasValue)
		{
			parts.Add("RAM " + FormatMemory(hardware.RamUsedGb, hardware.RamTotalGb, hardware.RamUsagePercent.Value, s));
		}
		if (s.ShowVramUsage && hardware.VramUsagePercent.HasValue)
		{
			parts.Add("VRAM " + FormatMemory(hardware.VramUsedGb, hardware.VramTotalGb, hardware.VramUsagePercent.Value, s));
		}
		if (parts.Count == 0)
		{
			return "";
		}
		string text = string.Join(" \u00b7 ", parts);
		if (s.Cyberpunk)
		{
			text = "[RIG] " + text;
		}
		if (s.UseEmojis)
		{
			text = "\U0001F4BB " + text;
		}
		if (text.Length > MaxLength)
		{
			text = text.Substring(0, MaxLength - 1).TrimEnd() + "\u2026";
		}
		return text;
	}

	private static string BuildCpu(HardwareInfo hardware, FeatureSettings s)
	{
		List<string> bits = new List<string>();
		if (s.ShowCpuUsage && hardware.CpuUsagePercent.HasValue)
		{
			bits.Add(FormatNumber(hardware.CpuUsagePercent.Value, s) + "%");
		}
		if (s.ShowCpuTemp && hardware.CpuTempCelsius.HasValue)
		{
			bits.Add(FormatTemp(hardware.CpuTempCelsius.Value, s));
		}
		if (bits.Count == 0)
		{
			return "";
		}
		return CpuLabel(hardware, s) + " " + string.Join(" ", bits);
	}

	private static string BuildGpu(HardwareInfo hardware, FeatureSettings s)
	{
		List<string> bits = new List<string>();
		if (s.ShowGpuUsage && hardware.GpuUsagePercent.HasValue)
		{
			bits.Add(FormatNumber(hardware.GpuUsagePercent.Value, s) + "%");
		}
		if (s.ShowGpuTemp && hardware.GpuTempCelsius.HasValue)
		{
			bits.Add(FormatTemp(hardware.GpuTempCelsius.Value, s));
		}
		if (s.ShowGpuPower && hardware.GpuPowerWatts.HasValue)
		{
			bits.Add(FormatNumber(hardware.GpuPowerWatts.Value, s) + "W");
		}
		if (bits.Count == 0)
		{
			return "";
		}
		return GpuLabel(hardware, s) + " " + string.Join(" ", bits);
	}

	private static string CpuLabel(HardwareInfo hardware, FeatureSettings s)
	{
		if (!s.ShowCpuName)
		{
			return "CPU";
		}
		if (!string.IsNullOrWhiteSpace(s.CpuCustomName))
		{
			return s.CpuCustomName.Trim();
		}
		if (!string.IsNullOrWhiteSpace(hardware.CpuName))
		{
			return CompactCpuName(hardware.CpuName);
		}
		return "CPU";
	}

	private static string GpuLabel(HardwareInfo hardware, FeatureSettings s)
	{
		if (!s.ShowGpuName)
		{
			return "GPU";
		}
		if (!string.IsNullOrWhiteSpace(s.GpuCustomName))
		{
			return s.GpuCustomName.Trim();
		}
		if (!string.IsNullOrWhiteSpace(hardware.GpuName))
		{
			return CompactGpuName(hardware.GpuName);
		}
		return "GPU";
	}

	private static string CompactCpuName(string name)
	{
		string text = name.Trim();
		string[] markers = { "i3-", "i5-", "i7-", "i9-", "Ryzen" };
		foreach (string marker in markers)
		{
			int index = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
			if (index >= 0)
			{
				return text.Substring(index).Trim();
			}
		}
		return text.Length > 22 ? text.Substring(0, 22).TrimEnd() : text;
	}

	private static string CompactGpuName(string name)
	{
		string text = name.Trim();
		string[] markers = { "RTX ", "GTX ", "RX ", "Arc " };
		foreach (string marker in markers)
		{
			int index = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
			if (index >= 0)
			{
				text = text.Substring(index);
				break;
			}
		}
		text = text.Replace("Laptop GPU", "", StringComparison.OrdinalIgnoreCase)
			.Replace(" Laptop", "", StringComparison.OrdinalIgnoreCase)
			.Replace(" GPU", "", StringComparison.OrdinalIgnoreCase)
			.Trim();
		return text.Length > 20 ? text.Substring(0, 20).TrimEnd() : text;
	}

	private static string FormatNumber(double value, FeatureSettings s)
	{
		return s.ShowWholeNumbers ? value.ToString("F0") : value.ToString("F1");
	}

	private static string FormatTemp(double celsius, FeatureSettings s)
	{
		string c = FormatNumber(celsius, s) + "\u00b0C";
		string f = FormatNumber(celsius * 9.0 / 5.0 + 32.0, s) + "\u00b0F";
		string main = s.Fahrenheit ? f : c;
		if (s.ShowBothTempUnits)
		{
			return main + " (" + (s.Fahrenheit ? c : f) + ")";
		}
		return main;
	}

	private static string FormatMemory(double? usedGb, double? totalGb, double percent, FeatureSettings s)
	{
		if (s.ShowMemoryTotals && usedGb.HasValue && totalGb.HasValue)
		{
			return FormatNumber(usedGb.Value, s) + "/" + FormatNumber(totalGb.Value, s) + "GB " + FormatNumber(percent, s) + "%";
		}
		return FormatNumber(percent, s) + "%";
	}
}
