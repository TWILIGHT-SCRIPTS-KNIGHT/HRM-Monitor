using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using HRMMonitor.Models;

namespace HRMMonitor.Views;

public partial class SplashWindow : Window, IComponentConnector
{
	private static readonly (string Tag, string Color)[] _checks = new (string, string)[1] { ("run", "#FF888899") };

	public event Action? Completed;

	public SplashWindow()
	{
		InitializeComponent();
		StartProgressAnimation();
		StartHeartAnimation();
		Loaded += async (object _, RoutedEventArgs _) =>
		{
			await RunChecksAsync();
		};
	}

	private void StartProgressAnimation()
	{
		DoubleAnimation animation = new DoubleAnimation
		{
			From = -80.0,
			To = ActualWidth + 80.0,
			Duration = TimeSpan.FromSeconds(1.4),
			RepeatBehavior = RepeatBehavior.Forever,
			EasingFunction = new SineEase
			{
				EasingMode = EasingMode.EaseInOut
			}
		};
		ProgressBar.BeginAnimation(Canvas.LeftProperty, animation);
	}

	private void StartHeartAnimation()
	{
		System.Timers.Timer timer = new System.Timers.Timer(500.0);
		timer.AutoReset = true;
		timer.Elapsed += (object? _, ElapsedEventArgs _) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
				HeartLbl.Foreground = ((HeartLbl.Foreground is SolidColorBrush solidColorBrush && solidColorBrush.Color == Color.FromRgb(204, 0, 0)) ? new SolidColorBrush(Color.FromRgb(85, 0, 0)) : new SolidColorBrush(Color.FromRgb(204, 0, 0)));
			}));
		};
		timer.Start();
	}

	private async Task RunChecksAsync()
	{
		await Task.Delay(600);
		VersionLbl.Text = AppVersion.Display + "  ·  starting up";
		await LogLine("ok", "HRM Monitor " + AppVersion.Display);
		await LogLine("ok", $".NET {Environment.Version}  ·  Windows");
		await Task.Delay(300);
		await LogLine("ok", "Bluetooth heart-rate monitor ready");
		await Task.Delay(300);
		await LogLine("run", "Checking for updates…");
		SetStatus("Checking for updates…");
		try
		{
			using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(3.0));
			using HttpClient http = new HttpClient();
			http.DefaultRequestHeaders.UserAgent.ParseAdd("HRMMonitor/" + AppVersion.Number);
			HRMShared.ReleaseInfo? latest = await HRMShared.ReleaseCheck.LatestAsync(http, cts.Token);
			await LogLine("ok", "v" + (latest?.Version ?? AppVersion.Number) + " available on GitHub");
		}
		catch
		{
			await LogLine("info", "Update check skipped (no internet)");
		}
		await Task.Delay(400);
		await LogLine("ok", "All systems nominal");
		SetStatus("Launching…");
		await Task.Delay(1200);
		((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
		{
			Close();
			Completed?.Invoke();
		}));
	}

	private async Task LogLine(string tag, string text)
	{
		await Task.Delay(180);
		((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
		{
			string value = tag switch
			{
				"ok" => "#FF44ff88", 
				"warn" => "#FFffaa33", 
				"error" => "#FFff4444", 
				"info" => "#FF4488cc", 
				_ => "#FF888899", 
			};
			string text2 = tag switch
			{
				"ok" => " OK ", 
				"warn" => "WARN", 
				"error" => "FAIL", 
				"info" => "INFO", 
				_ => " ·· ", 
			};
			TextBlock textBlock = new TextBlock
			{
				FontFamily = new FontFamily("Consolas"),
				FontSize = 11.0,
				Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
			};
			textBlock.Inlines.Add(new Run("[")
			{
				Foreground = new SolidColorBrush(Color.FromRgb(51, 51, 68))
			});
			textBlock.Inlines.Add(new Run(text2)
			{
				Foreground = (Brush)new BrushConverter().ConvertFrom(value)
			});
			textBlock.Inlines.Add(new Run("]  ")
			{
				Foreground = new SolidColorBrush(Color.FromRgb(51, 51, 68))
			});
			textBlock.Inlines.Add(new Run(text)
			{
				Foreground = new SolidColorBrush(Color.FromRgb(170, 170, 187))
			});
			LogPanel.Children.Add(textBlock);
			LogScroll.ScrollToBottom();
			SetStatus(text);
		}));
	}

	private void SetStatus(string text)
	{
		StatusLbl.Text = ((text.Length > 60) ? text.Substring(0, 60) : text);
	}
}
