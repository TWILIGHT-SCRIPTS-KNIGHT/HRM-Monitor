using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace HRMMonitor.Services;

/// <summary>
/// Removes an installed copy: shortcuts, the Add/Remove Programs entry, and then the
/// folder itself once the process has exited.
/// </summary>
public static class InstallerIntegration
{
	private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\HRMMonitor";

	public static bool IsUninstallRequested(string[] args)
	{
		foreach (string arg in args)
		{
			if (string.Equals(arg, "--uninstall", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static void Uninstall()
	{
		string directory = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
		TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "HRM Monitor.lnk"));
		TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "HRM Monitor.lnk"));
		try
		{
			Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
		}
		catch
		{
		}
		try
		{
			// A process cannot delete the folder it runs from, so let cmd do it just after exit.
			Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + directory + "\"")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				WindowStyle = ProcessWindowStyle.Hidden
			});
		}
		catch
		{
		}
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}
}
