using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HRMMonitor.Services;
using HRMMonitor.Views;
using Hardcodet.Wpf.TaskbarNotification;

namespace HRMMonitor;

public partial class App : Application
{
	private TaskbarIcon? _trayIcon;

	private MainWindow? _mainWindow;

	/// <summary>False when the tray icon failed to load; the window then closes for real.</summary>
	public static bool TrayAvailable { get; private set; }

	protected override void OnStartup(StartupEventArgs e)
	{
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0019: Expected Obj, but got Unknown
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Expected Obj, but got Unknown
		base.OnStartup(e);
		if (InstallerIntegration.IsUninstallRequested(e.Args))
		{
			InstallerIntegration.Uninstall();
			Shutdown(0);
			return;
		}
		DispatcherUnhandledException += (object _, DispatcherUnhandledExceptionEventArgs e2) =>
		{
			MessageBox.Show(e2.Exception.ToString(), "HRM Monitor — Startup Error", MessageBoxButton.OK, MessageBoxImage.Hand);
			e2.Handled = true;
			Shutdown(1);
		};
		ShutdownMode = ShutdownMode.OnExplicitShutdown;
		try
		{
			_trayIcon = (TaskbarIcon)FindResource("TrayIcon");
			// Explicit theme: the popup tree does not inherit the window background.
			Style trayMenuStyle = (Style)FindResource("TrayContextMenuStyle");
			Style trayItemStyle = (Style)FindResource("TrayMenuItemStyle");
			Style traySeparatorStyle = (Style)FindResource("TraySeparatorStyle");
			MenuItem menuItem = new MenuItem
			{
				Header = "Open HRM Monitor",
				Style = trayItemStyle
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				TrayOpen_Click(this, new RoutedEventArgs());
			};
			MenuItem menuItem2 = new MenuItem
			{
				Header = "Exit",
				Style = trayItemStyle
			};
			menuItem2.Click += (object _, RoutedEventArgs _) =>
			{
				TrayExit_Click(this, new RoutedEventArgs());
			};
			((FrameworkElement)(object)_trayIcon).ContextMenu = new ContextMenu
			{
				Style = trayMenuStyle,
				Items = 
				{
					(object)menuItem,
					(object)new Separator { Style = traySeparatorStyle },
					(object)menuItem2
				}
			};
			_trayIcon.TrayMouseDoubleClick += (object _, RoutedEventArgs _) =>
			{
				TrayOpen_Click(this, new RoutedEventArgs());
			};
			TrayAvailable = true;
		}
		catch (Exception ex)
		{
			MessageBox.Show("Tray icon failed to load:\n" + ex.Message + "\n\nThe app will run without a tray icon.", "HRM Monitor", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
#if DEBUG
		// Writes plaintext developer license keys into Documents. Never ship this.
		DevKeyManager.WriteReferenceFile();
#endif
		SplashWindow splashWindow = new SplashWindow();
		splashWindow.Completed += OnSplashCompleted;
		splashWindow.Show();
	}

	private void OnSplashCompleted()
	{
		try
		{
			_mainWindow = new MainWindow();
			_mainWindow.Show();
		}
		catch (Exception value)
		{
			MessageBox.Show($"Failed to open main window:\n\n{value}", "HRM Monitor — Error", MessageBoxButton.OK, MessageBoxImage.Hand);
			Shutdown(1);
		}
	}

	private void TrayOpen_Click(object sender, RoutedEventArgs e)
	{
		if (_mainWindow == null || !_mainWindow.IsLoaded)
		{
			_mainWindow = new MainWindow();
		}
		// Normal before Show/Activate: a window hidden to the tray has to be
		// restored first or Activate() won't bring it forward.
		_mainWindow.WindowState = WindowState.Normal;
		_mainWindow.Show();
		_mainWindow.Activate();
	}

	private void TrayExit_Click(object sender, RoutedEventArgs e)
	{
		if (((FrameworkElement)(object)_trayIcon)?.ContextMenu != null)
		{
			((FrameworkElement)(object)_trayIcon).ContextMenu.IsOpen = false;
		}
		// Mark the close as real, then let Shutdown tear down windows, services
		// and the tray icon in one ordered pass (OnExit disposes the icon).
		_mainWindow?.PrepareForExit();
		Shutdown(0);
	}

	protected override void OnExit(ExitEventArgs e)
	{
		TaskbarIcon? trayIcon = _trayIcon;
		if (trayIcon != null)
		{
			trayIcon.Dispose();
		}
		base.OnExit(e);
	}
}
