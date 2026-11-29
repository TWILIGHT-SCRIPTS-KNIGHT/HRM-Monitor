using System;
using System.Linq;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using HRMMonitor.Models;
using LhmComputer = LibreHardwareMonitor.Hardware.Computer;

namespace HRMMonitor.Services;

public sealed class HardwareSpecsReader : IDisposable
{
	private LhmComputer? _computer;

	private DateTime _lastUpdateUtc = DateTime.MinValue;

	private HardwareInfo? _cached;

	private readonly object _lock = new object();

	private static readonly TimeSpan MinUpdateInterval = TimeSpan.FromSeconds(1.5);

	private bool _disposed;

	public bool IsRunning => _computer != null;

	public string? CpuName { get; private set; }

	public string? GpuName { get; private set; }

	public HardwareInfo? GetCurrent()
	{
		lock (_lock)
		{
			if (_disposed)
			{
				return null;
			}
			try
			{
				EnsureOpen();
				if (_computer == null)
				{
					return null;
				}
				if (_cached != null && DateTime.UtcNow - _lastUpdateUtc < MinUpdateInterval)
				{
					return _cached;
				}
				_cached = ReadAll(_computer);
				_lastUpdateUtc = DateTime.UtcNow;
				return _cached;
			}
			catch
			{
				return _cached;
			}
		}
	}

	public void Shutdown()
	{
		lock (_lock)
		{
			try
			{
				_computer?.Close();
			}
			catch
			{
			}
			_computer = null;
			_cached = null;
		}
	}

	public void Dispose()
	{
		_disposed = true;
		Shutdown();
	}

	private void EnsureOpen()
	{
		if (_computer != null)
		{
			return;
		}
		LhmComputer computer = new LhmComputer
		{
			IsCpuEnabled = true,
			IsGpuEnabled = true,
			IsMemoryEnabled = true,
			IsMotherboardEnabled = false,
			IsControllerEnabled = false,
			IsNetworkEnabled = false,
			IsStorageEnabled = false,
			IsPsuEnabled = false,
			IsBatteryEnabled = false
		};
		computer.Open();
		_computer = computer;
	}

	private HardwareInfo? ReadAll(LhmComputer computer)
	{
		HardwareInfo info = new HardwareInfo();
		bool any = false;
		foreach (IHardware hardware in computer.Hardware)
		{
			try
			{
				hardware.Update();
			}
			catch
			{
				continue;
			}
			foreach (IHardware sub in hardware.SubHardware)
			{
				try
				{
					sub.Update();
				}
				catch
				{
				}
			}
			switch (hardware.HardwareType)
			{
			case HardwareType.Cpu:
				info.CpuName = hardware.Name;
				CpuName = hardware.Name;
				info.CpuUsagePercent = FindValue(hardware, SensorType.Load, "CPU Total");
				info.CpuTempCelsius = FindCpuTemp(hardware);
				any = true;
				break;
			case HardwareType.GpuNvidia:
			case HardwareType.GpuAmd:
				if (info.GpuUsagePercent == null || hardware.HardwareType != HardwareType.GpuIntel)
				{
					info.GpuName = hardware.Name;
					GpuName = hardware.Name;
					info.GpuUsagePercent = FindValue(hardware, SensorType.Load, "GPU Core");
					info.GpuTempCelsius = FindValue(hardware, SensorType.Temperature, "GPU Core");
					info.GpuPowerWatts = FindValue(hardware, SensorType.Power, "GPU Package")
						?? FindFirstOfType(hardware, SensorType.Power);
					(double? vramUsedGb, double? vramTotalGb, double? vramPct) = FindVramNumbers(hardware);
					info.VramUsedGb = vramUsedGb;
					info.VramTotalGb = vramTotalGb;
					info.VramUsagePercent = vramPct;
					any = true;
				}
				break;
			case HardwareType.GpuIntel:
				if (info.GpuName == null)
				{
					info.GpuName = hardware.Name;
					GpuName = hardware.Name;
					info.GpuUsagePercent = FindValue(hardware, SensorType.Load, "GPU Core");
					info.GpuTempCelsius = FindValue(hardware, SensorType.Temperature, "GPU Core");
					any = true;
				}
				break;
			case HardwareType.Memory:
				info.RamUsagePercent = FindValue(hardware, SensorType.Load, "Memory");
				any = true;
				break;
			}
		}
		FillRamFromSystem(info);
		if (!any && !info.HasAnyUsage)
		{
			return null;
		}
		return info;
	}

