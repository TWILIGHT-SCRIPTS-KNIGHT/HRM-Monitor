using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HRMMonitor.Models;
using Microsoft.Win32;
using Valve.VR;

namespace HRMMonitor.Services;

public readonly record struct OverlayFrame(int Width, int Height, byte[] Bgra);

public class SteamVrService : IDisposable
{
	private volatile int _lastBpm;

	private volatile string _lastStatus = "LOW";

	private readonly Dictionary<string, int> _groupBpms = new Dictionary<string, int>();

	private const string WatchKey = "hrm_wrist_watch";

	private const string WatchName = "HRM Monitor";

	private const string PanelKey = "hrm_wrist_panel";

	private const string PanelName = "HRM Info";

	private CVRSystem? _vr;

	private CVROverlay? _overlay;

	private ulong _watchHandle;

	private ulong _panelHandle;

	private bool _vrRunning;

	private CancellationTokenSource _cts = new CancellationTokenSource();

	private uint _handIndex = uint.MaxValue;

	private Func<OverlayFrame?>? _desktopOverlaySource;

	private byte[]? _lastDesktopBgra;

	private int _lastDesktopWidth;

	private int _lastDesktopHeight;

	private DateTime _nextWatchRenderAt = DateTime.MinValue;

	private DateTime _nextPanelRenderAt = DateTime.MinValue;

	private volatile bool _bpmDirty;

	private DateTime _nextDesktopLogAt = DateTime.MinValue;

	private DateTime _nextStatsPollAt = DateTime.MinValue;

	private readonly object _deviceLock = new object();

	private readonly List<VrDeviceStat> _devices = new List<VrDeviceStat>();

	private Dictionary<string, string> _customNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private volatile bool _wristOverlayEnabled = true;

	public bool StatsDisplayEnabled { get; set; }

	public event Action? DeviceStatsChanged;

	private volatile string _hand = "Left";

	private volatile bool _sizeDirty;

	private float _overlayWidth = 0.08f;

	private float _offsetX;

	private float _offsetY;

	private float _offsetZ;

	private float _rotation;

	private float _pitch;

	private float _yaw;

	public event Action<string>? ModeChanged;

	public IReadOnlyList<VrDeviceStat> Devices
	{
		get
		{
			lock (_deviceLock)
			{
				return _devices.ToArray();
			}
		}
	}

