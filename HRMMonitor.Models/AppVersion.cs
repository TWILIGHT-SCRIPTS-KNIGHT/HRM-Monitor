using System;
using System.Reflection;

namespace HRMMonitor.Models;

/// <summary>
/// The one place the product version comes from. Windows, the splash, Discord and the
/// updater all read this instead of repeating a literal, which is how "v3.0.0" ended
/// up baked into seven different files.
/// </summary>
public static class AppVersion
{
	/// <summary>Bare version, e.g. "3.1.0".</summary>
	public static string Number { get; } = Resolve();

	/// <summary>Version with a leading v, e.g. "v3.1.0".</summary>
	public static string Display => "v" + Number;

	private static string Resolve()
	{
		try
		{
			Assembly assembly = typeof(AppVersion).Assembly;
			string? info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
			if (!string.IsNullOrWhiteSpace(info))
			{
				int cut = info.IndexOf('+');
				return cut > 0 ? info.Substring(0, cut) : info;
			}

			Version? version = assembly.GetName().Version;
			return version != null ? version.ToString(3) : "0.0.0";
		}
		catch (Exception)
		{
			return "0.0.0";
		}
	}
}
