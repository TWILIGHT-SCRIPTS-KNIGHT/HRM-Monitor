using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using HRMShared;

namespace HRMMonitor.Views;

public partial class UpdateAlertWindow : Window, IComponentConnector
{
	private readonly string _pageUrl;

	private readonly DispatcherTimer _timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1.0)
	};

	private int _secondsLeft = 10;

	public UpdateAlertWindow(string pageUrl, string version)
	{
		InitializeComponent();
		_pageUrl = string.IsNullOrWhiteSpace(pageUrl) ? ReleaseCheck.LatestPageUrl : pageUrl;
		if (!string.IsNullOrWhiteSpace(version))
		{
			SubLbl.Text = "v" + version + " is on GitHub — opening its release page.";
		}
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
			Process.Start(new ProcessStartInfo(_pageUrl)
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
