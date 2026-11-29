using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using HRMShared;

namespace HRMMonitor.Views;

/// <summary>
/// The in-app updater: downloads the published exe, checks it really is the release it
/// expects, then hands the file to a detached script that waits for this process to exit,
/// replaces the running exe and starts it again. Nothing is opened in a browser.
/// </summary>
public partial class UpdateWindow : Window, IComponentConnector
{
	private readonly ReleaseInfo _release;

	private readonly HttpClient _http = new HttpClient();

	public UpdateWindow(ReleaseInfo release)
	{
		InitializeComponent();
		_release = release;
		SubLbl.Text = "Downloading HRM Monitor " + release.Version + "…";
		Loaded += async (object? _, RoutedEventArgs _) => await RunAsync();
	}

	private async Task RunAsync()
	{
		string target = Environment.ProcessPath ?? "";
		if (string.IsNullOrEmpty(target) || !File.Exists(target))
		{
			Fail("Could not find this copy of HRM Monitor on disk, so it was not updated.");
			return;
		}

		string folder = Path.GetDirectoryName(target) ?? "";
		if (!CanWriteTo(folder))
		{
			Fail("This copy sits in a folder it cannot write to, so it cannot replace itself. Reinstall it into your user profile to get automatic updates.");
			return;
		}

		string download = Path.Combine(Path.GetTempPath(), "HRMMonitor-" + _release.Version + ".exe");
		try
		{
			if (!File.Exists(download) || new FileInfo(download).Length < 1048576L)
			{
				await DownloadAsync(_release.ExeUrl, download);
			}

			string? version = FileVersionInfo.GetVersionInfo(download).ProductVersion;
			if (string.IsNullOrEmpty(version) || !version.StartsWith(_release.Version, StringComparison.Ordinal))
			{
				TryDelete(download);
				Fail("The file downloaded did not match the release, so nothing was replaced.");
				return;
			}

			StatusLbl.Text = "Restarting with " + _release.Version + "…";
			Bar.Value = 100.0;
			StartSwap(download, target);
			Application.Current.Shutdown();
		}
		catch (Exception ex)
		{
			Fail("Update failed: " + ex.Message);
		}
	}

	private async Task DownloadAsync(string url, string path)
	{
		using HttpResponseMessage response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
		response.EnsureSuccessStatusCode();
		long total = response.Content.Headers.ContentLength ?? -1L;
		await using Stream source = await response.Content.ReadAsStreamAsync();
		await using FileStream file = File.Create(path);
		byte[] buffer = new byte[81920];
		long received = 0L;
		int read;
		while ((read = await source.ReadAsync(buffer)) > 0)
		{
			await file.WriteAsync(buffer.AsMemory(0, read));
			received += read;
			long sofar = received;
			Dispatcher.BeginInvoke((Action)(() =>
			{
				if (total > 0L)
				{
					Bar.Value = 100.0 * sofar / total;
					StatusLbl.Text = $"{sofar / 1048576.0:F1} / {total / 1048576.0:F1} MB";
				}
				else
				{
					StatusLbl.Text = $"{sofar / 1048576.0:F1} MB";
				}
			}));
		}
	}

	/// <summary>
	/// Writes the swap script and starts it detached. The delay loop is ping rather than
	/// timeout because a hidden process has no console for timeout to read from.
	/// </summary>
	private void StartSwap(string downloaded, string target)
	{
		string script = Path.Combine(Path.GetTempPath(), "hrm-update-" + Environment.ProcessId + ".cmd");
		string[] lines =
		{
			"@echo off",
			"setlocal",
			"set \"PID_HRM=" + Environment.ProcessId + "\"",
			"set \"SRC=" + downloaded + "\"",
			"set \"DST=" + target + "\"",
			"set \"NAME=" + Path.GetFileName(target) + "\"",
			":wait",
			// Full paths: a Git/MSYS install on PATH ships its own find.exe, which made the
			// wait loop misread the result and spin forever.
			"%SystemRoot%\\System32\\tasklist.exe /FI \"PID eq %PID_HRM%\" /NH 2>nul | %SystemRoot%\\System32\\find.exe /I \"%NAME%\" >nul",
			"if not errorlevel 1 (",
			"    ping -n 2 127.0.0.1 >nul",
			"    goto wait",
			")",
			"set /a tries=0",
			":copy",
			"copy /y \"%SRC%\" \"%DST%\" >nul 2>&1",
			"if not errorlevel 1 goto launch",
			"set /a tries+=1",
			"if %tries% geq 30 goto launch",
			"ping -n 2 127.0.0.1 >nul",
			"goto copy",
			":launch",
			"start \"\" \"%DST%\"",
			"del \"%SRC%\" >nul 2>&1",
			"(goto) 2>nul & del \"%~f0\"",
			""
		};
		File.WriteAllText(script, string.Join("\r\n", lines));
		Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + script + "\"")
		{
			CreateNoWindow = true,
			UseShellExecute = false,
			WindowStyle = ProcessWindowStyle.Hidden
		});
	}

	private static bool CanWriteTo(string folder)
	{
		try
		{
			string probe = Path.Combine(folder, "hrm-write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
			using (File.Create(probe))
			{
			}

			File.Delete(probe);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch
		{
		}
	}

	private void Fail(string message)
	{
		Bar.Value = 0.0;
		SubLbl.Text = "Update could not be applied.";
		StatusLbl.Text = message;
		CloseBtn.Visibility = Visibility.Visible;
	}

	private void CloseBtn_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}
}
