using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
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
		error = null;
		try
		{
			Directory.CreateDirectory(InstallDirectory);
			using Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("HRMMonitor.exe");
			if (payload == null)
			{
				error = "The setup file is missing its application payload.";
				return false;
			}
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

	private static void CreateShortcut(string shortcutPath)
	{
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
