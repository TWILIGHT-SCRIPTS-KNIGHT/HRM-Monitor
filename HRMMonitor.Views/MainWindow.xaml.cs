using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using HRMMonitor.Models;
using HRMMonitor.Services;

namespace HRMMonitor.Views;

public partial class MainWindow : Window, IComponentConnector
{
	private readonly HeartRateService _heart = new HeartRateService();

	private readonly OscService _osc = new OscService();

	private readonly SharingService _sharing = new SharingService();

	private readonly SpotifyService _spotify = new SpotifyService();

	private readonly SteamVrService _steamvr = new SteamVrService();

	private readonly UpdateService _updater = new UpdateService();

	private readonly LicenseService _license = new LicenseService();

	private readonly HeartixExtrasService _extras = new HeartixExtrasService();

	private readonly DiscordPresenceService _discord = new DiscordPresenceService();

	private FeatureSettings _extrasSettings = new FeatureSettings();

	private DispatcherTimer? _extrasTimer;

	private readonly List<(string Id, string Name)> _scannedDevices = new List<(string, string)>();

	private bool _running;

	private OverlayWindow? _overlay;

	private int _lastBpm;

	private string _lastTrack = "";

	private string _lastArtist = "";

	private bool _suppressChanges;

	private readonly Dictionary<string, TextBox> _vrNameBoxes = new Dictionary<string, TextBox>();

	private readonly Dictionary<string, TextBox> _vrParamBoxes = new Dictionary<string, TextBox>();

	private readonly Dictionary<string, CheckBox> _vrShowBoxes = new Dictionary<string, CheckBox>();

	private readonly Dictionary<string, CheckBox> _vrChatboxBoxes = new Dictionary<string, CheckBox>();

	private readonly Dictionary<string, CheckBox> _vrOscBoxes = new Dictionary<string, CheckBox>();

	private List<VrDeviceStat> _vrStats = new List<VrDeviceStat>();

	public MainWindow()
	{
		_suppressChanges = true;
		InitializeComponent();
		LocationChanged += (object? _, EventArgs _) => UpdateBlurBackdrop();
		SizeChanged += (object? _, SizeChangedEventArgs _) =>
		{
			UpdateBlurClip();
			UpdateBlurBackdrop();
		};
		BlurLayer.SizeChanged += (object? _, SizeChangedEventArgs _) => UpdateBlurClip();
		BuildVrStatsRows();
		MigrateSettings();
		LoadSettings();
		LoadExtrasSettings();
		WireServices();
		StartExtrasTimer();
		if (AppSettings.Instance.HrAutoConnect)
		{
			_heart.Start();
		}
		_updater.Start();
		_license.Start();
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		GlassWindow.SetBackdrop(this, GlassWindow.Backdrop.Tinted);
		if (_trueTransparency)
		{
			// The backdrop capture needs a window handle, which only exists from here on.
			ApplyTrueTransparency(true);
		}
	}

	private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
	{
		if (e.ClickCount == 2)
		{
			ToggleMaximize();
			return;
		}
		if (e.ButtonState != System.Windows.Input.MouseButtonState.Pressed)
		{
			return;
		}
		try
		{
			// DragMove throws if the button is released mid-call or the window
			// changes state; a failed drag must not take the app down.
			DragMove();
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void Minimize_Click(object sender, RoutedEventArgs e)
	{
		WindowState = WindowState.Minimized;
	}

	private void Maximize_Click(object sender, RoutedEventArgs e)
	{
		ToggleMaximize();
	}

	private void Close_Click(object sender, RoutedEventArgs e)
	{
		Close();
	}

	private bool _isMaximised;

	private Rect _restoreBounds;

	// A layered borderless window treats WindowState.Maximized as "cover the whole
	// screen", taskbar included, so maximise is done by hand against the work area.
	private void ToggleMaximize()
	{
		if (_isMaximised)
		{
			Left = _restoreBounds.Left;
			Top = _restoreBounds.Top;
			Width = _restoreBounds.Width;
			Height = _restoreBounds.Height;
			_isMaximised = false;
			return;
		}

		_restoreBounds = new Rect(Left, Top, Width, Height);
		Rect workArea = SystemParameters.WorkArea;
		Left = workArea.Left;
		Top = workArea.Top;
		Width = workArea.Width;
		Height = workArea.Height;
		_isMaximised = true;
	}

	private void ResizeGrip_DragDelta(object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
	{
		Width = Math.Max(MinWidth, ActualWidth + e.HorizontalChange);
		Height = Math.Max(MinHeight, ActualHeight + e.VerticalChange);
		_isMaximised = false;
	}

	private void BuildVrStatsRows()
	{
		VrStatsRowsPanel.Children.Clear();
		_vrNameBoxes.Clear();
		_vrParamBoxes.Clear();
		_vrShowBoxes.Clear();
		_vrChatboxBoxes.Clear();
		_vrOscBoxes.Clear();
		Brush labelBrush = (Brush)new BrushConverter().ConvertFrom("#FF888899");
		AddVrColumnHeaders(labelBrush);
		foreach (VrRoleDefinition role in VrStatsRoles.All)
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 5.0)
			};
			AddVrColumns(grid);
			TextBlock label = new TextBlock
			{
				Text = role.Label,
				Foreground = labelBrush,
				FontSize = 11.0,
				VerticalAlignment = VerticalAlignment.Center
			};
			Grid.SetColumn(label, 0);
			grid.Children.Add(label);
			TextBox nameBox = new TextBox
			{
				Height = 24.0,
				Margin = new Thickness(4.0, 0.0, 4.0, 0.0),
				Tag = role.Key,
				ToolTip = "Custom display name"
			};
			nameBox.TextChanged += VrStatsText_Changed;
			Grid.SetColumn(nameBox, 1);
			grid.Children.Add(nameBox);
			_vrNameBoxes[role.Key] = nameBox;
			TextBox paramBox = new TextBox
			{
				Height = 24.0,
				Margin = new Thickness(4.0, 0.0, 4.0, 0.0),
				Tag = role.Key,
				ToolTip = "OSC avatar parameter"
			};
			paramBox.TextChanged += VrStatsText_Changed;
			Grid.SetColumn(paramBox, 2);
			grid.Children.Add(paramBox);
			_vrParamBoxes[role.Key] = paramBox;
			CheckBox showBox = new CheckBox
			{
				Content = "Overlay",
				VerticalAlignment = VerticalAlignment.Center,
				Tag = role.Key,
				FontSize = 10.0
			};
			showBox.Checked += VrShow_Changed;
			showBox.Unchecked += VrShow_Changed;
			Grid.SetColumn(showBox, 3);
			grid.Children.Add(showBox);
			_vrShowBoxes[role.Key] = showBox;
			CheckBox chatboxBox = new CheckBox
			{
				Content = "Chatbox",
				VerticalAlignment = VerticalAlignment.Center,
				Tag = role.Key,
				FontSize = 10.0
			};
			chatboxBox.Checked += VrChatbox_Changed;
			chatboxBox.Unchecked += VrChatbox_Changed;
			Grid.SetColumn(chatboxBox, 4);
			grid.Children.Add(chatboxBox);
			_vrChatboxBoxes[role.Key] = chatboxBox;
			CheckBox oscBox = new CheckBox
			{
				Content = "OSC",
				VerticalAlignment = VerticalAlignment.Center,
				Tag = role.Key,
				FontSize = 10.0
			};
			oscBox.Checked += VrOsc_Changed;
			oscBox.Unchecked += VrOsc_Changed;
			Grid.SetColumn(oscBox, 5);
			grid.Children.Add(oscBox);
			_vrOscBoxes[role.Key] = oscBox;
			VrStatsRowsPanel.Children.Add(grid);
		}
	}

