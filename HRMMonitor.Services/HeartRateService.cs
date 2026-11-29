using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HeartixOSC;

namespace HRMMonitor.Services;

public sealed class HeartRateService : IDisposable
{
	private static readonly string[] NameHints = new string[9] { "heartcast", "heart", "hrm", "pulse", "polar", "coospo", "magene", "wahoo", "hr monitor" };

	private readonly HeartRateMonitor _monitor = new HeartRateMonitor();

	private bool _starting;

	private bool _disposed;

	public event Action<int>? BpmReceived;

	public event Action<string>? StatusChanged;

	public event Action<string>? DebugMessage;

	public bool IsRunning { get; private set; }

	public string? DeviceName { get; private set; }

	public string DebugLogPath => HeartRateMonitor.DebugLogPath;

	public HeartRateService()
	{
		_monitor.StatusChanged += delegate(string status)
		{
			StatusChanged?.Invoke(MapStatus(status));
		};
		_monitor.DebugMessage += delegate(string message)
		{
			DebugMessage?.Invoke(message);
		};
		_monitor.ReadingReceived += delegate(HeartRateReading reading)
		{
			if (reading.Bpm > 0)
			{
				BpmReceived?.Invoke(reading.Bpm);
			}
		};
		_monitor.Disconnected += delegate
		{
			IsRunning = false;
			StatusChanged?.Invoke("disconnected");
		};
	}

	private static string MapStatus(string status)
	{
		if (status.StartsWith("Scanning", StringComparison.OrdinalIgnoreCase))
		{
			return "scanning";
		}
		if (status.StartsWith("Connecting", StringComparison.OrdinalIgnoreCase))
		{
			return "connecting";
		}
		if (status.StartsWith("Connected to", StringComparison.OrdinalIgnoreCase))
		{
			return "connected";
		}
		if (status.StartsWith("Retrying", StringComparison.OrdinalIgnoreCase))
		{
			return "reconnecting";
		}
		if (status.StartsWith("Could not connect", StringComparison.OrdinalIgnoreCase))
		{
			return "disconnected";
		}
		if (status.StartsWith("Scan complete", StringComparison.OrdinalIgnoreCase))
		{
			return "scan complete";
		}
		return status;
	}

	public async Task<List<(string Id, string Name)>> ScanAsync(int seconds = 8)
	{
		if (_disposed)
		{
			return new List<(string, string)>();
		}
		StatusChanged?.Invoke("scanning");
		try
		{
			return await _monitor.ScanForDevicesAsync(seconds);
		}
		catch (Exception ex)
		{
			StatusChanged?.Invoke("error: " + ex.Message);
			return new List<(string, string)>();
		}
	}

	public async Task<bool> ConnectAsync(string deviceId, string? deviceName = null)
	{
		if (_disposed)
		{
			return false;
		}
		StatusChanged?.Invoke("connecting");
		try
		{
			bool connected = await _monitor.ConnectAsync(deviceId, deviceName);
			IsRunning = connected;
			DeviceName = _monitor.ConnectedDeviceName ?? deviceName;
			if (!connected)
			{
				StatusChanged?.Invoke("disconnected");
			}
			return connected;
		}
		catch (Exception ex)
		{
			StatusChanged?.Invoke("error: " + ex.Message);
			IsRunning = false;
			return false;
		}
	}

	public void Start()
	{
		_ = StartAsync();
	}

	public async Task StartAsync()
	{
		if (IsRunning || _starting || _disposed)
		{
			return;
		}
		if (_monitor.IsConnected)
		{
			IsRunning = true;
			DeviceName = _monitor.ConnectedDeviceName;
			StatusChanged?.Invoke("connected");
			return;
		}
		_starting = true;
		IsRunning = true;
		try
		{
			StatusChanged?.Invoke("scanning");
			var devices = await _monitor.ScanForDevicesAsync(8);
			if (devices.Count == 0)
			{
				StatusChanged?.Invoke("no devices found");
				IsRunning = false;
				return;
			}
			var pick = devices.FirstOrDefault((d) => LooksLikeHeartRateDevice(d.Name));
			if (string.IsNullOrEmpty(pick.Id))
			{
				pick = devices[0];
			}
			DeviceName = pick.Name;
			StatusChanged?.Invoke("connecting");
			bool connected = await _monitor.ConnectAsync(pick.Id, pick.Name);
			IsRunning = connected;
			if (!connected)
			{
				StatusChanged?.Invoke("disconnected");
			}
		}
		catch (Exception ex)
		{
			StatusChanged?.Invoke("error: " + ex.Message);
			IsRunning = false;
		}
		finally
		{
			_starting = false;
		}
	}

	private static bool LooksLikeHeartRateDevice(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}
		string lower = name.ToLowerInvariant();
		foreach (string hint in NameHints)
		{
			if (lower.Contains(hint))
			{
				return true;
			}
		}
		return false;
	}

	public void Stop()
	{
		IsRunning = false;
		try
		{
			_ = _monitor.DisconnectAsync();
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		try
		{
			_monitor.Dispose();
		}
		catch
		{
		}
	}
}
