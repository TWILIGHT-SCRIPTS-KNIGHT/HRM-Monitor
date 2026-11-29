using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HRMShared;
using Microsoft.Win32;

namespace HRMInstaller;

internal static class Installer
{
	private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\HRMMonitor";

	public static string CurrentVersion
	{
		get
		{
			return Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
		}
	}

	public static string InstallDirectory
	{
		get
		{
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "HRM Monitor");
		}
	}

	public static string ExecutablePath
	{
		get
		{
			return Path.Combine(InstallDirectory, "HRMMonitor.exe");
		}
	}

	public static bool TryInstall(bool desktopShortcut, out string error)
	{
		return TryInstall(desktopShortcut, null, out error);
	}

	/// <summary>
	/// Installs the newest build GitHub publishes, so an older Setup still delivers the latest app.
	/// The copy baked into Setup is only used when GitHub cannot be reached.
	/// </summary>
	public static bool TryInstall(bool desktopShortcut, Action<string> status, out string error)
	{
		error = null;
		string downloaded = null;
		try
		{
			// Runs off the UI thread: blocking the dispatcher here would deadlock the download.
			downloaded = Task.Run(() => FetchLatestAsync(status, CancellationToken.None)).GetAwaiter().GetResult();
		}
		catch
		{
		}

		try
		{
			Directory.CreateDirectory(InstallDirectory);
			if (File.Exists(ExecutablePath))
			{
				try
				{
					File.Delete(ExecutablePath);
				}
				catch (IOException)
				{
					error = "HRM Monitor is running. Right-click its tray icon, choose Exit, then try again.";
					return false;
				}
			}

			status?.Invoke(downloaded != null ? "Installing the downloaded build…" : "Installing the bundled build…");
			using Stream payload = downloaded != null
				? (Stream)File.OpenRead(downloaded)
				: Assembly.GetExecutingAssembly().GetManifestResourceStream("HRMMonitor.exe");
			if (payload == null)
			{
				status?.Invoke("Could not download HRM Monitor from GitHub.");
				error = "Setup could not download HRM Monitor from GitHub. Check your connection and run Setup again.";
				return false;
			}
			using (FileStream output = File.Create(ExecutablePath))
			{
				payload.CopyTo(output);
			}
			CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "HRM Monitor.lnk"));
			if (desktopShortcut)
			{
				CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "HRM Monitor.lnk"));
			}
			WriteUninstallEntry();
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return false;
		}
	}

	/// <summary>
	/// Pulls the standalone app from the newest GitHub release. Returns null when offline,
	/// rate limited, or when no release carries an app asset.
	/// </summary>
	public static async Task<string> FetchLatestAsync(Action<string> status, CancellationToken token)
	{
		string partial = null;
		try
		{
			using HttpClient http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
			http.DefaultRequestHeaders.UserAgent.ParseAdd("HRMMonitorSetup/" + CurrentVersion);
			status?.Invoke("Checking GitHub for the latest build…");
			ReleaseInfo latest = await ReleaseCheck.LatestAsync(http, token).ConfigureAwait(false);
			if (latest == null || string.IsNullOrEmpty(latest.ExeUrl))
			{
				status?.Invoke("GitHub has no newer build to fetch.");
				return null;
			}

			string target = Path.Combine(Path.GetTempPath(), "HRMMonitor-" + latest.Version + ".exe");
			if (File.Exists(target) && new FileInfo(target).Length > 1000000)
			{
				status?.Invoke("Using the v" + latest.Version + " build already downloaded.");
				return target;
			}

			partial = target + ".part";
			using HttpResponseMessage response = await http
				.GetAsync(latest.ExeUrl, HttpCompletionOption.ResponseHeadersRead, token)
				.ConfigureAwait(false);
			response.EnsureSuccessStatusCode();
			long total = response.Content.Headers.ContentLength ?? 0L;
			long done = 0L;
			using (Stream input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
			using (FileStream output = File.Create(partial))
			{
				byte[] buffer = new byte[81920];
				int read;
				while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token).ConfigureAwait(false)) > 0)
				{
					await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
					done += read;
					status?.Invoke(total > 0
						? $"Downloading v{latest.Version} — {done / 1048576.0:0.0} of {total / 1048576.0:0.0} MB"
						: $"Downloading v{latest.Version} — {done / 1048576.0:0.0} MB");
				}
			}

			if (done < 1000000)
			{
				throw new InvalidOperationException("the downloaded file was empty");
			}
			File.Move(partial, target, overwrite: true);
			partial = null;
			return target;
		}
		catch
		{
			return null;
		}
		finally
		{
			if (partial != null)
			{
				try
				{
					File.Delete(partial);
				}
				catch
				{
				}
			}
		}
	}

	/// <summary>Pulled from the installed app so Add/Remove Programs shows the real version.</summary>
	public static string InstalledVersion()
	{
		try
		{
			return FileVersionInfo.GetVersionInfo(ExecutablePath).ProductVersion ?? "1.0";
		}
		catch
		{
			return "1.0";
		}
	}

	public static void Launch()
	{
		try
		{
			Process.Start(new ProcessStartInfo(ExecutablePath) { WorkingDirectory = InstallDirectory, UseShellExecute = true });
		}
		catch
		{
		}
	}

	private static void CreateShortcut(string shortcutPath)	{
		Type shellType = Type.GetTypeFromProgID("WScript.Shell");
		if (shellType == null)
		{
			return;
		}
		dynamic shell = Activator.CreateInstance(shellType);
		dynamic link = shell.CreateShortcut(shortcutPath);
		link.TargetPath = ExecutablePath;
		link.WorkingDirectory = InstallDirectory;
		link.IconLocation = ExecutablePath + ",0";
		link.Description = "HRM Monitor - heart rate overlay for VRChat";
		link.Save();
	}

	private static void WriteUninstallEntry()
	{
		using RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey);
		if (key == null)
		{
			return;
		}
		key.SetValue("DisplayName", "HRM Monitor");
		key.SetValue("DisplayVersion", InstalledVersion());
		key.SetValue("Publisher", "CRIMSON");
		key.SetValue("DisplayIcon", ExecutablePath);
		key.SetValue("InstallLocation", InstallDirectory);
		key.SetValue("UninstallString", "\"" + ExecutablePath + "\" --uninstall");
		key.SetValue("NoModify", 1, RegistryValueKind.DWord);
		key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
		try
		{
			long size = new FileInfo(ExecutablePath).Length / 1024;
			key.SetValue("EstimatedSize", (int)size, RegistryValueKind.DWord);
		}
		catch
		{
		}
	}
}
