using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace HRMMonitor.Views;

public partial class UpdateAlertWindow : Window, IComponentConnector
{
	private readonly string _downloadUrl;

	private readonly DispatcherTimer _timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1.0)
	};

	private int _secondsLeft = 10;

	public UpdateAlertWindow(string downloadUrl)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Expected Obj, but got Unknown
		InitializeComponent();
		_downloadUrl = downloadUrl;
		_timer.Tick += Timer_Tick;
		_timer.Start();
	}

	private void Timer_Tick(object? sender, EventArgs e)
	{
		_secondsLeft--;
		CountdownLbl.Text = ((_secondsLeft > 0) ? $"Opening browser in {_secondsLeft} s…" : "Opening…");
		if (_secondsLeft <= 0)
		{
			OpenAndClose();
		}
	}

	private void NowBtn_Click(object sender, RoutedEventArgs e)
	{
		OpenAndClose();
	}

	private void SkipBtn_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void OpenAndClose()
	{
		_timer.Stop();
		try
		{
			if (!_downloadUrl.Contains("github.com"))
			{
				_ = _downloadUrl;
			}
			else
			{
				_downloadUrl.Replace("zipball_url", "html_url");
			}
			Process.Start(new ProcessStartInfo("https://github.com/twilightknight869/Multi-Purpose-HRM-Monitor-For-VRC/releases/latest")
			{
				UseShellExecute = true
			});
		}
		catch
		{
		}
		Close();
	}

	protected override void OnClosed(EventArgs e)
	{
		_timer.Stop();
		base.OnClosed(e);
	}
}