	public void SetCustomNames(Dictionary<string, string> names)
	{
		_customNames = new Dictionary<string, string>(names ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
		_nextStatsPollAt = DateTime.MinValue;
	}

	public void SetStatsDisplay(bool enabled)
	{
		StatsDisplayEnabled = enabled;
		_nextPanelRenderAt = DateTime.MinValue;
	}

	public SteamVrService()
	{
		AppSettings instance = AppSettings.Instance;
		_hand = instance.VrHand == "Right" ? "Right" : "Left";
		_overlayWidth = instance.VrOverlaySize;
		_offsetX = instance.VrOffsetX;
		_offsetY = instance.VrOffsetY;
		_offsetZ = instance.VrOffsetZ;
		_rotation = instance.VrRotation;
		_pitch = instance.VrPitch;
		_yaw = instance.VrYaw;
	}

	public void SetDesktopOverlaySource(Func<OverlayFrame?>? source)
	{
		_desktopOverlaySource = source;
		_lastDesktopBgra = null;
		_lastDesktopWidth = 0;
		_lastDesktopHeight = 0;
	}

	public void SetGroupBpm(string roomCode, int bpm)
	{
		_groupBpms[roomCode] = bpm;
	}

	public void ClearGroupBpms()
	{
		_groupBpms.Clear();
	}

	public void SetBpm(int bpm)
	{
		_lastBpm = bpm;
		ref string lastStatus = ref _lastStatus;
		string text;
		if (bpm >= AppSettings.Instance.BpmHigh)
		{
			text = "HIGH";
		}
		else
		{
			text = ((bpm >= AppSettings.Instance.BpmMed) ? "MED" : "LOW");
		}
		lastStatus = text;
		_bpmDirty = true;
		_nextPanelRenderAt = DateTime.MinValue;
	}

	private static HmdMatrix34_t WristMatrix(bool leftHand, float offsetX, float offsetY, float offsetZ, float rotation, float pitch, float yaw)
	{
		float m = (leftHand ? 1f : (-1f));
		return Rotate(new HmdMatrix34_t
		{
			m0 = m,
			m1 = 0f,
			m2 = 0f,
			m3 = offsetX * m,
			m4 = 0f,
			m5 = 0f,
			m6 = 1f,
			m7 = 0.02f + offsetY,
			m8 = 0f,
			m9 = -1f,
			m10 = 0f,
			m11 = 0.06f + offsetZ
		}, rotation, pitch, yaw);
	}

	private static HmdMatrix34_t PanelMatrix(bool leftHand, float offsetX, float offsetY, float offsetZ, float rotation, float pitch, float yaw)
	{
		float m = (leftHand ? 1f : (-1f));
		return Rotate(new HmdMatrix34_t
		{
			m0 = m,
			m1 = 0f,
			m2 = 0f,
			m3 = offsetX * m,
			m4 = 0f,
			m5 = 1f,
			m6 = 0f,
			m7 = 0.15f + offsetY,
			m8 = 0f,
			m9 = 0f,
			m10 = 1f,
			m11 = -0.3f + offsetZ
		}, rotation, pitch, yaw);
	}

	private static HmdMatrix34_t Rotate(HmdMatrix34_t matrix, float roll, float pitch, float yaw)
	{
		matrix = RotateX(matrix, pitch);
		matrix = RotateY(matrix, yaw);
		return RotateZ(matrix, roll);
	}

	private static HmdMatrix34_t RotateX(HmdMatrix34_t matrix, float degrees)
	{
		if (Math.Abs(degrees) < 0.01f)
		{
			return matrix;
		}
		double radians = degrees * Math.PI / 180.0;
		float cos = (float)Math.Cos(radians);
		float sin = (float)Math.Sin(radians);
		float y0 = matrix.m4;
		float y1 = matrix.m5;
		float y2 = matrix.m6;
		float z0 = matrix.m8;
		float z1 = matrix.m9;
		float z2 = matrix.m10;
		matrix.m4 = cos * y0 - sin * z0;
		matrix.m5 = cos * y1 - sin * z1;
		matrix.m6 = cos * y2 - sin * z2;
		matrix.m8 = sin * y0 + cos * z0;
		matrix.m9 = sin * y1 + cos * z1;
		matrix.m10 = sin * y2 + cos * z2;
		return matrix;
	}

	private static HmdMatrix34_t RotateY(HmdMatrix34_t matrix, float degrees)
	{
		if (Math.Abs(degrees) < 0.01f)
		{
			return matrix;
		}
		double radians = degrees * Math.PI / 180.0;
		float cos = (float)Math.Cos(radians);
		float sin = (float)Math.Sin(radians);
		float x0 = matrix.m0;
		float x1 = matrix.m1;
		float x2 = matrix.m2;
		float z0 = matrix.m8;
		float z1 = matrix.m9;
		float z2 = matrix.m10;
		matrix.m0 = cos * x0 + sin * z0;
		matrix.m1 = cos * x1 + sin * z1;
		matrix.m2 = cos * x2 + sin * z2;
		matrix.m8 = -sin * x0 + cos * z0;
		matrix.m9 = -sin * x1 + cos * z1;
		matrix.m10 = -sin * x2 + cos * z2;
		return matrix;
	}

	private static HmdMatrix34_t RotateZ(HmdMatrix34_t matrix, float degrees)
	{
		if (Math.Abs(degrees) < 0.01f)
		{
			return matrix;
		}
		double radians = degrees * Math.PI / 180.0;
		float cos = (float)Math.Cos(radians);
		float sin = (float)Math.Sin(radians);
		float x0 = matrix.m0;
		float x1 = matrix.m1;
		float x2 = matrix.m2;
		float y0 = matrix.m4;
		float y1 = matrix.m5;
		float y2 = matrix.m6;
		matrix.m0 = cos * x0 + sin * y0;
		matrix.m1 = cos * x1 + sin * y1;
		matrix.m2 = cos * x2 + sin * y2;
		matrix.m4 = -sin * x0 + cos * y0;
		matrix.m5 = -sin * x1 + cos * y1;
		matrix.m6 = -sin * x2 + cos * y2;
		return matrix;
	}

	public void SetOverlaySize(float size)
	{
		_overlayWidth = Math.Clamp(size, 0.03f, 0.3f);
		_sizeDirty = true;
	}

	public void SetOffset(float x, float y, float z)
	{
		_offsetX = x;
		_offsetY = y;
		_offsetZ = z;
	}

	public void SetRotation(float roll, float pitch, float yaw)
	{
		_rotation = Math.Clamp(roll, -180f, 180f);
		_pitch = Math.Clamp(pitch, -180f, 180f);
		_yaw = Math.Clamp(yaw, -180f, 180f);
	}

	public void Start(bool wristOverlay = true)
	{
		_wristOverlayEnabled = wristOverlay;
		_nextStatsPollAt = DateTime.MinValue;
		_cts = new CancellationTokenSource();
		Task.Run((Func<Task?>)PollLoop, _cts.Token);
	}

	private async Task PollLoop()
	{
		while (!_cts.IsCancellationRequested)
		{
			bool flag = IsSteamVrRunning();
			if (flag && !_vrRunning)
			{
				_vrRunning = true;
				InitOverlays();
				ModeChanged?.Invoke("vr");
			}
			else if (!flag && _vrRunning)
			{
				_vrRunning = false;
				ShutdownOverlays();
				ModeChanged?.Invoke("desktop");
			}
			if (_vrRunning)
			{
				if (_wristOverlayEnabled)
				{
					UpdateHandTracking();
					RenderWatch();
					HandleRaiseToView();
				}
				RefreshDeviceStats();
			}
			await Task.Delay(100, _cts.Token).ContinueWith((Task _) =>
			{
			});
		}
	}

	private static bool IsSteamVrRunning()
	{
		try
		{
			return Process.GetProcessesByName("vrserver").Length != 0;
		}
		catch
		{
			return false;
		}
	}

	private static bool _openVrNativeTried;

	private static bool _openVrNativeLoaded;

	private static bool EnsureOpenVrNativeLoaded()
	{
		if (_openVrNativeTried)
		{
			return _openVrNativeLoaded;
		}
		_openVrNativeTried = true;
		foreach (string candidate in GetOpenVrNativeCandidates())
		{
			try
			{
				if (!File.Exists(candidate))
				{
					continue;
				}
				NativeLibrary.Load(candidate);
				_openVrNativeLoaded = true;
				return true;
			}
			catch
			{
			}
		}
		return false;
	}

	private static IEnumerable<string> GetOpenVrNativeCandidates()
	{
		yield return Path.Combine(AppContext.BaseDirectory, "openvr_api.dll");
		Process[] servers;
		try
		{
			servers = Process.GetProcessesByName("vrserver");
		}
		catch
		{
			servers = Array.Empty<Process>();
		}
		foreach (Process process in servers)
		{
			using (process)
			{
				string? directory = null;
				try
				{
					directory = Path.GetDirectoryName(process.MainModule?.FileName);
				}
				catch
				{
				}
				if (!string.IsNullOrEmpty(directory))
				{
					yield return Path.Combine(directory, "openvr_api.dll");
				}
			}
		}
		string? steamPath = GetSteamInstallPath();
		if (!string.IsNullOrEmpty(steamPath))
		{
			yield return Path.Combine(steamPath, "steamapps", "common", "SteamVR", "bin", "win64", "openvr_api.dll");
		}
		string? programFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
		if (!string.IsNullOrEmpty(programFilesX86))
		{
			yield return Path.Combine(programFilesX86, "Steam", "steamapps", "common", "SteamVR", "bin", "win64", "openvr_api.dll");
		}
	}

	private static string? GetSteamInstallPath()
	{
		try
		{
			using RegistryKey? key = Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam");
			string? value = key?.GetValue("SteamPath") as string;
			if (!string.IsNullOrWhiteSpace(value))
			{
				return value.Replace('/', '\\');
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey? key = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node\\Valve\\Steam");
			string? value = key?.GetValue("InstallPath") as string;
			if (!string.IsNullOrWhiteSpace(value))
			{
				return value.Replace('/', '\\');
			}
		}
		catch
		{
		}
		try
		{
			using RegistryKey? key = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Valve\\Steam");
			string? value = key?.GetValue("InstallPath") as string;
			if (!string.IsNullOrWhiteSpace(value))
			{
				return value.Replace('/', '\\');
			}
		}
		catch
		{
		}
		return null;
	}

	private void InitOverlays()
	{
		try
		{
			if (!EnsureOpenVrNativeLoaded())
			{
				_vr = null;
				return;
			}
			EVRInitError peError = EVRInitError.None;
			_vr = OpenVR.Init(ref peError, EVRApplicationType.VRApplication_Overlay);
			if (peError != EVRInitError.None || _vr == null)
			{
				_vr = null;
				return;
			}
			_overlay = OpenVR.Overlay;
			if (_wristOverlayEnabled)
			{
				_overlay.CreateOverlay("hrm_wrist_watch", "HRM Monitor", ref _watchHandle);
				_overlay.SetOverlayWidthInMeters(_watchHandle, _overlayWidth);
				_overlay.SetOverlayAlpha(_watchHandle, 1f);
				_overlay.ShowOverlay(_watchHandle);
				_overlay.CreateOverlay("hrm_wrist_panel", "HRM Info", ref _panelHandle);
				_overlay.SetOverlayWidthInMeters(_panelHandle, _overlayWidth * 3f);
				_overlay.SetOverlayAlpha(_panelHandle, 0f);
			}
			_sizeDirty = false;
		}
		catch
		{
			_vr = null;
		}
	}

	private void UpdateHandTracking()
	{
		if (_overlay == null || _vr == null)
		{
			return;
		}
		try
		{
			bool flag = _hand != "Right";
			if (_sizeDirty)
			{
				_overlay.SetOverlayWidthInMeters(_watchHandle, _overlayWidth);
				_overlay.SetOverlayWidthInMeters(_panelHandle, _overlayWidth * 3f);
				_sizeDirty = false;
			}
			ETrackedControllerRole unDeviceType = (flag ? ETrackedControllerRole.LeftHand : ETrackedControllerRole.RightHand);
			uint trackedDeviceIndexForControllerRole = _vr.GetTrackedDeviceIndexForControllerRole(unDeviceType);
			if (trackedDeviceIndexForControllerRole != uint.MaxValue)
			{
				_handIndex = trackedDeviceIndexForControllerRole;
				HmdMatrix34_t pmatTrackedDeviceToOverlayTransform = WristMatrix(flag, _offsetX, _offsetY, _offsetZ, _rotation, _pitch, _yaw);
				_overlay.SetOverlayTransformTrackedDeviceRelative(_watchHandle, trackedDeviceIndexForControllerRole, ref pmatTrackedDeviceToOverlayTransform);
				HmdMatrix34_t pmatTrackedDeviceToOverlayTransform2 = PanelMatrix(flag, _offsetX, _offsetY, _offsetZ, _rotation, _pitch, _yaw);
				_overlay.SetOverlayTransformTrackedDeviceRelative(_panelHandle, trackedDeviceIndexForControllerRole, ref pmatTrackedDeviceToOverlayTransform2);
			}
		}
		catch
		{
		}
	}

	private void HandleRaiseToView()
	{
		if (!AppSettings.Instance.VrRaiseToView || _overlay == null || _vr == null || _handIndex == uint.MaxValue)
		{
			return;
		}
		try
		{
			TrackedDevicePose_t[] array = new TrackedDevicePose_t[64];
			_vr.GetDeviceToAbsoluteTrackingPose(ETrackingUniverseOrigin.TrackingUniverseStanding, 0f, array);
			TrackedDevicePose_t trackedDevicePose_t = array[_handIndex];
			if (trackedDevicePose_t.bPoseIsValid)
			{
				bool flag = trackedDevicePose_t.mDeviceToAbsoluteTracking.m5 > 0.5f;
				_overlay.SetOverlayAlpha(_panelHandle, flag ? 0.95f : 0f);
				if (flag)
				{
					RenderPanel();
				}
			}
		}
		catch
		{
		}
	}

	private void RefreshDeviceStats()
	{
		if (_vr == null || DateTime.UtcNow < _nextStatsPollAt)
		{
			return;
		}
		_nextStatsPollAt = DateTime.UtcNow.AddSeconds(5.0);
		List<VrDeviceStat> list = new List<VrDeviceStat>();
		try
		{
			int trackerNumber = 0;
			for (uint index = 0u; index < 64; index++)
			{
				ETrackedDeviceClass deviceClass = _vr.GetTrackedDeviceClass(index);
				if (deviceClass == ETrackedDeviceClass.Invalid || deviceClass == ETrackedDeviceClass.Max || deviceClass == ETrackedDeviceClass.TrackingReference || deviceClass == ETrackedDeviceClass.DisplayRedirect)
				{
					continue;
				}
				bool connected = _vr.IsTrackedDeviceConnected(index);
				string roleKey;
				string defaultName;
				switch (deviceClass)
				{
				case ETrackedDeviceClass.HMD:
					roleKey = VrStatsRoles.Headset;
					defaultName = "Headset";
					break;
				case ETrackedDeviceClass.Controller:
				{
					ETrackedControllerRole role = _vr.GetControllerRoleForTrackedDeviceIndex(index);
					if (role == ETrackedControllerRole.LeftHand)
					{
						roleKey = VrStatsRoles.Left;
						defaultName = "Left controller";
					}
					else
					{
						if (role != ETrackedControllerRole.RightHand)
						{
							continue;
						}
						roleKey = VrStatsRoles.Right;
						defaultName = "Right controller";
					}
					break;
				}
				case ETrackedDeviceClass.GenericTracker:
					trackerNumber++;
					roleKey = "tracker" + trackerNumber;
					defaultName = "Tracker " + trackerNumber;
					break;
				default:
					continue;
				}
				ETrackedPropertyError error = ETrackedPropertyError.TrackedProp_Success;
				float rawBattery = _vr.GetFloatTrackedDeviceProperty(index, ETrackedDeviceProperty.Prop_DeviceBatteryPercentage_Float, ref error);
				int? battery = null;
				if (error == ETrackedPropertyError.TrackedProp_Success && rawBattery >= 0f)
				{
					battery = (int)Math.Round(Math.Clamp(rawBattery, 0f, 1f) * 100f);
				}
				error = ETrackedPropertyError.TrackedProp_Success;
				bool charging = _vr.GetBoolTrackedDeviceProperty(index, ETrackedDeviceProperty.Prop_DeviceIsCharging_Bool, ref error) && error == ETrackedPropertyError.TrackedProp_Success;
				string model = GetDeviceString(index, ETrackedDeviceProperty.Prop_ModelNumber_String);
				if (string.IsNullOrWhiteSpace(model))
				{
					model = GetDeviceString(index, ETrackedDeviceProperty.Prop_RenderModelName_String);
				}
				string displayName = (_customNames.TryGetValue(roleKey, out string? custom) && !string.IsNullOrWhiteSpace(custom)) ? custom.Trim() : defaultName;
				list.Add(new VrDeviceStat(roleKey, displayName, model, battery, charging, connected, battery.HasValue));
			}
		}
		catch
		{
		}
		bool changed;
		lock (_deviceLock)
		{
			changed = !_devices.SequenceEqual(list);
			if (changed)
			{
				_devices.Clear();
				_devices.AddRange(list);
			}
		}
		if (changed)
		{
			DeviceStatsChanged?.Invoke();
		}
	}

	private string GetDeviceString(uint index, ETrackedDeviceProperty property)
	{
		if (_vr == null)
		{
			return "";
		}
		try
		{
			StringBuilder builder = new StringBuilder(256);
			ETrackedPropertyError error = ETrackedPropertyError.TrackedProp_Success;
			uint needed = _vr.GetStringTrackedDeviceProperty(index, property, builder, (uint)builder.Capacity, ref error);
			if (error == ETrackedPropertyError.TrackedProp_BufferTooSmall && needed > 0)
			{
				builder = new StringBuilder((int)needed + 1);
				error = ETrackedPropertyError.TrackedProp_Success;
				_vr.GetStringTrackedDeviceProperty(index, property, builder, (uint)builder.Capacity, ref error);
			}
			return (error == ETrackedPropertyError.TrackedProp_Success) ? builder.ToString() : "";
		}
		catch
		{
			return "";
		}
	}

	private string BuildStatsLine()
	{
		List<string> list = new List<string>();
		foreach (VrDeviceStat device in Devices)
		{
			if (!device.BatteryPercent.HasValue)
			{
				continue;
			}
			string name = device.DisplayName ?? device.RoleKey;
			if (name.Length > 12)
			{
				name = name.Substring(0, 12);
			}
			list.Add($"{name} {device.BatteryPercent.Value}%{(device.IsCharging ? "+" : "")}");
			if (list.Count >= 5)
			{
				break;
			}
		}
		return string.Join("  ", list);
	}

	private void RenderWatch()
	{
		if (_overlay == null || _watchHandle == 0L)
		{
			return;
		}
		bool bpmDirty = _bpmDirty;
		if (!bpmDirty && DateTime.UtcNow < _nextWatchRenderAt)
		{
			return;
		}
		_bpmDirty = false;
		_nextWatchRenderAt = DateTime.UtcNow.AddMilliseconds(250);
		if (TryUploadDesktopOverlay())
		{
			return;
		}
		try
		{
			using Bitmap bitmap = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
			using SolidBrush brush = new SolidBrush(Color.FromArgb(230, 10, 10, 20));
			graphics.FillEllipse(brush, 4, 4, 248, 248);
			Color color;
			if (_lastStatus == "HIGH")
			{
				color = Color.FromArgb(255, 80, 40);
			}
			else
			{
				color = ((_lastStatus == "MED") ? Color.FromArgb(255, 170, 51) : Color.FromArgb(68, 204, 119));
			}
			using Pen pen = new Pen(color, 8f);
			graphics.DrawEllipse(pen, 4, 4, 248, 248);
			string text = ((_lastBpm > 0) ? _lastBpm.ToString() : "--");
			using Font font = new Font("Segoe UI", (_lastBpm > 99) ? 52 : 62, FontStyle.Bold);
			using SolidBrush brush2 = new SolidBrush(Color.White);
			SizeF sizeF = graphics.MeasureString(text, font);
			graphics.DrawString(text, font, brush2, (256f - sizeF.Width) / 2f, (256f - sizeF.Height) / 2f - 8f);
			using Font font2 = new Font("Segoe UI", 14f, FontStyle.Regular);
			using SolidBrush brush3 = new SolidBrush(Color.FromArgb(180, 200, 200, 200));
			graphics.DrawString("BPM", font2, brush3, (256f - graphics.MeasureString("BPM", font2).Width) / 2f, 170f);
			using Font font3 = new Font("Segoe UI", 12f, FontStyle.Bold);
			using SolidBrush brush4 = new SolidBrush(color);
			SizeF sizeF2 = graphics.MeasureString(_lastStatus, font3);
			graphics.DrawString(_lastStatus, font3, brush4, (256f - sizeF2.Width) / 2f, 22f);
			UploadBitmap(_watchHandle, bitmap);
		}
		catch
		{
		}
	}

	private void RenderPanel()
	{
		if (_overlay == null || _panelHandle == 0L || DateTime.UtcNow < _nextPanelRenderAt)
		{
			return;
		}
		_nextPanelRenderAt = DateTime.UtcNow.AddMilliseconds(500);
		try
		{
			using Bitmap bitmap = new Bitmap(512, 256, PixelFormat.Format32bppArgb);
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			using SolidBrush brush = new SolidBrush(Color.FromArgb(220, 10, 10, 20));
			using GraphicsPath path = RoundedRect(new RectangleF(4f, 4f, 504f, 248f), 20f);
			graphics.FillPath(brush, path);
			Color color;
			if (_lastStatus == "HIGH")
			{
				color = Color.FromArgb(255, 80, 40);
			}
			else
			{
				color = ((_lastStatus == "MED") ? Color.FromArgb(255, 170, 51) : Color.FromArgb(68, 204, 119));
			}
			using Pen pen = new Pen(color, 3f);
			graphics.DrawPath(pen, path);
			string s = ((_lastBpm > 0) ? _lastBpm.ToString() : "--");
			using Font font = new Font("Segoe UI", 72f, FontStyle.Bold);
			using SolidBrush brush2 = new SolidBrush(Color.White);
			graphics.DrawString(s, font, brush2, 20f, 30f);
			using Font font2 = new Font("Segoe UI", 16f, FontStyle.Regular);
			using SolidBrush brush3 = new SolidBrush(Color.FromArgb(200, 200, 200));
			using SolidBrush brush4 = new SolidBrush(color);
			graphics.DrawString("BPM", font2, brush3, 22f, 175f);
			graphics.DrawString(_lastStatus, font2, brush4, 100f, 175f);
			AppSettings instance = AppSettings.Instance;
			float num = 60f;
			if (_groupBpms.Any())
			{
				graphics.DrawString("FRIENDS", font2, brush3, 260f, num);
				num += 28f;
				foreach (var (value, num3) in _groupBpms.Take(5))
				{
					Color color2;
					if (num3 >= instance.BpmHigh)
					{
						color2 = Color.FromArgb(255, 80, 40);
					}
					else
					{
						color2 = ((num3 >= instance.BpmMed) ? Color.FromArgb(255, 170, 51) : Color.FromArgb(68, 204, 119));
					}
					using SolidBrush brush5 = new SolidBrush(color2);
					graphics.DrawString($"{value}: {num3} BPM", font2, brush5, 260f, num);
					num += 28f;
				}
			}
			else
			{
				graphics.DrawString("Room: " + instance.RoomCode, font2, brush3, 260f, 60f);
				graphics.DrawString("Hand: " + instance.VrHand, font2, brush3, 260f, 88f);
			}
			if (StatsDisplayEnabled)
			{
				string statsLine = BuildStatsLine();
				if (!string.IsNullOrEmpty(statsLine))
				{
					using Font font4 = new Font("Segoe UI", 11f, FontStyle.Regular);
					using SolidBrush brush6 = new SolidBrush(Color.FromArgb(190, 210, 210, 220));
					graphics.DrawString(statsLine, font4, brush6, 20f, 218f);
				}
			}
			UploadBitmap(_panelHandle, bitmap);
		}
		catch
		{
		}
	}

	private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
	{
		GraphicsPath graphicsPath = new GraphicsPath();
		graphicsPath.AddArc(bounds.X, bounds.Y, radius * 2f, radius * 2f, 180f, 90f);
		graphicsPath.AddArc(bounds.Right - radius * 2f, bounds.Y, radius * 2f, radius * 2f, 270f, 90f);
		graphicsPath.AddArc(bounds.Right - radius * 2f, bounds.Bottom - radius * 2f, radius * 2f, radius * 2f, 0f, 90f);
		graphicsPath.AddArc(bounds.X, bounds.Bottom - radius * 2f, radius * 2f, radius * 2f, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}

	private bool TryUploadDesktopOverlay()
	{
		Func<OverlayFrame?>? source = _desktopOverlaySource;
		if (source == null)
		{
			DesktopLog("source=null");
			return false;
		}
		try
		{
			OverlayFrame? frame = source();
			if (!frame.HasValue)
			{
				DesktopLog("frame=null");
				return false;
			}
			OverlayFrame value = frame.Value;
			if (value.Width <= 0 || value.Height <= 0 || value.Bgra.Length < value.Width * value.Height * 4)
			{
				DesktopLog($"invalid {value.Width}x{value.Height} bytes={value.Bgra.Length}");
				return false;
			}
			if (value.Width == _lastDesktopWidth && value.Height == _lastDesktopHeight && _lastDesktopBgra != null && value.Bgra.AsSpan(0, value.Width * value.Height * 4).SequenceEqual(_lastDesktopBgra.AsSpan(0, value.Width * value.Height * 4)))
			{
				return true;
			}
			if (!UploadBgra(_watchHandle, value.Bgra, value.Width, value.Height, premultiplied: true))
			{
				return false;
			}
			_lastDesktopBgra = value.Bgra;
			_lastDesktopWidth = value.Width;
			_lastDesktopHeight = value.Height;
			return true;
		}
		catch (Exception ex)
		{
			DesktopLog("error " + ex.GetType().Name + ": " + ex.Message);
			return false;
		}
	}

	private void DesktopLog(string message)
	{
		if (DateTime.UtcNow < _nextDesktopLogAt)
		{
			return;
		}
		_nextDesktopLogAt = DateTime.UtcNow.AddSeconds(10);
		try
		{
			File.AppendAllText(Path.Combine(Path.GetTempPath(), "hrm-vr-debug.log"), $"{DateTime.Now:O} desktop {message}\r\n");
		}
		catch
		{
		}
	}

	private unsafe bool UploadBitmap(ulong handle, Bitmap bmp)
	{
		try
		{
			if (_overlay == null)
			{
				return false;
			}
			int width = bmp.Width;
			int height = bmp.Height;
			BitmapData bitmapData = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			try
			{
				byte[] rgba = new byte[width * height * 4];
				fixed (byte* target = rgba)
				{
					byte* source = (byte*)bitmapData.Scan0;
					for (int y = 0; y < height; y++)
					{
						byte* sourceRow = source + y * bitmapData.Stride;
						byte* targetRow = target + y * width * 4;
						for (int x = 0; x < width; x++)
						{
							targetRow[x * 4] = sourceRow[x * 4 + 2];
							targetRow[x * 4 + 1] = sourceRow[x * 4 + 1];
							targetRow[x * 4 + 2] = sourceRow[x * 4];
							targetRow[x * 4 + 3] = sourceRow[x * 4 + 3];
						}
					}
					return _overlay.SetOverlayRaw(handle, (nint)target, (uint)width, (uint)height, 4u) == EVROverlayError.None;
				}
			}
			finally
			{
				bmp.UnlockBits(bitmapData);
			}
		}
		catch
		{
			return false;
		}
	}

	private unsafe bool UploadBgra(ulong handle, byte[] bgra, int width, int height, bool premultiplied)
	{
		try
		{
			using Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
			BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
			bool uploaded;
			try
			{
				byte* target = (byte*)bitmapData.Scan0;
				for (int y = 0; y < height; y++)
				{
					byte* targetRow = target + y * bitmapData.Stride;
					int sourceRow = y * width * 4;
					for (int x = 0; x < width; x++)
					{
						int sourceIndex = sourceRow + x * 4;
						byte b = bgra[sourceIndex];
						byte g = bgra[sourceIndex + 1];
						byte r = bgra[sourceIndex + 2];
						byte a = bgra[sourceIndex + 3];
						if (premultiplied && a > 0 && a < 255)
						{
							r = (byte)Math.Min(255, r * 255 / a);
							g = (byte)Math.Min(255, g * 255 / a);
							b = (byte)Math.Min(255, b * 255 / a);
						}
						targetRow[x * 4] = r;
						targetRow[x * 4 + 1] = g;
						targetRow[x * 4 + 2] = b;
						targetRow[x * 4 + 3] = a;
					}
				}
				if (_overlay == null)
				{
					return false;
				}
				EVROverlayError error = _overlay.SetOverlayRaw(handle, (nint)target, (uint)width, (uint)height, 4u);
				uploaded = error == EVROverlayError.None;
			}
			finally
			{
				bitmap.UnlockBits(bitmapData);
			}
			return uploaded;
		}
		catch
		{
			return false;
		}
	}

	private void ShutdownOverlays()
	{
		if (_vr == null)
		{
			return;
		}
		try
		{
			if (_watchHandle != 0L)
			{
				_overlay?.DestroyOverlay(_watchHandle);
			}
			if (_panelHandle != 0L)
			{
				_overlay?.DestroyOverlay(_panelHandle);
			}
		}
		catch
		{
		}
		finally
		{
			_watchHandle = 0uL;
			_panelHandle = 0uL;
			try
			{
				OpenVR.Shutdown();
			}
			catch
			{
			}
			_vr = null;
			_overlay = null;
		}
	}

	public void SetHand(string hand)
	{
		_hand = hand == "Right" ? "Right" : "Left";
		_handIndex = uint.MaxValue;
		AppSettings.Instance.VrHand = _hand;
	}

	public void Stop()
	{
		_cts.Cancel();
		ShutdownOverlays();
		ClearDevices();
	}

	private void ClearDevices()
	{
		bool changed;
		lock (_deviceLock)
		{
			changed = _devices.Count > 0;
			_devices.Clear();
		}
		if (changed)
		{
			DeviceStatsChanged?.Invoke();
		}
	}

	public void Dispose()
	{
		Stop();
	}
}
