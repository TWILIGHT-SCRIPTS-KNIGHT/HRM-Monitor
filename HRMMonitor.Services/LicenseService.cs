using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Timers;
using HRMMonitor.Models;

namespace HRMMonitor.Services;

public class LicenseService : IDisposable
{
	public const string ApiUrl = "https://multi-purpose-hrm-monitor-for-vrc-production.up.railway.app";

	public const string ApiSecret = "hrmMonitorSecretKey2025xYzAbc123";

	private const int FreeDailyLimitSeconds = 21600;

	private LicenseStatus _status;

	private DateTime _lastCheck = DateTime.MinValue;

	private Timer? _checkTimer;

	private Timer? _usageTimer;

	private int _todaySeconds;

	private readonly HttpClient _http = new HttpClient();

	public LicenseStatus Status => _status;

	public bool IsPremium => _status == LicenseStatus.Premium;

	public bool IsBlocked => _status == LicenseStatus.FreeLimitReached;

	public int ActiveDevSlot { get; private set; }

	public DevKeyManager.DevKeyResult LastDevKeyResult { get; private set; }

	public int LastDevKeySlot { get; private set; }

	public int SecondsRemaining => Math.Max(0, 21600 - _todaySeconds);

	public string TimeRemainingDisplay
	{
		get
		{
			int secondsRemaining = SecondsRemaining;
			return $"{secondsRemaining / 3600}h {secondsRemaining % 3600 / 60}m";
		}
	}

	public event Action<LicenseStatus>? StatusChanged;

	public event Action<int>? SecondsRemainingChanged;

	public void Start()
	{
		AppSettings instance = AppSettings.Instance;
		string text = DateTime.Today.ToString("yyyyMMdd");
		if (instance.UsageDate != text)
		{
			instance.UsageDate = text;
			instance.UsageSeconds = 0;
		}
		_todaySeconds = instance.UsageSeconds;
		Task.Run((Func<Task?>)CheckAsync);
		_checkTimer = new Timer(3600000.0)
		{
			AutoReset = true
		};
		_checkTimer.Elapsed += (object? _, ElapsedEventArgs _) =>
		{
			CheckAsync();
		};
		_checkTimer.Start();
	}

	public void StartUsageTracking()
	{
		if (IsPremium)
		{
			return;
		}
		_usageTimer?.Dispose();
		_usageTimer = new Timer(1000.0)
		{
			AutoReset = true
		};
		_usageTimer.Elapsed += (object? _, ElapsedEventArgs _) =>
		{
			_todaySeconds++;
			AppSettings.Instance.UsageSeconds = _todaySeconds;
			int val = 21600 - _todaySeconds;
			SecondsRemainingChanged?.Invoke(Math.Max(0, val));
			if (_todaySeconds >= 21600 && _status != LicenseStatus.FreeLimitReached)
			{
				_status = LicenseStatus.FreeLimitReached;
				StatusChanged?.Invoke(_status);
			}
		};
		_usageTimer.Start();
	}

	public void StopUsageTracking()
	{
		_usageTimer?.Stop();
	}

	public async Task CheckAsync()
	{
		string text = AppSettings.Instance.LicenseKey.Trim();
		if (string.IsNullOrEmpty(text))
		{
			SetStatus(LicenseStatus.Free);
			return;
		}
		DevKeyManager.DevKeyResult devKeyResult = (LastDevKeyResult = DevKeyManager.Validate(text, AppSettings.Instance.DevPassword, out var slot));
		LastDevKeySlot = slot;
		if (devKeyResult != DevKeyManager.DevKeyResult.NotADevKey)
		{
			ActiveDevSlot = slot;
		}
		if (devKeyResult == DevKeyManager.DevKeyResult.PasswordWrong && !string.IsNullOrEmpty(AppSettings.Instance.DevPassword))
		{
			// The remembered password no longer works; drop it so the prompt asks again.
			AppSettings.Instance.DevPassword = "";
		}
		switch (devKeyResult)
		{
		case DevKeyManager.DevKeyResult.Valid:
			SetStatus(LicenseStatus.Premium);
			_usageTimer?.Stop();
			return;
		case DevKeyManager.DevKeyResult.PasswordRequired:
		case DevKeyManager.DevKeyResult.PasswordWrong:
		case DevKeyManager.DevKeyResult.HwidMismatch:
		case DevKeyManager.DevKeyResult.HwidNotBound:
			SetStatus(LicenseStatus.DevKeyPending);
			return;
		}
		try
		{
			_http.DefaultRequestHeaders.Remove("x-hrm-secret");
			_http.DefaultRequestHeaders.Add("x-hrm-secret", "hrmMonitorSecretKey2025xYzAbc123");
			string requestUri = "https://multi-purpose-hrm-monitor-for-vrc-production.up.railway.app".TrimEnd('/') + "/verify?key=" + Uri.EscapeDataString(text);
			using JsonDocument jsonDocument = JsonDocument.Parse(await _http.GetStringAsync(requestUri));
			if (jsonDocument.RootElement.GetProperty("valid").GetBoolean())
			{
				SetStatus(LicenseStatus.Premium);
				_usageTimer?.Stop();
			}
			else
			{
				string text2 = (jsonDocument.RootElement.TryGetProperty("reason", out var value) ? value.GetString() : "invalid");
				SetStatus((text2 == "revoked") ? LicenseStatus.Revoked : LicenseStatus.Invalid);
			}
		}
		catch
		{
			if (_status != LicenseStatus.Premium)
			{
				SetStatus(LicenseStatus.Free);
			}
		}
		_lastCheck = DateTime.Now;
	}

	private void SetStatus(LicenseStatus s)
	{
		if (_status != s)
		{
			_status = s;
			StatusChanged?.Invoke(s);
		}
	}

	public void SetStatus_Internal(LicenseStatus s)
	{
		SetStatus(s);
	}

	public static string FormatLimit()
	{
		return "6 hours/day";
	}

	public void Dispose()
	{
		_checkTimer?.Dispose();
		_usageTimer?.Dispose();
		_http.Dispose();
	}
}