	private static void AddVrColumns(Grid grid)
	{
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(84.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(52.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(58.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(40.0)
		});
	}

	private void AddVrColumnHeaders(Brush brush)
	{
		Grid header = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
		};
		AddVrColumns(header);
		string[] labels = new string[6] { "Device", "Display name", "OSC param", "Overlay", "Chatbox", "OSC" };
		for (int i = 0; i < labels.Length; i++)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = labels[i],
				Foreground = brush,
				FontSize = 10.0,
				VerticalAlignment = VerticalAlignment.Center
			};
			if (i == 1 || i == 2)
			{
				textBlock.Margin = new Thickness(4.0, 0.0, 0.0, 0.0);
			}
			Grid.SetColumn(textBlock, i);
			header.Children.Add(textBlock);
		}
		VrStatsRowsPanel.Children.Add(header);
	}

	private static void MigrateSettings()
	{
		string chatboxTemplate = AppSettings.Instance.ChatboxTemplate;
		if (chatboxTemplate == "{icon} {bpm} BPM [{bar}]" || chatboxTemplate == "{icon} {bpm} BPM  [{bar}]" || (chatboxTemplate.Contains("{track}") && !chatboxTemplate.Contains("\n")))
		{
			AppSettings.Instance.ChatboxTemplate = "{icon} {bpm} BPM  ( {tier} )\n[{bar}]{track}";
		}
	}

	private void LoadSettings()
	{
		_suppressChanges = true;
		AppSettings instance = AppSettings.Instance;
		InvisibleChatboxCheck.IsChecked = instance.InvisibleChatbox;
		UnicodeEmojiCheck.IsChecked = instance.UnicodeEmojiMode;
		HrAutoConnectCheck.IsChecked = instance.HrAutoConnect;
		OscCheck.IsChecked = instance.OscEnabled;
		ChatboxCheck.IsChecked = instance.ChatboxEnabled;
		ChatboxTemplate.Text = instance.ChatboxTemplate;
		OscIpBox.Text = instance.OscIp;
		OscPortBox.Text = instance.OscPort.ToString();
		HrParamBox.Text = instance.OscHrParam;
		PctParamBox.Text = instance.OscPctParam;
		ShareCheck.IsChecked = instance.SharingEnabled;
		RoomCodeLbl.Text = instance.RoomCode;
		SpotifyCheck.IsChecked = instance.SpotifyEnabled;
		SpClientId.Text = instance.SpotifyClientId;
		SpClientSecret.Password = instance.SpotifyClientSecret;
		SpRedirectUri.Text = instance.SpotifyRedirectUri;
		SteamVrCheck.IsChecked = instance.SteamVrEnabled;
		VrRaiseToViewCheck.IsChecked = instance.VrRaiseToView;
		VrLeftHand.IsChecked = instance.VrHand != "Right";
		VrRightHand.IsChecked = instance.VrHand == "Right";
		VrSizeSlider.Value = instance.VrOverlaySize;
		VrSizeLbl.Text = $"{(int)(instance.VrOverlaySize * 100f)}cm";
		VrRotSlider.Value = instance.VrRotation;
		VrRotLbl.Text = $"{instance.VrRotation:F0}°";
		VrPitchSlider.Value = instance.VrPitch;
		VrPitchLbl.Text = $"{instance.VrPitch:F0}°";
		VrYawSlider.Value = instance.VrYaw;
		VrYawLbl.Text = $"{instance.VrYaw:F0}°";
		BpmHighBox.Text = instance.BpmHigh.ToString();
		BpmMedBox.Text = instance.BpmMed.ToString();
		OpacitySlider.Value = instance.OverlayOpacity;
		OpacityLbl.Text = $"{instance.OverlayOpacity:P0}";
		ShakeCheck.IsChecked = instance.ShakeEnabled;
		SoundCheck.IsChecked = instance.HeartbeatSoundEnabled;
		TrayHideCheck.IsChecked = instance.HideToTray;
		LicenseKeyBox.Text = instance.LicenseKey;
		if (DiscordAppIdResolver.HasManualId(instance) && !instance.DiscordPresenceEnabled)
		{
			// A manual application id is everything Discord needs, so launch connects on its own.
			instance.DiscordPresenceEnabled = true;
		}
		DiscordPresenceCheck.IsChecked = instance.DiscordPresenceEnabled;
		DiscordDetailsBox.Text = instance.DiscordDetailsTemplate;
		DiscordStateBox.Text = instance.DiscordStateTemplate;
		DiscordElapsedCheck.IsChecked = instance.DiscordShowElapsed;
		SelectDiscordActivityType(instance.DiscordActivityType);
		DiscordClientIdBox.Text = instance.DiscordClientId;
		DiscordManualIdCheck.IsChecked = instance.DiscordUseManualAppId;
		DiscordClientIdBox.IsEnabled = instance.DiscordUseManualAppId;
		_discord.AppIdResolver = DiscordAppIdResolver.ResolveAsync;
		_discord.Configure(instance.DiscordPresenceEnabled, EffectiveDiscordClientId(instance));
		_discord.SetTrack(_lastTrack, _lastArtist);
		DevTagCheck.IsChecked = instance.ShowDevTag;
		ThemeDark.IsChecked = instance.Theme == "Dark";
		ThemeDarker.IsChecked = instance.Theme == "Darker";
		ThemeOled.IsChecked = instance.Theme == "OLED";
		BuildAccentSwatches();
			ApplyAccent(instance.AccentColor);
			if (AboutVersionLbl != null)
			{
				AboutVersionLbl.Text = "HRM Monitor " + AppVersion.Display;
			}
			ApplyFont(AppSettings.Instance.UiFont);
			ApplyInterfaceScale(AppSettings.Instance.UiScalePercent, updateSlider: true);
			ApplyGlassOpacity(AppSettings.Instance.GlassOpacityPercent, updateSlider: true);
			TrueTransparencyCheck.IsChecked = instance.TrueTransparency;
			ApplyTrueTransparency(instance.TrueTransparency);
		ApplyTheme(instance.Theme);
		foreach (ComboBoxItem item in (IEnumerable)PronounBox.Items)
		{
			if (item.Content.ToString() == instance.Pronoun)
			{
				PronounBox.SelectedItem = item;
				break;
			}
		}
		if (PronounBox.SelectedItem == null)
		{
			PronounBox.SelectedIndex = 0;
		}
		ViewerCodeBox.Text = instance.ViewerRoomCode;
		GroupCodesBox.Text = instance.GroupRoomCodes.Replace(",", "\n");
		FriendHrOscCheck.IsChecked = instance.FriendHrOscEnabled;
		FriendHrParamBox.Text = instance.FriendHrOscParam;
		_osc.Configure(instance.OscIp, instance.OscPort);
		UpdatePreview();
		_suppressChanges = false;
	}

	private void WireServices()
	{
		_heart.StatusChanged += (string status) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
				UpdateConnStatus(status);
				MainWindow mainWindow = this;
				Ellipse statusHrDot = StatusHrDot;
				TextBlock statusHrLbl = StatusHrLbl;
				string color = ((status == "connected") ? "green" : ((status == "connecting" || status == "reconnecting" || status == "scanning") ? "orange" : "dim"));
				mainWindow.SetStatus(statusHrDot, statusHrLbl, color, "Heart: " + status);
				HrBleStatusLbl.Text = (status == "connected") ? ("Connected: " + (_heart.DeviceName ?? "monitor")) : status;
				HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(color switch
				{
					"green" => "#FF44cc77", 
					"orange" => "#FFffaa33", 
					"red" => "#FFff4444", 
					_ => "#FF888899", 
				});
			}));
		};
		_heart.BpmReceived += (int bpm) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
				OnBpmReceived(bpm);
			}));
		};
		_discord.StatusChanged += (string status) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				DiscordStatusLbl.Text = status;
			}), Array.Empty<object>());
		};
		_spotify.StatusChanged += (string status) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				MainWindow mainWindow = this;
				Ellipse statusSpotifyDot = StatusSpotifyDot;
				TextBlock statusSpotifyLbl = StatusSpotifyLbl;
				string color = ((status == "connected") ? "blue" : ((status == "authorizing") ? "orange" : "dim"));
				mainWindow.SetStatus(statusSpotifyDot, statusSpotifyLbl, color, "Spotify: " + status);
			}), Array.Empty<object>());
		};
		_spotify.TrackChanged += (TrackInfo? info) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
				_lastTrack = info?.TrackName ?? "";
				_lastArtist = info?.ArtistName ?? "";
				_discord.SetTrack(_lastTrack, _lastArtist);
				UpdatePreview();
				_overlay?.SetTrack(_lastTrack, _lastArtist);
				if (info != null && info.IsPlaying)
				{
					SetStatus(StatusSpotifyDot, StatusSpotifyLbl, "blue", ("Spotify: " + _lastTrack).Truncate(24));
				}
			}));
		};
		_steamvr.ModeChanged += (string mode) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
			}));
		};
		_steamvr.DeviceStatsChanged += delegate
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				_vrStats = _steamvr.Devices.ToList();
				_extras.VrStats = _vrStats;
				UpdateVrStatsUi();
				SendVrStatsOsc();
				UpdatePreview();
			}), Array.Empty<object>());
		};
		_updater.UpdateAvailable += (HRMShared.ReleaseInfo release) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
				ShowUpdateWindow(release);
			}));
		};
		_license.StatusChanged += (LicenseStatus s) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				UpdateLicenseBadge(s);
				UpdateStatusPanel();
			}), Array.Empty<object>());
		};
		_license.SecondsRemainingChanged += (int sec) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				UpdateFreeTimer(sec);
			}), Array.Empty<object>());
		};
	}

	private void OnBpmReceived(int bpm)
	{
		_lastBpm = bpm;
		_extras.RecordBpm(bpm);
		_discord.SetBpm(bpm);
		_steamvr.SetBpm(bpm);
		_overlay?.SetBpm(bpm);
		AppSettings instance = AppSettings.Instance;
		if (instance.OscEnabled)
		{
			_osc.SendBpm(bpm, instance.OscHrParam, instance.OscPctParam);
		}
		if (instance.ChatboxEnabled)
		{
			_osc.SendChatbox(BuildChatboxMessage(bpm));
		}
		if (instance.SharingEnabled)
		{
			_sharing.PublishBpmAsync(instance.RoomCode, bpm);
		}
	}

	private void UpdatePreview()
	{
		string text = BuildChatboxMessage(_lastBpm);
		ChatboxPreview.Text = string.IsNullOrWhiteSpace(text)
			? "\u2014  nothing yet: press START OVERLAY to preview the live chatbox line"
			: text;
	}

	private string BuildChatboxMessage(int bpm)
	{
		AppSettings instance = AppSettings.Instance;
		bool invisible = instance.InvisibleChatbox && _license.IsPremium;
		int limit = invisible ? 140 : 144;
		string? devTag = GetDevTag();
		string text;
		if (_extrasSettings.UseRichLayout)
		{
			text = _extras.Build((bpm > 0) ? new int?(bpm) : null, _extrasSettings, devTag, limit);
		}
		else
		{
			text = AppendDevTag(BuildSimpleChatboxMessage(bpm), devTag, limit);
		}
		if (invisible)
		{
			text = "\u200b\u2063\u2064\ufeff" + text;
		}
		return text;
	}

	private string BuildSimpleChatboxMessage(int bpm)
	{
		AppSettings instance = AppSettings.Instance;
		int bpmHigh = instance.BpmHigh;
		int bpmMed = instance.BpmMed;
		bool unicodeEmojiMode = instance.UnicodeEmojiMode;
		string newValue;
		string newValue2;
		if (bpm >= bpmHigh)
		{
			newValue = (unicodeEmojiMode ? "HIGH ▲" : "HIGH");
			newValue2 = (unicodeEmojiMode ? "❤!!" : "<!>");
		}
		else if (bpm >= bpmMed)
		{
			newValue = (unicodeEmojiMode ? "MED  ~" : "MED");
			newValue2 = (unicodeEmojiMode ? "♥~" : "<3~");
		}
		else
		{
			newValue = (unicodeEmojiMode ? "LOW  ▼" : "LOW");
			newValue2 = (unicodeEmojiMode ? "♡" : "<3");
		}
		int num = ((bpm > 0) ? Math.Clamp((int)Math.Round((double)bpm / 220.0 * 12.0), 0, 12) : 0);
		string newValue3 = new string('=', num) + new string('-', 12 - num);
		string text = (unicodeEmojiMode ? "♪ " : ">> ");
		string newValue4 = (string.IsNullOrEmpty(_lastTrack) ? "" : ("\n" + text + _lastTrack).Truncate(36));
		string newValue5 = (string.IsNullOrEmpty(_lastArtist) ? "" : ("\n   " + _lastArtist).Truncate(36));
		string hardware = HardwareLineBuilder.Build(_extras.CurrentHardware, _extrasSettings);
		string app = MediaAppNames.Display(_extras.Current?.AppName);
		return instance.ChatboxTemplate.Replace("{bpm}", (bpm > 0) ? bpm.ToString() : "--").Replace("{bar}", newValue3).Replace("{tier}", newValue)
			.Replace("{icon}", newValue2)
			.Replace("{track}", newValue4)
			.Replace("{artist}", newValue5)
			.Replace("{pronoun}", instance.Pronoun)
			.Replace("{app}", app)
			.Replace("{hardware}", hardware)
			.TrimEnd();
	}

	private string? GetDevTag()
	{
		if (!_license.IsPremium || _license.ActiveDevSlot <= 0)
		{
			return null;
		}
		if (_license.ActiveDevSlot <= 3 && !AppSettings.Instance.ShowDevTag)
		{
			return null;
		}
		string username = DevKeyManager.GetUsername(_license.ActiveDevSlot);
		return string.IsNullOrWhiteSpace(username) ? null : username.Trim();
	}

	private static string AppendDevTag(string text, string? devTag, int limit)
	{
		if (string.IsNullOrWhiteSpace(devTag))
		{
			return text;
		}
		string suffix = "\n[DEV] " + devTag;
		if (suffix.Length >= limit)
		{
			return suffix.Substring(0, limit);
		}
		text = text.TrimEnd();
		int available = limit - suffix.Length;
		if (text.Length > available)
		{
			text = ((available > 0) ? (text.Substring(0, available - 1).TrimEnd() + "…") : "");
		}
		return text + suffix;
	}

	private void SetStatus(Ellipse dot, TextBlock lbl, string color, string text)
	{
		string value = color switch
		{
			"green" => "#FF44cc77", 
			"orange" => "#FFffaa33", 
			"red" => "#FFff4444", 
			"blue" => "#FF4488cc", 
			_ => "#FF333344", 
		};
		dot.Fill = (Brush)new BrushConverter().ConvertFrom(value);
		lbl.Text = text;
		lbl.Foreground = (Brush)new BrushConverter().ConvertFrom(value);
	}

	private void UpdateStatusPanel()
	{
		AppSettings instance = AppSettings.Instance;
		SetStatus(StatusOscDot, StatusOscLbl, (_running && instance.OscEnabled) ? "blue" : "dim", (_running && instance.OscEnabled) ? "OSC: active" : "OSC: off");
		SetStatus(StatusChatboxDot, StatusChatboxLbl, (_running && instance.ChatboxEnabled) ? "blue" : "dim", (_running && instance.ChatboxEnabled) ? "Chatbox: on" : "Chatbox: off");
		SetStatus(StatusSharingDot, StatusSharingLbl, (_running && instance.SharingEnabled) ? "green" : "dim", (_running && instance.SharingEnabled) ? "Sharing: on" : "Sharing: off");
		MainWindow mainWindow = this;
		Ellipse statusLicenseDot = StatusLicenseDot;
		TextBlock statusLicenseLbl = StatusLicenseLbl;
		string color = (_license.IsPremium ? "green" : "blue");
		string text;
		if (_license.IsPremium)
		{
			text = ((_license.ActiveDevSlot > 0) ? ("Dev: " + DevKeyManager.GetUsername(_license.ActiveDevSlot)) : "Premium");
		}
		else
		{
			text = "Free tier";
		}
		mainWindow.SetStatus(statusLicenseDot, statusLicenseLbl, color, text);
	}

	private void UpdateConnStatus(string status)
	{
		var (value, text) = status switch
		{
			"connected" => ("#FF44cc77", "connected"), 
			"connecting" => ("#FFffaa33", "connecting…"), 
			"reconnecting" => ("#FFffaa33", "reconnecting…"), 
			"scanning" => ("#FFffaa33", "scanning…"), 
			"scan complete" => ("#FFffaa33", "scan complete"), 
			"no devices found" => ("#FFff4444", "no devices found"), 
			_ when status.StartsWith("error") => ("#FFff4444", status), 
			_ => ("#FF333344", "disconnected"), 
		};
		ConnDot.Fill = (Brush)new BrushConverter().ConvertFrom(value);
		ConnLbl.Text = text;
		ConnLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(value);
	}

	private void LoadExtrasSettings()
	{
		_extrasSettings = FeatureStore.Load();
		_suppressChanges = true;
		ExtrasRichCheck.IsChecked = _extrasSettings.UseRichLayout;
		ExtrasStatusCheck.IsChecked = _extrasSettings.StatusEnabled;
		ExtrasStatusesBox.Text = _extrasSettings.Statuses;
		ExtrasEmojiCheck.IsChecked = _extrasSettings.UseEmojis;
		ExtrasCyberCheck.IsChecked = _extrasSettings.Cyberpunk;
		ExtrasStatusIconCheck.IsChecked = _extrasSettings.StatusIcon;
		ExtrasNowPlayingCheck.IsChecked = _extrasSettings.ShowNowPlaying;
		ExtrasNowPlayingAppCheck.IsChecked = _extrasSettings.ShowNowPlayingApp;
		ExtrasMusicProgressCheck.IsChecked = _extrasSettings.ShowMusicProgress;
		SelectMusicBarStyle(_extrasSettings.MusicProgressStyle);
		ExtrasMusicBarWidthBox.Text = _extrasSettings.MusicProgressWidth.ToString();
		ExtrasMusicFillBox.Text = _extrasSettings.MusicProgressCustomFilled;
		ExtrasMusicEmptyBox.Text = _extrasSettings.MusicProgressCustomEmpty;
		ExtrasMusicTimeCheck.IsChecked = _extrasSettings.MusicProgressShowTime;
		ExtrasCleanTitleCheck.IsChecked = _extrasSettings.CleanTitle;
		ExtrasTimeCheck.IsChecked = _extrasSettings.ShowTime;
		ExtrasWeatherCheck.IsChecked = _extrasSettings.ShowWeather;
		ExtrasTownCheck.IsChecked = _extrasSettings.ShowTown;
		ExtrasLyricsCheck.IsChecked = _extrasSettings.ShowLyrics;
		ExtrasTrendCheck.IsChecked = _extrasSettings.ShowTrend;
		ExtrasAvgCheck.IsChecked = _extrasSettings.ShowAverage;
		ExtrasManualLocCheck.IsChecked = _extrasSettings.UseManualLocation;
		ExtrasZipBox.Text = _extrasSettings.Zip;
		ExtrasStateBox.Text = _extrasSettings.State;
		ExtrasHardwareCheck.IsChecked = _extrasSettings.SendHardwareSpecs;
		ExtrasHwCpuUsageCheck.IsChecked = _extrasSettings.ShowCpuUsage;
		ExtrasHwCpuTempCheck.IsChecked = _extrasSettings.ShowCpuTemp;
		ExtrasHwGpuUsageCheck.IsChecked = _extrasSettings.ShowGpuUsage;
		ExtrasHwGpuTempCheck.IsChecked = _extrasSettings.ShowGpuTemp;
		ExtrasHwGpuPowerCheck.IsChecked = _extrasSettings.ShowGpuPower;
		ExtrasHwRamCheck.IsChecked = _extrasSettings.ShowRamUsage;
		ExtrasHwVramCheck.IsChecked = _extrasSettings.ShowVramUsage;
		ExtrasHwTotalsCheck.IsChecked = _extrasSettings.ShowMemoryTotals;
		ExtrasHwCpuNameCheck.IsChecked = _extrasSettings.ShowCpuName;
		ExtrasHwGpuNameCheck.IsChecked = _extrasSettings.ShowGpuName;
		ExtrasHwBothUnitsCheck.IsChecked = _extrasSettings.ShowBothTempUnits;
		ExtrasHwWholeCheck.IsChecked = _extrasSettings.ShowWholeNumbers;
		ExtrasHwCpuNameBox.Text = _extrasSettings.CpuCustomName;
		ExtrasHwGpuNameBox.Text = _extrasSettings.GpuCustomName;
		VrStatsCheck.IsChecked = _extrasSettings.VrStatsEnabled;
		VrStatsChatboxCheck.IsChecked = _extrasSettings.VrStatsChatbox;
		VrStatsOscCheck.IsChecked = _extrasSettings.VrStatsOsc;
		VrStatsOscPercentCheck.IsChecked = _extrasSettings.VrStatsOscPercent;
		VrStatsChargingCheck.IsChecked = _extrasSettings.VrStatsShowCharging;
		VrStatsChargingOscCheck.IsChecked = _extrasSettings.VrStatsChargingOsc;
		VrChargingParamBox.Text = string.IsNullOrWhiteSpace(_extrasSettings.VrChargingParam) ? "/avatar/parameters/VRCharging" : _extrasSettings.VrChargingParam;
		foreach (VrRoleDefinition role in VrStatsRoles.All)
		{
			if (_vrNameBoxes.TryGetValue(role.Key, out TextBox? nameBox))
			{
				nameBox.Text = GetVrDeviceName(role.Key);
			}
			if (_vrParamBoxes.TryGetValue(role.Key, out TextBox? paramBox))
			{
				paramBox.Text = GetVrBatteryParam(role.Key);
			}
			if (_vrShowBoxes.TryGetValue(role.Key, out CheckBox? showBox))
			{
				showBox.IsChecked = GetVrRoleSetting(_extrasSettings.VrShowRoles, role.Key, fallback: true);
			}
			if (_vrChatboxBoxes.TryGetValue(role.Key, out CheckBox? chatboxBox))
			{
				chatboxBox.IsChecked = GetVrChatboxRoleSetting(_extrasSettings.VrChatboxRoles, role.Key);
			}
			if (_vrOscBoxes.TryGetValue(role.Key, out CheckBox? oscBox))
			{
				oscBox.IsChecked = GetVrRoleSetting(_extrasSettings.VrOscRoles, role.Key, fallback: true);
			}
		}
		ApplyVrSettingsToService();
		UpdateVrStatsUi();
		_extras.ApplyStatuses(_extrasSettings);
		_suppressChanges = false;
		UpdateExtrasLabels();
	}

	private void SelectMusicBarStyle(string? style)
	{
		string wanted = string.IsNullOrWhiteSpace(style) ? "Blocks" : style.Trim();
		foreach (ComboBoxItem item in (IEnumerable)ExtrasMusicBarStyleBox.Items)
		{
			if (string.Equals(item.Tag?.ToString(), wanted, StringComparison.OrdinalIgnoreCase))
			{
				ExtrasMusicBarStyleBox.SelectedItem = item;
				return;
			}
		}
		ExtrasMusicBarStyleBox.SelectedIndex = 0;
	}

	private string GetVrDeviceName(string roleKey)
	{
		if (_extrasSettings.VrDeviceNames != null && _extrasSettings.VrDeviceNames.TryGetValue(roleKey, out string? value) && !string.IsNullOrWhiteSpace(value))
		{
			return value;
		}
		return VrStatsRoles.DefaultName(roleKey);
	}

	private string GetVrBatteryParam(string roleKey)
	{
		if (_extrasSettings.VrBatteryParams != null && _extrasSettings.VrBatteryParams.TryGetValue(roleKey, out string? value) && !string.IsNullOrWhiteSpace(value))
		{
			return value;
		}
		return VrStatsRoles.DefaultParam(roleKey);
	}

	private static bool GetVrRoleSetting(Dictionary<string, bool>? map, string key, bool fallback)
	{
		if (map != null && map.TryGetValue(key, out var value))
		{
			return value;
		}
		return fallback;
	}

	private static bool GetVrChatboxRoleSetting(Dictionary<string, bool>? map, string key)
	{
		return GetVrRoleSetting(map, key, key == VrStatsRoles.Headset);
	}

	private Dictionary<string, string> BuildVrDeviceNames()
	{
		Dictionary<string, string> names = new Dictionary<string, string>();
		foreach (VrRoleDefinition role in VrStatsRoles.All)
		{
			names[role.Key] = GetVrDeviceName(role.Key);
		}
		return names;
	}

	private void ApplyVrSettingsToService()
	{
		_steamvr.SetCustomNames(BuildVrDeviceNames());
		_steamvr.SetStatsDisplay(_extrasSettings.VrStatsEnabled);
	}

	private void UpdateVrStatsUi()
	{
		_extras.VrStats = _vrStats;
		List<string> lines = new List<string>();
		foreach (VrDeviceStat device in _vrStats)
		{
			string battery = (device.BatteryPercent.HasValue ? $"{device.BatteryPercent.Value}%" : "no battery");
			string charging = (device.IsCharging ? " charging" : "");
			string connected = (device.IsConnected ? "" : " (disconnected)");
			string model = (string.IsNullOrWhiteSpace(device.Model) ? "" : "  " + device.Model);
			lines.Add($"{device.DisplayName}: {battery}{charging}{connected}{model}".Trim());
		}
		VrStatsListBox.ItemsSource = lines;
		if (lines.Count == 0)
		{
			VrStatsStatusLbl.Text = (_extrasSettings.VrStatsEnabled ? "VR devices: waiting for SteamVR..." : "VR devices: stats disabled");
		}
		else
		{
			VrStatsStatusLbl.Text = $"VR devices: {lines.Count} detected";
		}
		_overlay?.SetVrStats(BuildVrOverlayLine());
	}

	private string BuildVrOverlayLine()
	{
		if (!_extrasSettings.VrStatsEnabled)
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (VrDeviceStat device in _vrStats)
		{
			if (!device.BatteryPercent.HasValue || !GetVrRoleSetting(_extrasSettings.VrShowRoles, device.RoleKey, fallback: true))
			{
				continue;
			}
			string charging = ((device.IsCharging && _extrasSettings.VrStatsShowCharging) ? "+" : "");
			list.Add($"{device.DisplayName} {device.BatteryPercent.Value}%{charging}");
		}
		return string.Join("  |  ", list);
	}

	private void StartExtrasTimer()
	{
		_extrasTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		_extrasTimer.Tick += async delegate
		{
			await RefreshExtrasAsync();
		};
		_extrasTimer.Start();
	}

	private async Task RefreshExtrasAsync()
	{
		try
		{
			await _extras.RefreshAsync(_extrasSettings);
			var nowPlaying = _extras.Current;
			if (nowPlaying != null && nowPlaying.HasTrack)
			{
				_discord.SetTrack(nowPlaying.Title, nowPlaying.Artist);
				_discord.SetApp(nowPlaying.AppName);
			}
			UpdateExtrasLabels();
			UpdatePreview();
			if (AppSettings.Instance.ChatboxEnabled)
			{
				_osc.SendChatbox(BuildChatboxMessage(_lastBpm));
			}
		}
		catch
		{
		}
	}

	private void UpdateExtrasLabels()
	{
		ExtrasLyricsLbl.Text = _extras.LyricsStatus;
		ExtrasWeatherLbl.Text = _extras.WeatherStatus;
		ExtrasHardwareLbl.Text = _extras.HardwareStatus;
	}

	private void ExtrasPriority_Click(object sender, RoutedEventArgs e)
	{
		List<(string Key, string Display, int DefaultPriority)> entries = new List<(string, string, int)>();
		if (!string.IsNullOrWhiteSpace(GetDevTag()))
		{
			entries.Add(("DevTag", "Dev tag", 5));
		}
		if (_lastBpm > 0)
		{
			entries.Add(("HeartRate", "Heart rate", 10));
		}
		if (_extrasSettings.StatusEnabled)
		{
			entries.Add(("Status", "Rotating status", 15));
		}
		if (_extrasSettings.ShowLyrics)
		{
			entries.Add(("Lyrics", "Lyrics", 22));
		}
		if (_extrasSettings.ShowNowPlaying)
		{
			entries.Add(("NowPlaying", "Now playing", 25));
		}
		if (_extrasSettings.ShowMusicProgress)
		{
			entries.Add(("MusicProgress", "Music progress", 27));
		}
		if (_extrasSettings.VrStatsEnabled && _extrasSettings.VrStatsChatbox)
		{
			entries.Add(("VrStats", "VR device stats", 50));
		}
		if (_extrasSettings.ShowTown)
		{
			entries.Add(("Town", "Town", 60));
		}
		if (_extrasSettings.SendHardwareSpecs)
		{
			entries.Add(("HardwareSpecs", "Hardware specs", 80));
		}
		if (_extrasSettings.ShowWeather)
		{
			entries.Add(("Weather", "Weather", 85));
		}
		if (_extrasSettings.ShowTime)
		{
			entries.Add(("Time", "Time", 90));
		}
		if (entries.Count == 0)
		{
			MessageBox.Show("Enable some chatbox segments first.", "Segment Priority", MessageBoxButton.OK, MessageBoxImage.Information);
			return;
		}
		PriorityOrderWindow window = new PriorityOrderWindow(entries, _extrasSettings.Priorities)
		{
			Owner = this
		};
		if (window.ShowDialog() == true && window.Result != null)
		{
			_extrasSettings.Priorities = window.Result;
			FeatureStore.Save(_extrasSettings);
			UpdatePreview();
		}
	}

	private void Extras_Changed(object sender, RoutedEventArgs e)
	{
		if (_suppressChanges)
		{
			return;
		}
		_extrasSettings.UseRichLayout = ExtrasRichCheck.IsChecked == true;
		_extrasSettings.StatusEnabled = ExtrasStatusCheck.IsChecked == true;
		_extrasSettings.UseEmojis = ExtrasEmojiCheck.IsChecked == true;
		_extrasSettings.Cyberpunk = ExtrasCyberCheck.IsChecked == true;
		_extrasSettings.StatusIcon = ExtrasStatusIconCheck.IsChecked == true;
		_extrasSettings.ShowNowPlaying = ExtrasNowPlayingCheck.IsChecked == true;
		_extrasSettings.ShowNowPlayingApp = ExtrasNowPlayingAppCheck.IsChecked == true;
		_extrasSettings.ShowMusicProgress = ExtrasMusicProgressCheck.IsChecked == true;
		_extrasSettings.CleanTitle = ExtrasCleanTitleCheck.IsChecked == true;
		_extrasSettings.ShowTime = ExtrasTimeCheck.IsChecked == true;
		_extrasSettings.ShowWeather = ExtrasWeatherCheck.IsChecked == true;
		_extrasSettings.ShowTown = ExtrasTownCheck.IsChecked == true;
		_extrasSettings.ShowLyrics = ExtrasLyricsCheck.IsChecked == true;
		_extrasSettings.ShowTrend = ExtrasTrendCheck.IsChecked == true;
		_extrasSettings.ShowAverage = ExtrasAvgCheck.IsChecked == true;
		_extrasSettings.UseManualLocation = ExtrasManualLocCheck.IsChecked == true;
		_extrasSettings.SendHardwareSpecs = ExtrasHardwareCheck.IsChecked == true;
		_extrasSettings.ShowCpuUsage = ExtrasHwCpuUsageCheck.IsChecked == true;
		_extrasSettings.ShowCpuTemp = ExtrasHwCpuTempCheck.IsChecked == true;
		_extrasSettings.ShowGpuUsage = ExtrasHwGpuUsageCheck.IsChecked == true;
		_extrasSettings.ShowGpuTemp = ExtrasHwGpuTempCheck.IsChecked == true;
		_extrasSettings.ShowGpuPower = ExtrasHwGpuPowerCheck.IsChecked == true;
		_extrasSettings.ShowRamUsage = ExtrasHwRamCheck.IsChecked == true;
		_extrasSettings.ShowVramUsage = ExtrasHwVramCheck.IsChecked == true;
		_extrasSettings.ShowMemoryTotals = ExtrasHwTotalsCheck.IsChecked == true;
		_extrasSettings.ShowCpuName = ExtrasHwCpuNameCheck.IsChecked == true;
		_extrasSettings.ShowGpuName = ExtrasHwGpuNameCheck.IsChecked == true;
		_extrasSettings.ShowBothTempUnits = ExtrasHwBothUnitsCheck.IsChecked == true;
		_extrasSettings.ShowWholeNumbers = ExtrasHwWholeCheck.IsChecked == true;
		FeatureStore.Save(_extrasSettings);
		_extras.ApplyStatuses(_extrasSettings);
		UpdatePreview();
	}

	private void ExtrasStatuses_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			_extrasSettings.Statuses = ExtrasStatusesBox.Text;
			FeatureStore.Save(_extrasSettings);
			_extras.ApplyStatuses(_extrasSettings);
			UpdatePreview();
		}
	}

	private void ExtrasText_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
		_extrasSettings.Zip = ExtrasZipBox.Text.Trim();
		_extrasSettings.State = ExtrasStateBox.Text.Trim();
		_extrasSettings.CpuCustomName = ExtrasHwCpuNameBox.Text.Trim();
		_extrasSettings.GpuCustomName = ExtrasHwGpuNameBox.Text.Trim();
		FeatureStore.Save(_extrasSettings);
		UpdatePreview();
		}
	}

	private void MusicBarStyle_Changed(object sender, SelectionChangedEventArgs e)
	{
		if (!_suppressChanges && ExtrasMusicBarStyleBox.SelectedItem is ComboBoxItem item)
		{
			_extrasSettings.MusicProgressStyle = item.Tag?.ToString() ?? "Blocks";
			FeatureStore.Save(_extrasSettings);
			UpdatePreview();
		}
	}

	private void MusicBarText_Changed(object sender, TextChangedEventArgs e)
	{
		if (_suppressChanges)
		{
			return;
		}
		if (int.TryParse(ExtrasMusicBarWidthBox.Text, out int width))
		{
			_extrasSettings.MusicProgressWidth = Math.Clamp(width, 4, 24);
		}
		_extrasSettings.MusicProgressCustomFilled = ExtrasMusicFillBox.Text;
		_extrasSettings.MusicProgressCustomEmpty = ExtrasMusicEmptyBox.Text;
		FeatureStore.Save(_extrasSettings);
		UpdatePreview();
	}

	private void MusicBarTime_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			_extrasSettings.MusicProgressShowTime = ExtrasMusicTimeCheck.IsChecked == true;
			FeatureStore.Save(_extrasSettings);
			UpdatePreview();
		}
	}

	private void VrStats_Changed(object sender, RoutedEventArgs e)
	{
		if (_suppressChanges)
		{
			return;
		}
		bool wasEnabled = _extrasSettings.VrStatsEnabled;
		_extrasSettings.VrStatsEnabled = VrStatsCheck.IsChecked == true;
		_extrasSettings.VrStatsChatbox = VrStatsChatboxCheck.IsChecked == true;
		_extrasSettings.VrStatsOsc = VrStatsOscCheck.IsChecked == true;
		_extrasSettings.VrStatsOscPercent = VrStatsOscPercentCheck.IsChecked == true;
		_extrasSettings.VrStatsShowCharging = VrStatsChargingCheck.IsChecked == true;
		_extrasSettings.VrStatsChargingOsc = VrStatsChargingOscCheck.IsChecked == true;
		FeatureStore.Save(_extrasSettings);
		ApplyVrSettingsToService();
		if (wasEnabled != _extrasSettings.VrStatsEnabled)
		{
			SyncSteamVrService();
		}
		UpdateVrStatsUi();
		SendVrStatsOsc();
		UpdatePreview();
	}

	private void VrShow_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges && sender is CheckBox { Tag: string key } checkBox)
		{
			_extrasSettings.VrShowRoles[key] = checkBox.IsChecked == true;
			FeatureStore.Save(_extrasSettings);
			UpdateVrStatsUi();
			UpdatePreview();
		}
	}

	private void VrChatbox_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges && sender is CheckBox { Tag: string key } checkBox)
		{
			_extrasSettings.VrChatboxRoles[key] = checkBox.IsChecked == true;
			FeatureStore.Save(_extrasSettings);
			UpdatePreview();
		}
	}

	private void VrOsc_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges && sender is CheckBox { Tag: string key } checkBox)
		{
			_extrasSettings.VrOscRoles[key] = checkBox.IsChecked == true;
			FeatureStore.Save(_extrasSettings);
			SendVrStatsOsc();
		}
	}

	private void VrStatsText_Changed(object sender, TextChangedEventArgs e)
	{
		if (_suppressChanges)
		{
			return;
		}
		if (ReferenceEquals(sender, VrChargingParamBox))
		{
			_extrasSettings.VrChargingParam = VrChargingParamBox.Text;
		}
		else if (sender is TextBox textBox && textBox.Tag is string key)
		{
			if (_vrParamBoxes.TryGetValue(key, out TextBox? paramBox) && ReferenceEquals(paramBox, textBox))
			{
				_extrasSettings.VrBatteryParams[key] = textBox.Text.Trim();
			}
			else
			{
				_extrasSettings.VrDeviceNames[key] = textBox.Text.Trim();
				_steamvr.SetCustomNames(BuildVrDeviceNames());
			}
		}
		FeatureStore.Save(_extrasSettings);
		UpdateVrStatsUi();
		UpdatePreview();
	}

	private void SendVrStatsOsc()
	{
		if (_extrasSettings.VrStatsOsc)
		{
			foreach (VrDeviceStat device in _vrStats)
			{
				if (!device.BatteryPercent.HasValue || !GetVrRoleSetting(_extrasSettings.VrOscRoles, device.RoleKey, fallback: true))
				{
					continue;
				}
				string parameter = GetVrBatteryParam(device.RoleKey);
				if (string.IsNullOrWhiteSpace(parameter))
				{
					continue;
				}
				if (_extrasSettings.VrStatsOscPercent)
				{
					_osc.SendInt(parameter, device.BatteryPercent.Value);
				}
				else
				{
					_osc.SendFloat(parameter, device.BatteryPercent.Value / 100f);
				}
			}
		}
		if (_extrasSettings.VrStatsChargingOsc && !string.IsNullOrWhiteSpace(_extrasSettings.VrChargingParam))
		{
			_osc.SendBool(_extrasSettings.VrChargingParam, _vrStats.Any((VrDeviceStat device) => device.IsCharging));
		}
	}

	private void HrAutoConnect_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.HrAutoConnect = HrAutoConnectCheck.IsChecked == true;
		}
	}

	private async void HrScan_Click(object sender, RoutedEventArgs e)
	{
		HrScanBtn.IsEnabled = false;
		HrConnectBtn.IsEnabled = false;
		HrBleStatusLbl.Text = "Scanning for BLE monitors (8 seconds)…";
		HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom("#FFffaa33");
		try
		{
			List<(string Id, string Name)> devices = await _heart.ScanAsync(8);
			_scannedDevices.Clear();
			_scannedDevices.AddRange(devices);
			HrDeviceCombo.Items.Clear();
			foreach (var device in devices)
			{
				HrDeviceCombo.Items.Add(string.IsNullOrWhiteSpace(device.Name) ? device.Id : device.Name);
			}
			if (devices.Count == 0)
			{
				HrBleStatusLbl.Text = "No monitors found. Start HeartCast on the iPhone or wake your chest strap, then scan again.";
				HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom("#FFff4444");
			}
			else
			{
				HrDeviceCombo.SelectedIndex = 0;
				HrBleStatusLbl.Text = $"{devices.Count} monitor(s) found — select one and click Connect.";
				HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom("#FFffaa33");
			}
		}
		catch (Exception ex)
		{
			HrBleStatusLbl.Text = "Scan error: " + ex.Message;
			HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom("#FFff4444");
		}
		finally
		{
			HrScanBtn.IsEnabled = true;
			HrConnectBtn.IsEnabled = true;
		}
	}

	private async void HrConnect_Click(object sender, RoutedEventArgs e)
	{
		if (HrDeviceCombo.SelectedIndex < 0 || HrDeviceCombo.SelectedIndex >= _scannedDevices.Count)
		{
			HrBleStatusLbl.Text = "Scan first, then select a monitor.";
			return;
		}
		HrConnectBtn.IsEnabled = false;
		var (id, name) = _scannedDevices[HrDeviceCombo.SelectedIndex];
		HrBleStatusLbl.Text = "Connecting to " + (string.IsNullOrWhiteSpace(name) ? id : name) + "…";
		HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom("#FFffaa33");
		try
		{
			bool connected = await _heart.ConnectAsync(id, name);
			HrBleStatusLbl.Text = (connected ? ("Connected: " + (_heart.DeviceName ?? name)) : "Connection failed. Check the diagnostic log for details.");
			HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(connected ? "#FF44cc77" : "#FFff4444");
		}
		catch (Exception ex)
		{
			HrBleStatusLbl.Text = "Connect error: " + ex.Message;
			HrBleStatusLbl.Foreground = (Brush)new BrushConverter().ConvertFrom("#FFff4444");
		}
		finally
		{
			HrConnectBtn.IsEnabled = true;
		}
	}

	private void MainTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
	}

	private void OscCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.OscEnabled = OscCheck.IsChecked == true;
		}
	}

	private void ChatboxCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.ChatboxEnabled = ChatboxCheck.IsChecked == true;
			if (AppSettings.Instance.ChatboxEnabled)
			{
				_osc.SendChatbox(BuildChatboxMessage(_lastBpm), forceNow: true);
			}
		}
	}

	private void UnicodeEmoji_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.UnicodeEmojiMode = UnicodeEmojiCheck.IsChecked == true;
			UpdatePreview();
		}
	}

	private void InvisibleChatbox_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.InvisibleChatbox = InvisibleChatboxCheck.IsChecked == true;
			UpdatePreview();
		}
	}

	private void ChatboxTemplate_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.ChatboxTemplate = ChatboxTemplate.Text;
			UpdatePreview();
		}
	}

	private void OscAddr_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.OscIp = OscIpBox.Text;
			AppSettings.Instance.OscHrParam = HrParamBox.Text;
			AppSettings.Instance.OscPctParam = PctParamBox.Text;
			if (int.TryParse(OscPortBox.Text, out var result))
			{
				AppSettings.Instance.OscPort = result;
			}
			if (_running)
			{
				_osc.UpdateTarget(AppSettings.Instance.OscIp, AppSettings.Instance.OscPort);
			}
		}
	}

	private void ShareCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.SharingEnabled = ShareCheck.IsChecked == true;
		}
	}

	private void NewCode_Click(object sender, RoutedEventArgs e)
	{
		Random rng = new Random();
		string text = new string((from _ in Enumerable.Range(0, 6)
			select "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"[rng.Next("ABCDEFGHJKLMNPQRSTUVWXYZ23456789".Length)]).ToArray());
		AppSettings.Instance.RoomCode = text;
		RoomCodeLbl.Text = text;
	}

	private void SpotifyCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.SpotifyEnabled = SpotifyCheck.IsChecked == true;
		}
	}

	private void SpotifyText_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.SpotifyClientId = SpClientId.Text;
			AppSettings.Instance.SpotifyRedirectUri = SpRedirectUri.Text;
		}
	}

	private void SpotifySecret_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.SpotifyClientSecret = SpClientSecret.Password;
		}
	}

	private async void SpotifyAuth_Click(object sender, RoutedEventArgs e)
	{
		AppSettings instance = AppSettings.Instance;
		if (string.IsNullOrWhiteSpace(instance.SpotifyClientId) || string.IsNullOrWhiteSpace(instance.SpotifyClientSecret))
		{
			MessageBox.Show("Enter your Spotify Client ID and Secret first.", "Spotify", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		try
		{
			await _spotify.AuthorizeAsync(instance.SpotifyClientId, instance.SpotifyClientSecret, instance.SpotifyRedirectUri);
			MessageBox.Show("Spotify authorized!", "Spotify", MessageBoxButton.OK, MessageBoxImage.Asterisk);
		}
		catch (Exception ex)
		{
			MessageBox.Show("Spotify auth failed:\n" + ex.Message, "Spotify", MessageBoxButton.OK, MessageBoxImage.Hand);
		}
	}

	private void SteamVrCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.SteamVrEnabled = SteamVrCheck.IsChecked == true;
			if (_running)
			{
				SyncSteamVrService();
			}
		}
	}

	private void SyncSteamVrService()
	{
		if (!_running)
		{
			return;
		}
		bool wristOverlay = AppSettings.Instance.SteamVrEnabled;
		bool stats = _extrasSettings.VrStatsEnabled;
		_steamvr.Stop();
		if (wristOverlay || stats)
		{
			ApplyVrSettingsToService();
			_steamvr.Start(wristOverlay);
		}
	}

	private void VrRaiseToView_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.VrRaiseToView = VrRaiseToViewCheck.IsChecked == true;
		}
	}

	private void VrHand_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			string hand = ((VrRightHand.IsChecked == true) ? "Right" : "Left");
			_steamvr.SetHand(hand);
		}
	}

	private void VrSize_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_suppressChanges)
		{
			float num = (float)VrSizeSlider.Value;
			AppSettings.Instance.VrOverlaySize = num;
			VrSizeLbl.Text = $"{(int)(num * 100f)}cm";
			_steamvr.SetOverlaySize(num);
		}
	}

	private void VrRotation_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_suppressChanges)
		{
			float value = (float)VrRotSlider.Value;
			AppSettings.Instance.VrRotation = value;
			VrRotLbl.Text = $"{value:F0}°";
			ApplyVrRotation();
		}
	}

	private void VrPitch_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_suppressChanges)
		{
			float value = (float)VrPitchSlider.Value;
			AppSettings.Instance.VrPitch = value;
			VrPitchLbl.Text = $"{value:F0}°";
			ApplyVrRotation();
		}
	}

	private void VrYaw_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_suppressChanges)
		{
			float value = (float)VrYawSlider.Value;
			AppSettings.Instance.VrYaw = value;
			VrYawLbl.Text = $"{value:F0}°";
			ApplyVrRotation();
		}
	}

	private void ApplyVrRotation()
	{
		AppSettings instance = AppSettings.Instance;
		_steamvr.SetRotation(instance.VrRotation, instance.VrPitch, instance.VrYaw);
	}

	private void VrResetRot_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.Instance.VrRotation = 0f;
		VrRotSlider.Value = 0.0;
		VrRotLbl.Text = "0°";
		ApplyVrRotation();
	}

	private void VrResetPitch_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.Instance.VrPitch = 0f;
		VrPitchSlider.Value = 0.0;
		VrPitchLbl.Text = "0°";
		ApplyVrRotation();
	}

	private void VrResetYaw_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.Instance.VrYaw = 0f;
		VrYawSlider.Value = 0.0;
		VrYawLbl.Text = "0°";
		ApplyVrRotation();
	}

	private void VrNudge_Click(object sender, RoutedEventArgs e)
	{
		if (sender is not FrameworkElement element || element.Tag is not string tag)
		{
			return;
		}
		string[] parts = tag.Split(':');
		if (parts.Length != 2 || !float.TryParse(parts[1], out float direction))
		{
			return;
		}
		const float step = 0.01f;
		AppSettings instance = AppSettings.Instance;
		float x = instance.VrOffsetX;
		float y = instance.VrOffsetY;
		float z = instance.VrOffsetZ;
		switch (parts[0])
		{
		case "x":
			x += direction * step;
			break;
		case "y":
			y += direction * step;
			break;
		case "z":
			z += direction * step;
			break;
		}
		x = Math.Clamp(x, -0.3f, 0.3f);
		y = Math.Clamp(y, -0.3f, 0.3f);
		z = Math.Clamp(z, -0.3f, 0.3f);
		instance.VrOffsetX = x;
		instance.VrOffsetY = y;
		instance.VrOffsetZ = z;
		_steamvr.SetOffset(x, y, z);
	}

	private void VrResetPos_Click(object sender, RoutedEventArgs e)
	{
		AppSettings instance = AppSettings.Instance;
		instance.VrOffsetX = 0f;
		instance.VrOffsetY = 0f;
		instance.VrOffsetZ = 0f;
		_steamvr.SetOffset(0f, 0f, 0f);
	}

	private void Start_Click(object sender, RoutedEventArgs e)
	{
		if (!_running)
		{
			StartOverlay();
		}
		else
		{
			StopOverlay();
		}
	}

	private void StartOverlay()
	{
		AppSettings s = AppSettings.Instance;
		_running = true;
		StartBtn.Content = "■   STOP OVERLAY";
		UpdateStatusPanel();
		_osc.UpdateTarget(s.OscIp, s.OscPort);
		_heart.Start();
		_overlay = new OverlayWindow();
		_overlay.Opacity = s.OverlayOpacity;
		_overlay.Show();
		_overlay.SetSoundEnabled(s.HeartbeatSoundEnabled);
		_steamvr.SetDesktopOverlaySource(_overlay.CaptureFrame);
		if (s.SteamVrEnabled || _extrasSettings.VrStatsEnabled)
		{
			ApplyVrSettingsToService();
			_steamvr.Start(s.SteamVrEnabled);
		}
		UpdateVrStatsUi();
		if (s.SpotifyEnabled)
		{
			Task.Run(async () =>
			{
				if (!(await _spotify.TryRestoreAsync(s.SpotifyClientId, s.SpotifyClientSecret)))
				{
					await _spotify.AuthorizeAsync(s.SpotifyClientId, s.SpotifyClientSecret, s.SpotifyRedirectUri);
				}
				_spotify.StartPolling();
			});
		}
		if (_license.IsPremium && _license.ActiveDevSlot > 0)
		{
			string username = DevKeyManager.GetUsername(_license.ActiveDevSlot);
			bool flag = _license.ActiveDevSlot > 3 || AppSettings.Instance.ShowDevTag;
			_overlay.SetDevUser(flag ? username : "");
			DevTagCheck.Visibility = ((_license.ActiveDevSlot > 3) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void StopOverlay()
	{
		_running = false;
		StartBtn.Content = "▶   START OVERLAY";
		UpdateStatusPanel();
		_heart.Stop();
		_steamvr.SetDesktopOverlaySource(null);
		_steamvr.Stop();
		_spotify.Stop();
		_overlay?.Close();
		_overlay = null;
		UpdateConnStatus("disconnected");
	}

	private void ViewerCode_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.ViewerRoomCode = ViewerCodeBox.Text.ToUpperInvariant();
		}
	}

	private void FriendHrOsc_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.FriendHrOscEnabled = FriendHrOscCheck.IsChecked == true;
		}
	}

	private void FriendHrParam_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.FriendHrOscParam = FriendHrParamBox.Text;
		}
	}

	private void GroupCodes_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.GroupRoomCodes = GroupCodesBox.Text.Replace("\r\n", ",").Replace("\n", ",").Trim(',');
		}
	}

	private void WatchGroup_Click(object sender, RoutedEventArgs e)
	{
		List<string> list = (from c in GroupCodesBox.Text.Split(new char[3] { '\n', '\r', ',' }, StringSplitOptions.RemoveEmptyEntries)
			select c.Trim().ToUpperInvariant() into c
			where c.Length == 6
			select c).Take(5).ToList();
		if (!list.Any())
		{
			MessageBox.Show("Enter at least one 6-character room code.", "Group Watch", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		AppSettings.Instance.GroupRoomCodes = string.Join(",", list);
		_steamvr.ClearGroupBpms();
		foreach (string item in list)
		{
			new ViewerWindow(item, _osc, (string c, int b) =>
			{
				_steamvr.SetGroupBpm(c, b);
			}).Show();
		}
	}

	private void Watch_Click(object sender, RoutedEventArgs e)
	{
		string text = ViewerCodeBox.Text.Trim().ToUpperInvariant();
		if (text.Length != 6)
		{
			MessageBox.Show("Enter a 6-character room code.", "Viewer", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			return;
		}
		AppSettings.Instance.ViewerRoomCode = text;
		new ViewerWindow(text, _osc).Show();
	}

	private void Pronoun_Changed(object sender, SelectionChangedEventArgs e)
	{
		if (!_suppressChanges && PronounBox.SelectedItem is ComboBoxItem comboBoxItem)
		{
			string pronoun = comboBoxItem.Content.ToString() ?? "My";
			AppSettings.Instance.Pronoun = pronoun;
			UpdatePreview();
		}
	}

	private void ViewSource_Click(object sender, RoutedEventArgs e)
	{
		Process.Start(new ProcessStartInfo("https://github.com/TWILIGHT-SCRIPTS-KNIGHT/HRM-Monitor")
		{
			UseShellExecute = true
		});
	}

	private void VirusTotal_Click(object sender, RoutedEventArgs e)
	{
		Process.Start(new ProcessStartInfo("https://www.virustotal.com/gui/home/upload")
		{
			UseShellExecute = true
		});
	}

	private void Accent_Click(object sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: var tag })
		{
			string text = tag?.ToString() ?? "#FFe03535";
			AppSettings.Instance.AccentColor = text;
			ApplyAccent(text);
		}
	}

	private void Theme_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			string theme;
			if (ThemeOled.IsChecked == true)
			{
				theme = "OLED";
			}
			else
			{
				theme = ((ThemeDarker.IsChecked == true) ? "Darker" : "Dark");
			}
			AppSettings.Instance.Theme = theme;
			ApplyTheme(theme);
		}
	}

	private bool _scaling;

	private void UiScale_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (_scaling || UiScaleSlider == null)
		{
			return;
		}

		ApplyInterfaceScale(e.NewValue, updateSlider: false);
	}

	private void ApplyInterfaceScale(double percent, bool updateSlider)
	{
		_scaling = true;
		try
		{
			double scale = Math.Clamp(percent, 85.0, 125.0) / 100.0;
			if (GlassShell != null)
			{
				// LayoutTransform, not RenderTransform: a scaled render would blur the text
				// that ClearType just sharpened, while this re-measures it at the new size.
				GlassShell.LayoutTransform = Math.Abs(scale - 1.0) < 0.001 ? Transform.Identity : new ScaleTransform(scale, scale);
			}

			if (updateSlider && UiScaleSlider != null)
			{
				UiScaleSlider.Value = percent;
			}

			if (UiScaleValue != null)
			{
				UiScaleValue.Text = ((int)Math.Round(percent)).ToString() + "%";
			}

			AppSettings.Instance.UiScalePercent = percent;
		}
		finally
		{
			_scaling = false;
		}
	}

	private bool _fontGuard;

	private void Font_Changed(object sender, SelectionChangedEventArgs e)
	{
		if (_fontGuard || FontBox == null || FontBox.SelectedItem is not ComboBoxItem item)
		{
			return;
		}

		ApplyFont(item.Content as string ?? "Segoe UI");
	}

	private void ApplyFont(string name)
	{
		FontFamily family;
		try
		{
			family = string.Equals(name, "Quicksand", StringComparison.OrdinalIgnoreCase)
				? new FontFamily(new Uri("pack://application:,,,/"), "./resources/fonts/#Quicksand")
				: new FontFamily(name);
		}
		catch (Exception)
		{
			family = new FontFamily("Segoe UI");
		}

		if (family.FamilyNames.Count == 0)
		{
			family = new FontFamily("Segoe UI");
		}

		// Set on the window: everything that does not name its own family inherits it.
		FontFamily = family;
		AppSettings.Instance.UiFont = name;

		_fontGuard = true;
		try
		{
			foreach (object entry in FontBox.Items)
			{
				if (entry is ComboBoxItem choice && string.Equals(choice.Content as string, name, StringComparison.OrdinalIgnoreCase))
				{
					FontBox.SelectedItem = choice;
					break;
				}
			}
		}
		finally
		{
			_fontGuard = false;
		}
	}

	private bool _opacityGuard;

	private void GlassOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (_opacityGuard || GlassOpacitySlider == null)
		{
			return;
		}

		ApplyGlassOpacity(e.NewValue, updateSlider: false);
	}

	private void ApplyGlassOpacity(double percent, bool updateSlider)
	{
		_opacityGuard = true;
		try
		{
			double value = Math.Clamp(percent, 0.0, 100.0);
			_glassOpacity = value;
			PaintShell(AppSettings.Instance.Theme);

			if (updateSlider && GlassOpacitySlider != null)
			{
				GlassOpacitySlider.Value = value;
			}

			if (GlassOpacityValue != null)
			{
				GlassOpacityValue.Text = ((int)Math.Round(value)).ToString() + "%";
			}

			AppSettings.Instance.GlassOpacityPercent = value;
		}
		finally
		{
			_opacityGuard = false;
		}
	}

	private void TrueTransparency_Changed(object sender, RoutedEventArgs e)
	{
		if (TrueTransparencyCheck == null)
		{
			return;
		}

		ApplyTrueTransparency(TrueTransparencyCheck.IsChecked == true);
	}

	/// <summary>
	/// True transparency drops the shell to zero alpha so the layered window shows the
	/// desktop itself. The glass opacity setting is kept, not overwritten, so turning the
	/// toggle off returns to the tint the user already picked.
	/// </summary>
	private void ApplyTrueTransparency(bool enabled)
	{
		_trueTransparency = enabled;
		if (GlassOpacitySlider != null)
		{
			GlassOpacitySlider.IsEnabled = !enabled;
		}

		PaintShell(AppSettings.Instance.Theme);

		// DWM acrylic is only ever the dark material on a layered window, so it is switched off
		// here and the frosted look comes from our own blurred capture of what is behind.
		GlassWindow.SetBackdrop(this, enabled ? GlassWindow.Backdrop.Off : GlassWindow.Backdrop.Tinted);
		GlassShell.BorderBrush = enabled ? ClearOutlineBrush : Brushes.Transparent;
		// A drop shadow under a see-through blurred shell reads as grime; the outline gives the edge.
		GlassShell.Effect = enabled ? null : ShellShadow;
		if (enabled)
		{
			StartBlurBackdrop();
		}
		else
		{
			StopBlurBackdrop();
		}

		AppSettings.Instance.TrueTransparency = enabled;
	}

	private DispatcherTimer? _blurTimer;

	private void StartBlurBackdrop()
	{
		if (BlurLayer == null || BlurImage == null)
		{
			return;
		}

		BlurLayer.Visibility = Visibility.Visible;
		IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
		if (hwnd != IntPtr.Zero)
		{
			// Without this the capture would contain this window, and the blur would smear our own content.
			ScreenCapture.ExcludeFromCapture(hwnd, exclude: true);
		}

		_blurTimer ??= new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(600.0)
		};
		_blurTimer.Tick -= BlurTimer_Tick;
		_blurTimer.Tick += BlurTimer_Tick;
		_blurTimer.Start();
		UpdateBlurClip();
		UpdateBlurBackdrop();
	}

	private void StopBlurBackdrop()
	{
		_blurTimer?.Stop();
		if (BlurLayer != null)
		{
			BlurLayer.Visibility = Visibility.Collapsed;
		}

		if (BlurImage != null)
		{
			BlurImage.Source = null;
		}

		IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
		if (hwnd != IntPtr.Zero)
		{
			ScreenCapture.ExcludeFromCapture(hwnd, exclude: false);
		}
	}

	private void BlurTimer_Tick(object? sender, EventArgs e)
	{
		UpdateBlurBackdrop();
	}

	/// <summary>Refreshes the frosted backdrop from the screen behind the window.</summary>
	private void UpdateBlurBackdrop()
	{
		if (!_trueTransparency || BlurImage == null || WindowState == WindowState.Minimized || !IsVisible)
		{
			return;
		}

		BlurImage.Source = ScreenCapture.CaptureBehindWindow(this, 28) ?? BlurImage.Source;
	}

	private void UpdateBlurClip()
	{
		if (BlurLayer == null)
		{
			return;
		}

		double width = BlurLayer.ActualWidth;
		double height = BlurLayer.ActualHeight;
		if (width <= 0.0 || height <= 0.0)
		{
			return;
		}

		// Same radius as the shell, so the square capture never pokes past the rounded edge.
		BlurLayer.Clip = new RectangleGeometry(new Rect(0.0, 0.0, width, height), 16.0, 16.0);
	}

	private Color _accent = Color.FromRgb(0xE0, 0x35, 0x35);

	// Backing alpha of the window, 0-100. This is the material's own
	// transparency: fading GlassShell.Opacity washed the text out without
	// ever letting more of the desktop through.
	private double _glassOpacity = 65.0;

	// When on, the shell is painted at alpha 0 and the layered window shows the frosted desktop.
	private bool _trueTransparency;

	/// <summary>Edge drawn around the shell while true transparency is on, so the window still reads as one.</summary>
	private static readonly Brush ClearOutlineBrush = FrozenOutline();

	private static readonly Effect ShellShadow = CreateShellShadow();

	private static Effect CreateShellShadow()
	{
		DropShadowEffect shadow = new DropShadowEffect
		{
			BlurRadius = 34.0,
			ShadowDepth = 0.0,
			Opacity = 0.65,
			Color = Colors.Black
		};
		shadow.Freeze();
		return shadow;
	}

	private static Brush FrozenOutline()
	{
		SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(0x4D, 0xFF, 0xFF, 0xFF));
		brush.Freeze();
		return brush;
	}

	/// <summary>Mixes <paramref name="b"/> into <paramref name="a"/>; keeps a's alpha.</summary>
	private static Color Blend(Color a, Color b, double amount)
	{
		return Color.FromArgb(a.A,
			(byte)Math.Round(a.R + (b.R - a.R) * amount),
			(byte)Math.Round(a.G + (b.G - a.G) * amount),
			(byte)Math.Round(a.B + (b.B - a.B) * amount));
	}

	/// <summary>Shell colours carry a trace of the accent so a blue theme is not a red window.</summary>
	private Color TintShell(string hex)
	{
		return Blend((Color)ColorConverter.ConvertFromString(hex), _accent, 0.14);
	}

	private void ApplyAccent(string hex)
	{
		if (!TryParseColor(hex, out Color accent))
		{
			accent = Color.FromRgb(0xE0, 0x35, 0x35);
			hex = "#FFe03535";
		}

		// Mutate the brush instances instead of replacing the dictionary entries.
		// Every style resolved {StaticResource AccentBrush} at load time and holds a
		// reference to that single Brush object, so swapping the entry left them all
		// pointing at the old brush - which is why the previous version changed
		// nothing on screen.
		SetColorResource("AccentColor", accent);
		SetBrushColor("AccentBrush", accent);
		SetBrushColor("AccentBrightBrush", Lighten(accent, 0.38));
		SetBrushColor("AccentDimBrush", WithAlpha(accent, 0x40));
		SetColorResource("AccentHoverColor", WithAlpha(accent, 0x59));
		SetBrushColor("AccentHoverBrush", WithAlpha(accent, 0x59));
		SetColorResource("AccentPressColor", WithAlpha(accent, 0x8C));
		SetBrushColor("AccentPressBrush", WithAlpha(accent, 0x8C));
		_accent = accent;

		if (AccentPreview != null)
		{
			AccentPreview.Foreground = LookupBrush("AccentBrush");
		}

		HighlightAccentChoice(hex);
		PaintShell(AppSettings.Instance.Theme);
		AppSettings.Instance.AccentColor = hex;
	}

	private void ApplyTheme(string theme)
	{
		Color background;
		Color surface;
		Color elevated;
		Color border;
		switch (theme)
		{
		case "OLED":
			background = Color.FromRgb(0x00, 0x00, 0x00);
			surface = WithAlpha(background, 0xB3);
			elevated = Color.FromRgb(0x16, 0x16, 0x16);
			border = WithAlpha(Colors.White, 0x2A);
			break;
		case "Darker":
			background = Color.FromRgb(0x05, 0x05, 0x0A);
			surface = WithAlpha(Color.FromRgb(0x12, 0x12, 0x1A), 0x99);
			elevated = WithAlpha(Color.FromRgb(0x20, 0x20, 0x2E), 0xB3);
			border = WithAlpha(Colors.White, 0x38);
			break;
		default:
			background = Color.FromRgb(0x0F, 0x0F, 0x18);
			surface = WithAlpha(Color.FromRgb(0x1A, 0x1A, 0x2A), 0x99);
			elevated = WithAlpha(Color.FromRgb(0x2C, 0x2C, 0x44), 0xB3);
			border = WithAlpha(Colors.White, 0x3D);
			break;
		}

		SetColorResource("BgColor", background);
		SetBrushColor("BgBrush", background);
		SetColorResource("SurfaceColor", surface);
		SetBrushColor("SurfaceBrush", surface);
		SetColorResource("SurfaceElevatedColor", elevated);
		SetBrushColor("SurfaceElevatedBrush", elevated);
		SetColorResource("BorderColor", border);
		SetBrushColor("BorderBrush", border);

		PaintShell(theme);
		AppSettings.Instance.Theme = theme;
	}

	/// <summary>Rebuilds the window's glass gradient so a theme reaches the acrylic shell.</summary>
	private void PaintShell(string theme)
	{
		if (GlassShell == null)
		{
			return;
		}

		string top;
		string mid;
		string bottom;
		switch (theme)
		{
		case "OLED":
			top = "#D9000000";
			mid = "#C6000000";
			bottom = "#E6000000";
			break;
		case "Darker":
			top = "#A605050B";
			mid = "#8C0A0A12";
			bottom = "#B0030308";
			break;
		default:
			top = "#A60D0D17";
			mid = "#8C111020";
			bottom = "#B008080F";
			break;
		}

		LinearGradientBrush gradient = new LinearGradientBrush
		{
			StartPoint = new Point(0.0, 0.0),
			EndPoint = new Point(0.65, 1.0)
		};
		// The checkbox is the source of truth; _trueTransparency mirrors it, so the shell can
		// never keep a tint while the setting says it is clear.
		bool clear = TrueTransparencyCheck?.IsChecked == true || _trueTransparency;
		byte alpha = clear ? (byte)0 : (byte)Math.Round(255.0 * Math.Clamp(_glassOpacity, 0.0, 100.0) / 100.0);
		gradient.GradientStops.Add(new GradientStop(WithAlpha(TintShell(top), alpha), 0.0));
		gradient.GradientStops.Add(new GradientStop(WithAlpha(TintShell(mid), alpha), 0.45));
		gradient.GradientStops.Add(new GradientStop(WithAlpha(TintShell(bottom), alpha), 1.0));
		GlassShell.Background = gradient;
	}

	private static readonly string[] AccentPalette =
	{
		"#FFe03535", "#FFff6b35", "#FFffd23f", "#FFa3e635", "#FF2ecc71", "#FF1abc9c",
		"#FF00d4ff", "#FF3498db", "#FF6c5ce7", "#FF9b59b6", "#FFe91e8c", "#FFe0e0e0"
	};

	private void BuildAccentSwatches()
	{
		if (AccentSwatches == null)
		{
			return;
		}

		foreach (string hex in AccentPalette)
		{
			Button swatch = new Button
			{
				Style = (Style)FindResource("SwatchButton"),
				Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
				Tag = hex,
				ToolTip = hex
			};
			swatch.Click += Accent_Click;
			AccentSwatches.Children.Add(swatch);
		}
	}

	private void HighlightAccentChoice(string hex)
	{
		if (AccentSwatches == null)
		{
			return;
		}

		foreach (UIElement element in AccentSwatches.Children)
		{
			if (element is Button swatch)
			{
				bool selected = string.Equals(swatch.Tag as string, hex, StringComparison.OrdinalIgnoreCase);
				swatch.BorderBrush = selected ? Brushes.White : Brushes.Transparent;
				swatch.Opacity = selected ? 1.0 : 0.9;
			}
		}
	}

	private static bool TryParseColor(string hex, out Color color)
	{
		color = default(Color);
		if (string.IsNullOrWhiteSpace(hex))
		{
			return false;
		}
		try
		{
			if (ColorConverter.ConvertFromString(hex) is Color parsed)
			{
				color = parsed;
				return true;
			}
		}
		catch (FormatException)
		{
		}
		return false;
	}

	private static Color Lighten(Color color, double amount)
	{
		byte Lift(byte value)
		{
			return (byte)Math.Min(255.0, value + (255 - value) * amount);
		}
		return Color.FromArgb(color.A, Lift(color.R), Lift(color.G), Lift(color.B));
	}

	private static Color WithAlpha(Color color, byte alpha)
	{
		return Color.FromArgb(alpha, color.R, color.G, color.B);
	}

	private static Brush LookupBrush(string key)
	{
		if ((Application.Current.Resources[key] as Brush) is Brush brush)
		{
			return brush;
		}
		return Brushes.Transparent;
	}

	private static void SetColorResource(string key, Color color)
	{
		Application.Current.Resources[key] = color;
	}

	private static void SetBrushColor(string key, Color color)
	{
		if (Application.Current.Resources[key] is SolidColorBrush existing && !existing.IsFrozen)
		{
			existing.Color = color;
			return;
		}
		Application.Current.Resources[key] = new SolidColorBrush(color);
	}

	private void DevTag_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.ShowDevTag = DevTagCheck.IsChecked == true;
			if (_overlay != null && _license.ActiveDevSlot > 0)
			{
				bool valueOrDefault = DevTagCheck.IsChecked == true;
				_overlay.SetDevUser(valueOrDefault ? DevKeyManager.GetUsername(_license.ActiveDevSlot) : "");
			}
		}
	}

	private void LicenseKey_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.LicenseKey = LicenseKeyBox.Text.Trim();
		}
	}

	private async void LicenseActivate_Click(object sender, RoutedEventArgs e)
	{
		AppSettings.Instance.LicenseKey = LicenseKeyBox.Text.Trim();
		LicenseLbl.Text = "Checking…";
		LicenseDot.Fill = (Brush)new BrushConverter().ConvertFrom("#FFffaa33");
		await Task.Run(() => _license.CheckAsync());
		if (_license.Status == LicenseStatus.DevKeyPending)
		{
			DevKeyWindow devKeyWindow = new DevKeyWindow(_license.ActiveDevSlot, _license.LastDevKeyResult == DevKeyManager.DevKeyResult.HwidNotBound || _license.LastDevKeyResult == DevKeyManager.DevKeyResult.HwidMismatch, _license.LastDevKeyResult, () =>
			{
				_license.SetStatus_Internal(LicenseStatus.Premium);
				_license.StopUsageTracking();
			});
			devKeyWindow.Owner = this;
			devKeyWindow.ShowDialog();
		}
	}

	private void UpdateLicenseBadge(LicenseStatus status)
	{
		if (status == LicenseStatus.Premium)
		{
			FreeTimeLbl.Visibility = Visibility.Collapsed;
			InvisibleChatboxCheck.Visibility = Visibility.Visible;
			if (_license.ActiveDevSlot >= 1 && _license.ActiveDevSlot <= 3)
			{
				DevTagCheck.Visibility = Visibility.Visible;
			}
		}
		else
		{
			DevTagCheck.Visibility = Visibility.Collapsed;
			InvisibleChatboxCheck.Visibility = Visibility.Collapsed;
		}
		(string, string) tuple;
		switch (status)
		{
		case LicenseStatus.DevKeyPending:
			LicenseDot.Fill = (Brush)new BrushConverter().ConvertFrom("#FFffaa33");
			LicenseLbl.Text = "Dev key found — click Activate to set password";
			LicenseLbl.Foreground = (Brush)new BrushConverter().ConvertFrom("#FFffaa33");
			return;
		case LicenseStatus.Premium:
			tuple = ("#FF44cc77", "✓  Dev/Premium — unlimited + all features");
			break;
		case LicenseStatus.Free:
			tuple = ("#FF4488cc", "Free tier — " + LicenseService.FormatLimit() + " per day");
			break;
		case LicenseStatus.FreeLimitReached:
			tuple = ("#FFff4444", "Daily limit reached — restart tomorrow or upgrade");
			break;
		case LicenseStatus.Invalid:
			tuple = ("#FFff4444", "Invalid key — check and try again");
			break;
		case LicenseStatus.Revoked:
			tuple = ("#FFff4444", "License revoked — contact support");
			break;
		default:
			tuple = ("#FF444455", "Checking license…");
			break;
		}
		var (value, text) = tuple;
		LicenseDot.Fill = (Brush)new BrushConverter().ConvertFrom(value);
		LicenseLbl.Text = text;
		LicenseLbl.Foreground = (Brush)new BrushConverter().ConvertFrom(value);
		if (status == LicenseStatus.FreeLimitReached)
		{
			StartBtn.IsEnabled = false;
			StartBtn.Content = "■  DAILY LIMIT REACHED";
			if (_running)
			{
				StopOverlay();
			}
		}
		else if (!_running)
		{
			StartBtn.IsEnabled = true;
			StartBtn.Content = "▶   START OVERLAY";
		}
		if (status == LicenseStatus.Free)
		{
			_license.StartUsageTracking();
		}
		else
		{
			_license.StopUsageTracking();
		}
	}

	private void UpdateFreeTimer(int secondsRemaining)
	{
		if (_license.IsPremium)
		{
			FreeTimeLbl.Visibility = Visibility.Collapsed;
			return;
		}
		int value = secondsRemaining / 3600;
		int value2 = secondsRemaining % 3600 / 60;
		int value3 = secondsRemaining % 60;
		FreeTimeLbl.Text = $"Free time remaining today: {value}h {value2:D2}m {value3:D2}s";
		FreeTimeLbl.Visibility = Visibility.Visible;
	}

	private void BpmThresh_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			if (int.TryParse(BpmHighBox.Text, out var result))
			{
				AppSettings.Instance.BpmHigh = result;
			}
			if (int.TryParse(BpmMedBox.Text, out var result2))
			{
				AppSettings.Instance.BpmMed = result2;
			}
			UpdatePreview();
		}
	}

	private void Opacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
	{
		if (!_suppressChanges)
		{
			double value = OpacitySlider.Value;
			AppSettings.Instance.OverlayOpacity = value;
			OpacityLbl.Text = $"{value:P0}";
			if (_overlay != null)
			{
				_overlay.Opacity = value;
			}
		}
	}

	private void ShakeCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.ShakeEnabled = ShakeCheck.IsChecked == true;
		}
	}

	private void SoundCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			bool valueOrDefault = SoundCheck.IsChecked == true;
			AppSettings.Instance.HeartbeatSoundEnabled = valueOrDefault;
			_overlay?.SetSoundEnabled(valueOrDefault);
		}
	}

	private void TrayHideCheck_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.HideToTray = TrayHideCheck.IsChecked == true;
		}
	}

	private void DiscordPresence_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.DiscordPresenceEnabled = DiscordPresenceCheck.IsChecked == true;
			ApplyDiscordSettings();
		}
	}

	private void DiscordClientId_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.DiscordClientId = DiscordClientIdBox.Text;
			ApplyDiscordSettings();
		}
	}

	private void DiscordText_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.DiscordDetailsTemplate = DiscordDetailsBox.Text;
			AppSettings.Instance.DiscordStateTemplate = DiscordStateBox.Text;
			ApplyDiscordSettings();
		}
	}

	private void SelectDiscordActivityType(int type)
	{
		foreach (ComboBoxItem item in (IEnumerable)DiscordTypeBox.Items)
		{
			if (item.Tag?.ToString() == type.ToString())
			{
				DiscordTypeBox.SelectedItem = item;
				return;
			}
		}
		DiscordTypeBox.SelectedIndex = 0;
	}

	private void DiscordType_Changed(object sender, SelectionChangedEventArgs e)
	{
		if (_suppressChanges)
		{
			return;
		}
		if (DiscordTypeBox.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int type))
		{
			AppSettings.Instance.DiscordActivityType = type;
			ApplyDiscordSettings();
		}
	}

	private void DiscordElapsed_Changed(object sender, RoutedEventArgs e)
	{
		if (!_suppressChanges)
		{
			AppSettings.Instance.DiscordShowElapsed = DiscordElapsedCheck.IsChecked == true;
			ApplyDiscordSettings();
		}
	}

	private void DiscordManualId_Changed(object sender, RoutedEventArgs e)
	{
		if (_suppressChanges)
		{
			return;
		}
		AppSettings.Instance.DiscordUseManualAppId = DiscordManualIdCheck.IsChecked == true;
		DiscordClientIdBox.IsEnabled = AppSettings.Instance.DiscordUseManualAppId;
		ApplyDiscordSettings();
	}

	/// <summary>The typed application id only applies while the manual toggle is on.</summary>
	private static string EffectiveDiscordClientId(AppSettings settings)
	{
		return settings.DiscordUseManualAppId ? settings.DiscordClientId : "";
	}

	private void SetDiscordPresenceEnabled(bool enabled)
	{
		AppSettings.Instance.DiscordPresenceEnabled = enabled;
		_suppressChanges = true;
		try
		{
			DiscordPresenceCheck.IsChecked = enabled;
		}
		finally
		{
			_suppressChanges = false;
		}
	}

	private void DiscordConnect_Click(object sender, RoutedEventArgs e)
	{
		SetDiscordPresenceEnabled(true);
		ApplyDiscordSettings();
		_discord.Reconnect("Discord: connecting");
	}

	private void DiscordRetry_Click(object sender, RoutedEventArgs e)
	{
		// Forget a cached resolution first so a retry really looks again.
		AppSettings.Instance.DiscordAppIdCache = "";
		AppSettings.Instance.DiscordAppIdCachedAt = 0;
		SetDiscordPresenceEnabled(true);
		ApplyDiscordSettings();
		_discord.Reconnect("Discord: retrying");
	}

	private void ApplyDiscordSettings()
	{
		AppSettings instance = AppSettings.Instance;
		_discord.Configure(instance.DiscordPresenceEnabled, EffectiveDiscordClientId(instance));
		_discord.SetBpm(_lastBpm);
		_discord.SetTrack(_lastTrack, _lastArtist);
	}

	private void ShowUpdateWindow(HRMShared.ReleaseInfo release)
	{
		UpdateWindow updateWindow = new UpdateWindow(release);
		updateWindow.Owner = this;
		updateWindow.Show();
	}

	private void Window_StateChanged(object sender, EventArgs e)
	{
		if (WindowState == WindowState.Minimized && AppSettings.Instance.HideToTray)
		{
			Hide();
		}
	}

	private bool _reallyClosing;

	private bool _servicesDisposed;

	private void Window_Closing(object sender, CancelEventArgs e)
	{
		if (!_reallyClosing)
		{
			if (App.TrayAvailable && AppSettings.Instance.HideToTray)
			{
				// Hide to the tray; services keep running.
				e.Cancel = true;
				Hide();
				return;
			}
			// No tray icon: closing is the only way out, so tear down and quit.
			_reallyClosing = true;
			ShutdownServices();
			Application.Current?.Shutdown(0);
			return;
		}
		ShutdownServices();
	}

	/// <summary>Marks the next close as real. Only the tray "Exit" item calls this.</summary>
	public void PrepareForExit()
	{
		_reallyClosing = true;
	}

	/// <summary>Releases every long-lived service exactly once.</summary>
	public void ShutdownServices()
	{
		if (_servicesDisposed)
		{
			return;
		}
		_servicesDisposed = true;
		_extrasTimer?.Stop();
		StopOverlay();
		_extras.Dispose();
		_updater.Dispose();
		_discord.Dispose();
		_osc.Dispose();
		_heart.Dispose();
		_sharing.Dispose();
		_license.Dispose();
	}
}