	private static void FillRamFromSystem(HardwareInfo info)
	{
		try
		{
			MEMORYSTATUSEX status = new MEMORYSTATUSEX
			{
				dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX))
			};
			if (!GlobalMemoryStatusEx(ref status) || status.ullTotalPhys == 0)
			{
				return;
			}
			double totalGb = status.ullTotalPhys / 1024.0 / 1024.0 / 1024.0;
			double usedGb = (status.ullTotalPhys - status.ullAvailPhys) / 1024.0 / 1024.0 / 1024.0;
			info.RamTotalGb = totalGb;
			info.RamUsedGb = usedGb;
			info.RamUsagePercent = usedGb / totalGb * 100.0;
		}
		catch
		{
		}
	}

	private static double? FindValue(IHardware hardware, SensorType type, string name)
	{
		foreach (ISensor sensor in hardware.Sensors.Concat(hardware.SubHardware.SelectMany((IHardware s) => s.Sensors)))
		{
			if (sensor.SensorType == type && string.Equals(sensor.Name, name, StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					if (sensor.Value.HasValue)
					{
						return sensor.Value.Value;
					}
				}
				catch
				{
				}
			}
		}
		return null;
	}

	private static double? FindFirstOfType(IHardware hardware, SensorType type)
	{
		foreach (ISensor sensor in hardware.Sensors.Concat(hardware.SubHardware.SelectMany((IHardware s) => s.Sensors)))
		{
			if (sensor.SensorType == type)
			{
				try
				{
					if (sensor.Value.HasValue)
					{
						return sensor.Value.Value;
					}
				}
				catch
				{
				}
			}
		}
		return null;
	}

	private static double? FindCpuTemp(IHardware cpu)
	{
		double? package = FindValue(cpu, SensorType.Temperature, "CPU Package");
		if (package.HasValue)
		{
			return package;
		}
		foreach (ISensor sensor in cpu.Sensors)
		{
			if (sensor.SensorType == SensorType.Temperature && sensor.Name != null
				&& (sensor.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
					|| sensor.Name.Contains("Average", StringComparison.OrdinalIgnoreCase)))
			{
				try
				{
					if (sensor.Value.HasValue)
					{
						return sensor.Value.Value;
					}
				}
				catch
				{
				}
			}
		}
		return FindFirstOfType(cpu, SensorType.Temperature);
	}

	private static (double? UsedGb, double? TotalGb, double? Percent) FindVramNumbers(IHardware gpu)
	{
		double? used = null;
		double? total = null;
		double? available = null;
		foreach (ISensor sensor in gpu.Sensors.Concat(gpu.SubHardware.SelectMany((IHardware s) => s.Sensors)))
		{
			if (sensor.SensorType != SensorType.SmallData && sensor.SensorType != SensorType.Data)
			{
				continue;
			}
			string name = sensor.Name ?? "";
			try
			{
				if (!sensor.Value.HasValue)
				{
					continue;
				}
				if (name.Contains("Memory Used", StringComparison.OrdinalIgnoreCase))
				{
					used = sensor.Value.Value;
				}
				else if (name.Contains("Memory Total", StringComparison.OrdinalIgnoreCase))
				{
					total = sensor.Value.Value;
				}
				else if (name.Contains("Memory Available", StringComparison.OrdinalIgnoreCase)
					|| name.Contains("Memory Free", StringComparison.OrdinalIgnoreCase))
				{
					available = sensor.Value.Value;
				}
			}
			catch
			{
			}
		}
		if (used.HasValue && total.HasValue && total.Value > 0 && used.Value <= total.Value)
		{
			return (ToGb(used.Value), ToGb(total.Value), used.Value / total.Value * 100.0);
		}
		if (used.HasValue && available.HasValue && used.Value + available.Value > 0)
		{
			double full = used.Value + available.Value;
			return (ToGb(used.Value), ToGb(full), used.Value / full * 100.0);
		}
		return (null, null, null);
	}

	private static double ToGb(double v)
	{
		return v >= 1024.0 ? v / 1024.0 : v;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct MEMORYSTATUSEX
	{
		public uint dwLength;

		public uint dwMemoryLoad;

		public ulong ullTotalPhys;

		public ulong ullAvailPhys;

		public ulong ullTotalPageFile;

		public ulong ullAvailPageFile;

		public ulong ullTotalVirtual;

		public ulong ullAvailVirtual;

		public ulong ullAvailExtendedVirtual;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
