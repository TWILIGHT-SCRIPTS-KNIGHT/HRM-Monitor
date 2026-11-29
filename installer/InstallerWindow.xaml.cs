using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using HRMShared;

namespace HRMInstaller;

public partial class InstallerWindow : Window
{
	private bool _installed;

	private ReleaseInfo? _latest;

	public InstallerWindow()
	{
		InitializeComponent();
		PathText.Text = Installer.InstallDirectory;
		VersionText.Text = "Setup  ·  v" + Installer.CurrentVersion;
		Loaded += async (object _, RoutedEventArgs _) => await CheckForUpdatesAsync();
	}

	/// <summary>Points at a newer setup on GitHub when one exists; never blocks installing.</summary>
	private async Task CheckForUpdatesAsync()
	{
		try
		{
			using HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
			http.DefaultRequestHeaders.UserAgent.ParseAdd("HRMMonitorSetup/" + Installer.CurrentVersion);
			ReleaseInfo? latest = await ReleaseCheck.LatestAsync(http);
			if (latest == null || !ReleaseCheck.IsNewer(latest.Version, Installer.CurrentVersion))
			{
				return;
			}
			_latest = latest;
			UpdateText.Text = "v" + latest.Version + " is on GitHub. This setup is v" + Installer.CurrentVersion + " — grab the newer one, or install this build anyway.";
			UpdateBanner.Visibility = Visibility.Visible;
		}
		catch
		{
			// No internet or rate limited: the installer still works.
		}
	}

	private void Update_Click(object sender, RoutedEventArgs e)
	{
		if (_latest == null || string.IsNullOrEmpty(_latest.PageUrl))
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(_latest.PageUrl) { UseShellExecute = true });
		}
		catch
		{
		}
	}

	private void Window_MouseDown(object sender, MouseButtonEventArgs e)
	{
		if (e.LeftButton == MouseButtonState.Pressed)
		{
			DragMove();
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private async void Install_Click(object sender, RoutedEventArgs e)
	{
		if (_installed)
		{
			Close();
			return;
		}

		bool desktop = DesktopCheck.IsChecked == true;
		bool launch = LaunchCheck.IsChecked == true;
		InstallButton.IsEnabled = false;
		CancelButton.IsEnabled = false;
		DesktopCheck.IsEnabled = false;
		LaunchCheck.IsEnabled = false;
		Progress.Visibility = Visibility.Visible;
		StatusText.Text = "Checking GitHub for the latest build…";

		(bool ok, string error) = await Task.Run(() =>
		{
			bool result = Installer.TryInstall(desktop, Report, out string message);
			return (result, message);

			void Report(string text)
			{
				Dispatcher.BeginInvoke(new Action(() => StatusText.Text = text));
			}
		});

		Progress.Visibility = Visibility.Collapsed;

		if (!ok)
		{
			StatusText.Text = error;
			InstallButton.IsEnabled = true;
			CancelButton.IsEnabled = true;
			DesktopCheck.IsEnabled = true;
			LaunchCheck.IsEnabled = true;
			return;
		}

		_installed = true;
		StatusText.Text = "Installed v" + Installer.InstalledVersion() + ". HRM Monitor is in your Start menu" + (desktop ? " and on your desktop." : ".");
		InstallButton.Content = "Finish";
		InstallButton.IsEnabled = true;
		CancelButton.Visibility = Visibility.Collapsed;

		if (launch)
		{
			Installer.Launch();
		}
	}
}
