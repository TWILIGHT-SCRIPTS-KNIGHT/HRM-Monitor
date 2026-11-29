using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using HRMMonitor.Models;
using HRMMonitor.Services;

namespace HRMMonitor.Views;

public partial class ViewerWindow : Window, IComponentConnector
{
	private readonly string _roomCode;

	private readonly SharingService _sharing = new SharingService();

	private readonly OscService? _osc;

	private readonly HeartbeatPlayer _heartbeat = new HeartbeatPlayer();

	private Action<string, int>? _onGroupBpm;

	private readonly DispatcherTimer _heartTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(600.0)
	};

	private bool _heartBig;

	private readonly DispatcherTimer _shakeTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(40.0)
	};

	private int _shakeSteps;

	private double _shakeOrigLeft;

	private double _shakeOrigTop;

	private readonly Random _rng = new Random();

	private int _lastBpm;

	public ViewerWindow(string roomCode, OscService? osc = null, Action<string, int>? onGroupBpm = null)
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected Obj, but got Unknown
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Expected Obj, but got Unknown
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
		InitializeComponent();
		_roomCode = roomCode.ToUpperInvariant();
		_osc = osc;
		_onGroupBpm = onGroupBpm;
		FriendLbl.Text = "Partner  " + _roomCode;
		Rect workArea = SystemParameters.WorkArea;
		Left = workArea.Right - Width - 20.0;
		Top = workArea.Bottom - 360.0;
		_heartTimer.Tick += HeartTimer_Tick;
		_heartTimer.Start();
		_shakeTimer.Tick += ShakeTimer_Tick;
		_heartbeat.Enabled = AppSettings.Instance.HeartbeatSoundEnabled;
		_sharing.BpmReceived += OnBpmReceived;
		_sharing.StatusChanged += OnStatusChanged;
		_sharing.StartViewingAsync(_roomCode);
	}

	private void OnBpmReceived(int bpm)
	{
		AppSettings instance = AppSettings.Instance;
		if (instance.FriendHrOscEnabled && _osc != null && bpm > 0)
		{
			_osc.UpdateTarget(instance.OscIp, instance.OscPort);
			_osc.SendBpm(bpm, instance.FriendHrOscParam, "");
		}
		_onGroupBpm?.Invoke(_roomCode, bpm);
		((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
		{
			UpdateBpm(bpm);
		}));
	}

	private void UpdateBpm(int bpm)
	{
		_lastBpm = bpm;
		BpmLbl.Text = ((bpm > 0) ? bpm.ToString() : "--");
		AppSettings instance = AppSettings.Instance;
		int bpmHigh = instance.BpmHigh;
		int bpmMed = instance.BpmMed;
		string text2;
		string value;
		if (bpm < bpmHigh)
		{
			if (bpm < bpmMed)
			{
				string text = $"LOW   v {bpm} BPM";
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
			string text = $"HIGH  ^ {bpm} BPM";
			text2 = text;
			value = "#FFff4444";
		}
		Brush foreground = (Brush)new BrushConverter().ConvertFrom(value);
		BpmLbl.Foreground = foreground;
		HeartLbl.Foreground = foreground;
		StatusLbl.Text = text2;
		StatusLbl.Foreground = foreground;
		_heartTimer.Interval = ((bpm > 0) ? TimeSpan.FromMilliseconds(Math.Max(150, 60000 / bpm / 2)) : TimeSpan.FromMilliseconds(600.0));
		_heartbeat.SetBpm(bpm);
		if (bpm >= bpmHigh && !_shakeTimer.IsEnabled)
		{
			StartShake();
		}
		else if (bpm < bpmHigh && _shakeTimer.IsEnabled)
		{
			StopShake();
		}
	}

	private void OnStatusChanged(string status)
	{
		((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
		{
			var (value, text) = status switch
			{
				"connected" => ("#FF44cc77", "live"), 
				"connecting" => ("#FFffaa33", "connecting..."), 
				"reconnecting" => ("#FFffaa33", "reconnecting..."), 
				"error" => ("#FFff4444", "connection error"), 
				_ => ("#FF333344", "disconnected"), 
			};
			ConnDot.Fill = (Brush)new BrushConverter().ConvertFrom(value);
			ConnLbl.Text = text;
			ConnLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(value);
			if (status == "connected")
			{
				StatusLbl.Text = "waiting for data...";
			}
		}));
	}

	private void HeartTimer_Tick(object? sender, EventArgs e)
	{
		_heartBig = !_heartBig;
		DoubleAnimation animation = new DoubleAnimation(_heartBig ? 1.25 : 1.0, TimeSpan.FromMilliseconds(100.0))
		{
			EasingFunction = new SineEase
			{
				EasingMode = EasingMode.EaseOut
			}
		};
		HeartScale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
		HeartScale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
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
		double num = Math.Min(4.0, 2.0 + (double)(_lastBpm - AppSettings.Instance.BpmHigh) / 30.0);
		if (_shakeSteps >= 8)
		{
			Left = _shakeOrigLeft;
			Top = _shakeOrigTop;
			_shakeSteps = 0;
		}
		else
		{
			Left = _shakeOrigLeft + (_rng.NextDouble() * 2.0 - 1.0) * num;
			Top = _shakeOrigTop + (_rng.NextDouble() * 2.0 - 1.0) * num;
		}
	}

	private void CloseBtn_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		_shakeOrigLeft = Left;
		_shakeOrigTop = Top;
		DragMove();
		_shakeOrigLeft = Left;
		_shakeOrigTop = Top;
	}

	private void Window_Closing(object sender, CancelEventArgs e)
	{
		_heartTimer.Stop();
		_shakeTimer.Stop();
		_heartbeat.Dispose();
		_sharing.StopViewing();
		_sharing.Dispose();
	}
}
