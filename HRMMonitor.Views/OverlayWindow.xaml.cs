using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using HRMMonitor.Models;
using HRMMonitor.Services;

namespace HRMMonitor.Views;

public partial class OverlayWindow : Window, IComponentConnector
{
	private const int GraphPoints = 60;

	private readonly int[] _history = new int[60];

	private int _histIdx;

	private bool _hasData;

	private readonly HeartbeatPlayer _heartbeat = new HeartbeatPlayer();

	private readonly DispatcherTimer _shakeTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(40.0)
	};

	private int _shakeSteps;

	private double _shakeOrigLeft;

	private double _shakeOrigTop;

	private readonly Random _rng = new Random();

	private static DateTime _nextCaptureLogAt = DateTime.MinValue;

	public OverlayWindow()
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Expected Obj, but got Unknown
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Expected Obj, but got Unknown
		//IL_006d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		InitializeComponent();
		Rect workArea = SystemParameters.WorkArea;
		Left = workArea.Right - Width - 20.0;
		Top = workArea.Bottom - 200.0;
		_shakeTimer.Tick += ShakeTimer_Tick;
	}

	public void SetBpm(int bpm)
	{
		_history[_histIdx % 60] = bpm;
		_histIdx++;
		_hasData = true;
		BpmLbl.Text = ((bpm > 0) ? bpm.ToString() : "--");
		AppSettings instance = AppSettings.Instance;
		string text2;
		string value;
		if (bpm < instance.BpmHigh)
		{
			if (bpm < instance.BpmMed)
			{
				string text = $"LOW   ▼ {bpm} BPM";
				text2 = text;
				value = "#FF44cc77";
			}
			else
			{
				string text = $"MED   ~ {bpm} BPM";
				text2 = text;
				value = "#FFffaa33";
			}
		}
		else
		{
			string text = $"HIGH  ▲ {bpm} BPM";
			text2 = text;
			value = "#FFff4444";
		}
		BpmLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(value);
		HeartLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(value);
		TierLbl.Text = text2;
		TierLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(value);
		_heartbeat.SetBpm(bpm);
		if (instance.ShakeEnabled && bpm >= instance.BpmHigh && !_shakeTimer.IsEnabled)
		{
			StartShake();
		}
		else if (bpm < instance.BpmHigh && _shakeTimer.IsEnabled)
		{
			StopShake();
		}
		DrawGraph(bpm);
	}

	public void SetDevUser(string username)
	{
		if (string.IsNullOrEmpty(username))
		{
			DevBadge.Visibility = Visibility.Collapsed;
			return;
		}
		DevLbl.Text = "DEVELOPER  •  " + username;
		DevBadge.Visibility = Visibility.Visible;
	}

	public void SetSoundEnabled(bool on)
	{
		_heartbeat.Enabled = on;
	}

	public void SetTrack(string track, string artist)
	{
		if (string.IsNullOrEmpty(track))
		{
			TrackLbl.Visibility = Visibility.Collapsed;
			return;
		}
		TrackLbl.Text = (string.IsNullOrEmpty(artist) ? ("♪  " + track) : ("♪  " + track + "  —  " + artist));
		TrackLbl.Visibility = Visibility.Visible;
	}

	public void SetVrStats(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			VrStatsLbl.Visibility = Visibility.Collapsed;
			return;
		}
		VrStatsLbl.Text = text.Trim();
		VrStatsLbl.Visibility = Visibility.Visible;
	}

	public OverlayFrame? CaptureFrame()
	{
		if (!Dispatcher.CheckAccess())
		{
			return Dispatcher.Invoke(CaptureFrame);
		}
		if (!IsVisible || WindowState == WindowState.Minimized)
		{
			CaptureLog($"skip visible={IsVisible} state={WindowState}");
			return null;
		}
		try
		{
			int width = (int)Math.Ceiling(RootBorder.ActualWidth);
			int height = (int)Math.Ceiling(RootBorder.ActualHeight);
			if (width <= 0 || height <= 0)
			{
				CaptureLog($"skip size={width}x{height}");
				return null;
			}
			RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96.0, 96.0, PixelFormats.Pbgra32);
			bitmap.Render(RootBorder);
			int stride = width * 4;
			byte[] pixels = new byte[stride * height];
			bitmap.CopyPixels(pixels, stride, 0);
			return new OverlayFrame(width, height, pixels);
		}
		catch (Exception ex)
		{
			CaptureLog("error " + ex.GetType().Name + ": " + ex.Message);
			return null;
		}
	}

	private static void CaptureLog(string message)
	{
		if (DateTime.UtcNow < _nextCaptureLogAt)
		{
			return;
		}
		_nextCaptureLogAt = DateTime.UtcNow.AddSeconds(10);
		try
		{
			File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hrm-vr-debug.log"), $"{DateTime.Now:O} capture {message}\r\n");
		}
		catch
		{
		}
	}

	private void DrawGraph(int latestBpm)
	{
		//IL_0152: Unknown result type (might be due to invalid IL or missing references)
		GraphCanvas.Children.Clear();
		if (!_hasData)
		{
			return;
		}
		double num = ((GraphCanvas.ActualWidth > 0.0) ? GraphCanvas.ActualWidth : 192.0);
		double actualHeight = GraphCanvas.ActualHeight;
		int[] array = new int[60];
		for (int i = 0; i < 60; i++)
		{
			array[i] = _history[(_histIdx - 60 + i + 120) % 60];
		}
		int num2 = array.Max();
		int num3 = array.Min();
		if (num2 == num3)
		{
			num2 = num3 + 1;
		}
		double num4 = num / 59.0;
		Polyline polyline = new Polyline
		{
			StrokeThickness = 1.5
		};
		AppSettings instance = AppSettings.Instance;
		string value;
		if (latestBpm >= instance.BpmHigh)
		{
			value = "#FFff4444";
		}
		else
		{
			value = ((latestBpm >= instance.BpmMed) ? "#FFffaa33" : "#FF44cc77");
		}
		polyline.Stroke = (Brush)new BrushConverter().ConvertFrom(value);
		for (int j = 0; j < 60; j++)
		{
			if (array[j] != 0)
			{
				double num5 = (double)j * num4;
				double num6 = actualHeight - (double)(array[j] - num3) / (double)(num2 - num3) * (actualHeight - 4.0) - 2.0;
				polyline.Points.Add(new Point(num5, num6));
			}
		}
		GraphCanvas.Children.Add(polyline);
		if (instance.BpmMed > num3 && instance.BpmMed < num2)
		{
			double num7 = actualHeight - (double)(instance.BpmMed - num3) / (double)(num2 - num3) * (actualHeight - 4.0) - 2.0;
			Line element = new Line
			{
				X1 = 0.0,
				X2 = num,
				Y1 = num7,
				Y2 = num7,
				Stroke = new SolidColorBrush(Color.FromArgb(60, byte.MaxValue, 170, 51)),
				StrokeThickness = 0.5,
				StrokeDashArray = new DoubleCollection { 4.0, 4.0 }
			};
			GraphCanvas.Children.Add(element);
		}
	}

	private void StartShake()
	{
		_shakeOrigLeft = Left;
		_shakeOrigTop = Top;
		_shakeSteps = 0;
		_shakeTimer.Start();
	}

	private void StopShake()
	{
		_shakeTimer.Stop();
		Left = _shakeOrigLeft;
		Top = _shakeOrigTop;
	}

	private void ShakeTimer_Tick(object? sender, EventArgs e)
	{
		_shakeSteps++;
		if (_shakeSteps >= 8)
		{
			Left = _shakeOrigLeft;
			Top = _shakeOrigTop;
			_shakeSteps = 0;
		}
		else
		{
			double num = 3.0;
			Left = _shakeOrigLeft + (_rng.NextDouble() * 2.0 - 1.0) * num;
			Top = _shakeOrigTop + (_rng.NextDouble() * 2.0 - 1.0) * num;
		}
	}

	private void Window_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
	{
		Topmost = !Topmost;
		RootBorder.BorderBrush = (Topmost ? new SolidColorBrush(Color.FromRgb(46, 46, 72)) : new SolidColorBrush(Color.FromRgb(byte.MaxValue, 170, 51)));
	}

	protected override void OnClosed(EventArgs e)
	{
		_shakeTimer.Stop();
		_heartbeat.Dispose();
		base.OnClosed(e);
	}

	private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		_shakeOrigLeft = Left;
		_shakeOrigTop = Top;
		DragMove();
		_shakeOrigLeft = Left;
		_shakeOrigTop = Top;
	}
}
