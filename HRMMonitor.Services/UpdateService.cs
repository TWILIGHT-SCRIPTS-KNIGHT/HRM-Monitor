using System;
using HRMMonitor.Models;
using HRMShared;
using System.Net.Http;
using System.Threading.Tasks;
using System.Timers;

namespace HRMMonitor.Services;

public class UpdateService : IDisposable
{
	private static readonly string Version = AppVersion.Number;

	private readonly HttpClient _http = new HttpClient();

	private readonly Timer _timer;

	private bool _checking;

	public event Action<string>? UpdateAvailable;

	public UpdateService()
	{
		_http.DefaultRequestHeaders.UserAgent.ParseAdd("HRMMonitor/" + AppVersion.Number);
		_timer = new Timer(900000.0)
		{
			AutoReset = true
		};
		_timer.Elapsed += (object? _, ElapsedEventArgs _) =>
		{
			CheckAsync();
		};
	}

	public void Start()
	{
		_timer.Start();
		Task.Run(async () =>
		{
			await Task.Delay(TimeSpan.FromMinutes(2.0));
			await CheckAsync();
		});
	}

	private async Task CheckAsync()
	{
		if (_checking)
		{
			return;
		}
		_checking = true;
		try
		{
			ReleaseInfo? latest = await ReleaseCheck.LatestAsync(_http);
			if (latest != null && !string.IsNullOrEmpty(latest.ZipUrl) && ReleaseCheck.IsNewer(latest.Version, Version))
			{
				UpdateAvailable?.Invoke(latest.ZipUrl);
			}
		}
		catch
		{
		}
		finally
		{
			_checking = false;
		}
	}


	public void Dispose()
	{
		_timer.Dispose();
		_http.Dispose();
	}
}
