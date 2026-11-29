using System;
using System.Windows;

namespace HRMInstaller;

public partial class App : Application
{
	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);

		foreach (string arg in e.Args)
		{
			if (string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase))
			{
				Shutdown(Installer.TryInstall(desktopShortcut: false, out _) ? 0 : 1);
				return;
			}
		}

		new InstallerWindow().Show();
	}
}
