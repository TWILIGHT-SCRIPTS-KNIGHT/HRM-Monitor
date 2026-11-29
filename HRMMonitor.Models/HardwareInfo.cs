namespace HRMMonitor.Models;

public sealed class HardwareInfo
{
	public string? CpuName { get; set; }

	public double? CpuUsagePercent { get; set; }

	public double? CpuTempCelsius { get; set; }

	public string? GpuName { get; set; }

	public double? GpuUsagePercent { get; set; }

	public double? GpuTempCelsius { get; set; }

	public double? GpuPowerWatts { get; set; }

	public double? RamUsagePercent { get; set; }

	public double? RamUsedGb { get; set; }

	public double? RamTotalGb { get; set; }

	public double? VramUsagePercent { get; set; }

	public double? VramUsedGb { get; set; }

	public double? VramTotalGb { get; set; }

	public bool HasAnyUsage =>
		CpuUsagePercent.HasValue || GpuUsagePercent.HasValue || RamUsagePercent.HasValue || VramUsagePercent.HasValue;
}
