using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace HeartixOSC;

public sealed class HeartRateMonitor : IDisposable
{
	private static readonly Guid HeartRateServiceUuid = GattServiceUuids.HeartRate;

	private static readonly Guid HeartRateMeasurementUuid = GattCharacteristicUuids.HeartRateMeasurement;

	private static readonly Guid CccdUuid = GattDescriptorUuids.ClientCharacteristicConfiguration;

	private static readonly object LogGate = new object();

	private static readonly string[] HrmNameHints = new string[9] { "heartcast", "heart", "hrm", "pulse", "polar", "coospo", "magene", "wahoo", "hr monitor" };

	private BluetoothLEDevice? _device;

	private GattDeviceService? _service;

	private GattCharacteristic? _hrCharacteristic;

	private DeviceWatcher? _watcher;

	private string? _deviceName;

	private bool _disposed;

	public static string DebugLogPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HeartixOSC", "heartcast-debug.log");

	public bool IsConnected
	{
		get
		{
			try
			{
				if (_device != null)
				{
					return _device.ConnectionStatus == BluetoothConnectionStatus.Connected;
				}
			}
			catch
			{
			}
			return false;
		}
	}

	public string? ConnectedDeviceName => _device?.Name ?? _deviceName;

	public event Action<HeartRateReading>? ReadingReceived;

	public event Action<string>? StatusChanged;

	public event Action<string>? DebugMessage;

	public event Action? Disconnected;

	public async Task<List<(string Id, string Name)>> ScanForDevicesAsync(int scanSeconds = 8)
	{
		List<(string Id, string Name)> found = new List<(string, string)>();
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		object gate = new object();
		DeviceWatcher? hrmWatcher = null;
		DeviceWatcher? bleWatcher = null;
		StartDiagnostics("scan");
		try
		{
			int foundCount()
			{
				lock (gate)
				{
					return found.Count;
				}
			}
			void addDevice(DeviceInformation info, string source)
			{
				try
				{
					string name = string.IsNullOrWhiteSpace(info.Name) ? "Unknown HRM" : info.Name;
					string key = TryGetAddress(info)?.ToString("X12") ?? info.Id;
					bool isNew;
					lock (gate)
					{
						isNew = seen.Add(key);
						if (isNew)
						{
							found.Add((info.Id, name));
						}
					}
					if (isNew)
					{
						Report($"Found device: {name} ({source})");
						Debug($"Found via {source}: {name}");
						DebugDeviceInformation(info);
					}
				}
				catch (Exception ex)
				{
					Debug("Device callback failed: " + DescribeFull(ex));
				}
			}
			TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			string hrmSelector = GattDeviceService.GetDeviceSelectorFromUuid(HeartRateServiceUuid);
			Debug("HRS selector: " + hrmSelector);
			hrmWatcher = DeviceInformation.CreateWatcher(hrmSelector);
			hrmWatcher.Added += delegate(DeviceWatcher _, DeviceInformation info)
			{
				addDevice(info, "HRS service");
			};
			hrmWatcher.EnumerationCompleted += delegate
			{
				Debug("HRS watcher enumeration completed.");
				tcs.TrySetResult(result: true);
			};
			hrmWatcher.Stopped += delegate(DeviceWatcher w, object _)
			{
				Debug("HRS watcher stopped: " + w.Status);
				tcs.TrySetResult(result: true);
			};
			_watcher = hrmWatcher;
			Report("Scanning for heart rate monitors...");
			hrmWatcher.Start();
			Debug("HRS watcher started: " + hrmWatcher.Status);
			try
			{
				string bleSelector = BluetoothLEDevice.GetDeviceSelector();
				Debug("BLE name-watch selector: " + bleSelector);
				bleWatcher = DeviceInformation.CreateWatcher(bleSelector);
				bleWatcher.Added += delegate(DeviceWatcher _, DeviceInformation info)
				{
					if (LooksLikeHeartRateDevice(info.Name))
					{
						addDevice(info, "device name");
					}
				};
				bleWatcher.Start();
				Debug("BLE name watcher started: " + bleWatcher.Status);
			}
			catch (Exception ex)
			{
				Debug("BLE name watcher unavailable: " + DescribeFull(ex));
			}
			await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(scanSeconds)));
			Debug($"Scan window closed after {scanSeconds}s with {foundCount()} device(s).");
		}
		catch (Exception ex)
		{
			Report("Scan failed: " + Describe(ex));
			Debug("Scan failed: " + DescribeFull(ex));
			return found;
		}
		finally
		{
			StopWatcher(hrmWatcher, "HRS");
			StopWatcher(bleWatcher, "BLE name");
			_watcher = null;
		}
		Report($"Scan complete. Found {found.Count} device(s).");
		return found;
	}

	public async Task<bool> ConnectAsync(string deviceId, string? deviceName = null)
	{
		if (string.IsNullOrWhiteSpace(deviceId))
		{
			Report("Failed to connect: no device selected.");
			return false;
		}
		_deviceName = deviceName;
		CleanupConnection();
		Debug("");
		Debug("================ CONNECT REQUEST ================");
		Debug("deviceId=" + deviceId);
		Debug("deviceName=" + (deviceName ?? "(none)"));
		Report("Connecting...");
		int attempts = 3;
		for (int attempt = 1; attempt <= attempts; attempt++)
		{
			Debug($"---- attempt {attempt}/{attempts} ----");
			try
			{
				if (await TryConnectOnceAsync(deviceId))
				{
					Report("Connected to " + (deviceName ?? _device?.Name ?? "device") + ".");
					Debug("CONNECT SUCCESS.");
					return true;
				}
			}
			catch (OperationCanceledException)
			{
				Report($"Connection attempt {attempt}/{attempts} was canceled by the device.");
				Debug($"attempt {attempt} canceled (OperationCanceledException).");
			}
			catch (Exception ex)
			{
				Report($"Connection attempt {attempt}/{attempts} failed: {Describe(ex)}");
				Debug($"attempt {attempt} failed: {DescribeFull(ex)}");
			}
			CleanupConnection();
			if (attempt < attempts)
			{
				Report("Retrying... keep HeartCast open and visible on the iPhone and the watch in range.");
				await Task.Delay(TimeSpan.FromSeconds(2));
			}
		}
		Report("Could not connect. Open HeartCast on the iPhone, press Start on the Watch, and keep HeartCast on screen while connecting.");
		Report("Full BLE diagnostics written to: " + DebugLogPath);
		Debug("CONNECT FAILED.");
		return false;
	}

	private async Task<bool> TryConnectOnceAsync(string deviceId)
	{
		Stopwatch total = Stopwatch.StartNew();
		DeviceInformation? info = null;
		try
		{
			info = await DeviceInformation.CreateFromIdAsync(deviceId);
		}
		catch (Exception ex)
		{
			Debug("DeviceInformation.CreateFromIdAsync failed: " + DescribeFull(ex));
		}
		if (info != null)
		{
			DebugDeviceInformation(info);
		}
		try
		{
			Debug("DeviceAccess (raw id): " + DeviceAccessInformation.CreateFromId(deviceId).CurrentStatus);
		}
		catch (Exception ex)
		{
			Debug("DeviceAccess check failed: " + DescribeFull(ex));
		}
		GattDeviceService? service = null;
		try
		{
			service = await GattDeviceService.FromIdAsync(deviceId);
			Debug("GattDeviceService.FromIdAsync => " + (service == null ? "null" : $"ok uuid={DescribeUuid(service.Uuid)} handle={service.AttributeHandle} deviceId={service.DeviceId}"));
		}
		catch (Exception ex)
		{
			Debug("GattDeviceService.FromIdAsync threw: " + DescribeFull(ex));
		}
		BluetoothLEDevice? device = await OpenDeviceAsync(service?.DeviceId ?? deviceId, info);
		_device = device;
		if (device != null)
		{
			device.ConnectionStatusChanged += OnConnectionStatusChanged;
		}
		else
		{
			Debug("Could not open BluetoothLEDevice; will try the service handle only.");
		}
		if (service == null)
		{
			if (device == null)
			{
				Report("Failed to open the device. Keep HeartCast open on the iPhone and try again.");
				return false;
			}
			service = await DiscoverHeartRateServiceAsync(device);
			if (service == null)
			{
				Report("Device is reachable but does not expose Heart Rate Service 0x180D.");
				Report("Make sure HeartCast shows 'Broadcasting' and press Start on the Watch.");
				return false;
			}
		}
		_service = service;
		TrySetMaintainConnection(service);
		LogSession(service);
		GattCharacteristic? hr = await DiscoverHeartRateCharacteristicAsync(service);
		if (hr == null && device != null)
		{
			Debug("0x2A37 missing on the current service handle; forcing a fresh uncached discovery via BluetoothLEDevice.");
			try
			{
				service.Dispose();
			}
			catch
			{
			}
			service = await DiscoverHeartRateServiceAsync(device);
			if (service != null)
			{
				_service = service;
				TrySetMaintainConnection(service);
				LogSession(service);
				hr = await DiscoverHeartRateCharacteristicAsync(service);
			}
		}
		if (hr == null)
		{
			Report("Heart Rate Measurement (0x2A37) was not found.");
			Report("If the log shows 0x180D but no 0x2A37, Windows may be using a stale GATT cache: Settings > Bluetooth & devices > Devices > remove 'HeartCast', then scan and connect again.");
			Debug("FAILED: 0x2A37 not found on service " + DescribeUuid(_service?.Uuid ?? Guid.Empty) + ".");
			return false;
		}
		_hrCharacteristic = hr;
		if (!await SubscribeAsync(hr))
		{
			Report("The device refused heart rate notifications. Log saved to: " + DebugLogPath);
			return false;
		}
		Report($"Subscribed to 0x2A37 in {total.ElapsedMilliseconds} ms.");
		return true;
	}

	private async Task<BluetoothLEDevice?> OpenDeviceAsync(string deviceId, DeviceInformation? info)
	{
		BluetoothLEDevice? device = null;
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			device = await BluetoothLEDevice.FromIdAsync(deviceId);
			Debug($"BluetoothLEDevice.FromIdAsync({deviceId}) => {(device == null ? "null" : "ok")} in {sw.ElapsedMilliseconds}ms");
		}
		catch (Exception ex)
		{
			Debug("BluetoothLEDevice.FromIdAsync threw: " + DescribeFull(ex));
		}
		if (device == null)
		{
			ulong? address = TryGetAddress(info);
			if (address.HasValue)
			{
				BluetoothAddressType[] types = new BluetoothAddressType[3]
				{
					BluetoothAddressType.Public,
					BluetoothAddressType.Random,
					BluetoothAddressType.Unspecified
				};
				foreach (BluetoothAddressType type in types)
				{
					try
					{
						device = await BluetoothLEDevice.FromBluetoothAddressAsync(address.Value, type);
						Debug($"BluetoothLEDevice.FromBluetoothAddressAsync({address.Value:X12}, {type}) => {(device == null ? "null" : "ok")}");
					}
					catch (Exception ex2)
					{
						Debug($"Address open ({type}) threw: {DescribeFull(ex2)}");
					}
					if (device != null)
					{
						break;
					}
				}
			}
			else
			{
				Debug("No Bluetooth address in DeviceInformation properties; cannot try address-based open.");
			}
		}
		if (device != null)
		{
			LogDevice(device);
		}
		return device;
	}

	private async Task<GattDeviceService?> DiscoverHeartRateServiceAsync(BluetoothLEDevice device)
	{
		await TryGetServicesAsync(device, BluetoothCacheMode.Cached, 0);
		GattDeviceServicesResult? result = null;
		for (int i = 1; i <= 4; i++)
		{
			result = await TryGetServicesAsync(device, BluetoothCacheMode.Uncached, i);
			if (result != null && result.Status == GattCommunicationStatus.Success)
			{
				break;
			}
			if (i < 4)
			{
				Report($"Waiting for GATT services to become available (attempt {i}/4)...");
				await Task.Delay(TimeSpan.FromSeconds(1.2));
			}
		}
		if (result == null || result.Status != GattCommunicationStatus.Success)
		{
			Debug("Uncached service discovery failed: " + (result == null ? "no result" : $"status={result.Status} protocol={PE(result.ProtocolError)}"));
			return null;
		}
		GattDeviceService? hrs = result.Services.FirstOrDefault(s => s.Uuid == HeartRateServiceUuid);
		if (hrs == null)
		{
			Debug("Uncached services do not include 0x180D: " + string.Join(", ", result.Services.Select(s => DescribeUuid(s.Uuid))));
			return null;
		}
		Debug("Using Heart Rate Service: " + DescribeUuid(hrs.Uuid) + " handle=" + hrs.AttributeHandle);
		return hrs;
	}

	private async Task<GattDeviceServicesResult?> TryGetServicesAsync(BluetoothLEDevice device, BluetoothCacheMode mode, int attempt)
	{
		Stopwatch sw = Stopwatch.StartNew();
		try
		{
			GattDeviceServicesResult result = await device.GetGattServicesAsync(mode);
			Debug($"GetGattServicesAsync({mode}) attempt {attempt}: status={result.Status} protocol={PE(result.ProtocolError)} count={result.Services.Count} in {sw.ElapsedMilliseconds}ms");
			foreach (GattDeviceService service in result.Services)
			{
				Debug($"  service {DescribeUuid(service.Uuid)} handle={service.AttributeHandle}");
			}
			return result;
		}
		catch (Exception ex)
		{
			Debug($"GetGattServicesAsync({mode}) attempt {attempt} threw: {DescribeFull(ex)}");
			return null;
		}
	}

	private async Task<GattCharacteristic?> DiscoverHeartRateCharacteristicAsync(GattDeviceService service)
	{
		for (int i = 1; i <= 4; i++)
		{
			Stopwatch sw = Stopwatch.StartNew();
			try
			{
				GattCharacteristicsResult result = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached);
				Debug($"GetCharacteristicsAsync({DescribeUuid(service.Uuid)}, Uncached) attempt {i}: status={result.Status} protocol={PE(result.ProtocolError)} count={result.Characteristics.Count} in {sw.ElapsedMilliseconds}ms");
				if (result.Status == GattCommunicationStatus.Success)
				{
					GattCharacteristic? match = null;
					foreach (GattCharacteristic characteristic in result.Characteristics)
					{
						Debug($"  char {DescribeUuid(characteristic.Uuid)} handle={characteristic.AttributeHandle} props={characteristic.CharacteristicProperties} desc=\"{characteristic.UserDescription}\"");
						await LogDescriptorsAsync(characteristic);
						if (characteristic.Uuid == HeartRateMeasurementUuid)
						{
							match = characteristic;
						}
					}
					return match;
				}
				Debug($"  device is not ready for characteristic discovery (status={result.Status}); retrying.");
			}
			catch (Exception ex)
			{
				Debug($"GetCharacteristicsAsync attempt {i} threw: {DescribeFull(ex)}");
			}
			if (i < 4)
			{
				await Task.Delay(TimeSpan.FromSeconds(1.2));
			}
		}
		return null;
	}

	private async Task LogDescriptorsAsync(GattCharacteristic characteristic)
	{
		try
		{
			GattDescriptorsResult result = await characteristic.GetDescriptorsAsync(BluetoothCacheMode.Uncached);
			Debug($"    descriptors: status={result.Status} protocol={PE(result.ProtocolError)} count={result.Descriptors.Count}");
			foreach (GattDescriptor descriptor in result.Descriptors)
			{
				Debug($"      desc {DescribeUuid(descriptor.Uuid)} handle={descriptor.AttributeHandle}");
			}
		}
		catch (Exception ex)
		{
			Debug("    descriptor read threw: " + DescribeFull(ex));
		}
	}

	private async Task<bool> SubscribeAsync(GattCharacteristic characteristic)
	{
		Debug($"Subscribing to {DescribeUuid(characteristic.Uuid)} props={characteristic.CharacteristicProperties}");
		characteristic.ValueChanged += OnHeartRateValueChanged;
		GattCommunicationStatus last = GattCommunicationStatus.Unreachable;
		for (int i = 1; i <= 6; i++)
		{
			Stopwatch sw = Stopwatch.StartNew();
			try
			{
				GattWriteResult result = await characteristic.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify);
				last = result.Status;
				Debug($"CCCD write attempt {i}/6: status={last} protocol={PE(result.ProtocolError)} in {sw.ElapsedMilliseconds}ms");
			}
			catch (OperationCanceledException)
			{
				last = GattCommunicationStatus.Unreachable;
				Debug($"CCCD write attempt {i}/6 canceled in {sw.ElapsedMilliseconds}ms");
			}
			catch (Exception ex)
			{
				last = GattCommunicationStatus.Unreachable;
				Debug($"CCCD write attempt {i}/6 threw: {DescribeFull(ex)}");
			}
			if (last == GattCommunicationStatus.Success)
			{
				Debug("CCCD write succeeded; waiting for notifications.");
				return true;
			}
			if (i < 6)
			{
				Report($"Waiting for the device to accept notifications ({last})...");
				await Task.Delay(TimeSpan.FromSeconds(1.5));
			}
		}
		characteristic.ValueChanged -= OnHeartRateValueChanged;
		Debug($"FAILED: CCCD subscribe status={last}.");
		return false;
	}

	private void TrySetMaintainConnection(GattDeviceService service)
	{
		try
		{
			if (service.Session == null)
			{
				Debug("GattSession is null on service " + DescribeUuid(service.Uuid) + ".");
				return;
			}
			service.Session.MaintainConnection = true;
			Debug("MaintainConnection set to true.");
		}
		catch (Exception ex)
		{
			Debug("MaintainConnection failed: " + DescribeFull(ex));
		}
	}

	private void LogSession(GattDeviceService service)
	{
		try
		{
			GattSession? session = service.Session;
			if (session == null)
			{
				Debug("  session: null");
				return;
			}
			Debug($"  session: status={session.SessionStatus} canMaintain={session.CanMaintainConnection} maintain={session.MaintainConnection} maxPdu={session.MaxPduSize} deviceId={session.DeviceId}");
		}
		catch (Exception ex)
		{
			Debug("  session read failed: " + DescribeFull(ex));
		}
	}

	private void LogDevice(BluetoothLEDevice device)
	{
		try
		{
			Debug($"BluetoothLEDevice: name=\"{device.Name}\" id={device.DeviceId} address={device.BluetoothAddress:X12} addressType={device.BluetoothAddressType} connection={device.ConnectionStatus}");
			Debug($"  deviceInfoId={device.DeviceInformation.Id} kind={device.DeviceInformation.Kind}");
			Debug($"  paired={device.DeviceInformation.Pairing.IsPaired} canPair={device.DeviceInformation.Pairing.CanPair}");
			Debug("  access=" + DeviceAccessInformation.CreateFromId(device.DeviceId).CurrentStatus);
		}
		catch (Exception ex)
		{
			Debug("BluetoothLEDevice info failed: " + DescribeFull(ex));
		}
	}

	private void DebugDeviceInformation(DeviceInformation info)
	{
		try
		{
			ulong? address = TryGetAddress(info);
			Debug($"DeviceInformation: id={info.Id}");
			Debug($"  name=\"{info.Name}\" kind={info.Kind} enabled={info.IsEnabled} default={info.IsDefault} address={((address.HasValue ? address.Value.ToString("X12") : "unknown"))}");
			try
			{
				Debug($"  paired={info.Pairing.IsPaired} canPair={info.Pairing.CanPair}");
			}
			catch (Exception ex)
			{
				Debug("  pairing read failed: " + DescribeFull(ex));
			}
			try
			{
				Debug("  access=" + DeviceAccessInformation.CreateFromId(info.Id).CurrentStatus);
			}
			catch (Exception ex)
			{
				Debug("  access read failed: " + DescribeFull(ex));
			}
			try
			{
				foreach (KeyValuePair<string, object?> property in info.Properties.OrderBy(p => p.Key, StringComparer.Ordinal))
				{
					Debug($"  prop {property.Key} = {FormatValue(property.Value)}");
				}
			}
			catch (Exception ex)
			{
				Debug("  property dump failed: " + DescribeFull(ex));
			}
		}
		catch (Exception ex)
		{
			Debug("DeviceInformation dump failed: " + DescribeFull(ex));
		}
	}

	private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
	{
		try
		{
			Debug("ConnectionStatusChanged: " + sender.ConnectionStatus);
			if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
			{
				Report("Device disconnected.");
				this.Disconnected?.Invoke();
			}
		}
		catch (Exception ex)
		{
			Debug("ConnectionStatusChanged handler failed: " + DescribeFull(ex));
		}
	}

	private void OnHeartRateValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
	{
		try
		{
			byte[] data = BufferToBytes(args.CharacteristicValue);
			Debug($"NOTIFY len={data.Length} raw={BitConverter.ToString(data).Replace("-", " ")}");
			HeartRateReading? reading = ParseHeartRateMeasurement(data, out string detail);
			Debug("  " + detail);
			if (reading != null)
			{
				this.ReadingReceived?.Invoke(reading);
			}
		}
		catch (Exception ex)
		{
			Debug("Notification handler failed: " + DescribeFull(ex));
		}
	}

	private static HeartRateReading? ParseHeartRateMeasurement(byte[] data, out string detail)
	{
		if (data.Length == 0)
		{
			detail = "empty payload";
			return null;
		}
		int index = 0;
		byte flags = data[index++];
		bool wideBpm = (flags & 1) != 0;
		bool contactSupported = (flags & 2) != 0;
		bool contactDetected = (flags & 4) != 0;
		bool energyPresent = (flags & 8) != 0;
		bool rrPresent = (flags & 0x10) != 0;
		if (wideBpm)
		{
			if (index + 1 >= data.Length)
			{
				detail = $"truncated (flags=0x{flags:X2})";
				return null;
			}
		}
		else if (index >= data.Length)
		{
			detail = $"truncated (flags=0x{flags:X2})";
			return null;
		}
		int bpm;
		if (wideBpm)
		{
			bpm = data[index] | (data[index + 1] << 8);
			index += 2;
		}
		else
		{
			bpm = data[index++];
		}
		int energy = -1;
		if (energyPresent && index + 1 < data.Length)
		{
			energy = data[index] | (data[index + 1] << 8);
			index += 2;
		}
		List<double> rr = new List<double>();
		if (rrPresent)
		{
			while (index + 1 < data.Length)
			{
				int raw = data[index] | (data[index + 1] << 8);
				rr.Add((double)raw * 1000.0 / 1024.0);
				index += 2;
			}
		}
		detail = $"flags=0x{flags:X2} wideBpm={wideBpm} contactSupported={contactSupported} contactDetected={contactDetected} energy={energy} bpm={bpm} rrMs=[{string.Join(", ", rr.Select(r => r.ToString("F1")))}]";
		return new HeartRateReading
		{
			Bpm = bpm,
			SensorContact = (!contactSupported || contactDetected)
		};
	}

	private static byte[] BufferToBytes(IBuffer buffer)
	{
		byte[] array = new byte[buffer.Length];
		using DataReader dataReader = DataReader.FromBuffer(buffer);
		dataReader.ReadBytes(array);
		return array;
	}

	public async Task DisconnectAsync()
	{
		if (_hrCharacteristic != null)
		{
			try
			{
				GattWriteResult result = await _hrCharacteristic.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(GattClientCharacteristicConfigurationDescriptorValue.None);
				Debug($"CCCD unsubscribe: status={result.Status} protocol={PE(result.ProtocolError)}");
			}
			catch (Exception ex)
			{
				Debug("CCCD unsubscribe threw: " + DescribeFull(ex));
			}
		}
		CleanupConnection();
		Report("Disconnected.");
	}

	private void CleanupConnection()
	{
		if (_hrCharacteristic != null)
		{
			try
			{
				_hrCharacteristic.ValueChanged -= OnHeartRateValueChanged;
			}
			catch
			{
			}
			_hrCharacteristic = null;
		}
		if (_service != null)
		{
			try
			{
				_service.Dispose();
			}
			catch
			{
			}
			_service = null;
		}
		if (_device != null)
		{
			try
			{
				_device.ConnectionStatusChanged -= OnConnectionStatusChanged;
			}
			catch
			{
			}
			try
			{
				_device.Dispose();
			}
			catch
			{
			}
			_device = null;
		}
	}

	private void StartDiagnostics(string reason)
	{
		try
		{
			string? directory = Path.GetDirectoryName(DebugLogPath);
			if (!string.IsNullOrEmpty(directory))
			{
				Directory.CreateDirectory(directory);
			}
			string header = string.Join(Environment.NewLine, new string[6]
			{
				"=== HeartixOSC BLE diagnostics (" + reason + ") ===",
				"started: " + DateTime.Now.ToString("O"),
				"os: " + Environment.OSVersion,
				"64-bit OS: " + Environment.Is64BitOperatingSystem,
				"runtime: " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
				"exe: " + (Environment.ProcessPath ?? "(unknown)")
			});
			lock (LogGate)
			{
				File.WriteAllText(DebugLogPath, header + Environment.NewLine + Environment.NewLine);
			}
			Debug("Diagnostic log: " + DebugLogPath);
		}
		catch (Exception ex)
		{
			Debug("Could not create diagnostic log: " + DescribeFull(ex));
		}
	}

	private void Debug(string message)
	{
		try
		{
			this.DebugMessage?.Invoke(message);
		}
		catch
		{
		}
		try
		{
			string? directory = Path.GetDirectoryName(DebugLogPath);
			if (!string.IsNullOrEmpty(directory))
			{
				Directory.CreateDirectory(directory);
			}
			string line = $"[{DateTime.Now.ToString("HH:mm:ss.fff")}] {message}{Environment.NewLine}";
			lock (LogGate)
			{
				File.AppendAllText(DebugLogPath, line);
			}
		}
		catch
		{
		}
	}

	private void Report(string message)
	{
		try
		{
			this.StatusChanged?.Invoke(message);
		}
		catch
		{
		}
	}

	private void StopWatcher(DeviceWatcher? watcher, string label)
	{
		try
		{
			if (watcher != null && (watcher.Status == DeviceWatcherStatus.Started || watcher.Status == DeviceWatcherStatus.EnumerationCompleted))
			{
				watcher.Stop();
				Debug(label + " watcher stop requested.");
			}
		}
		catch (Exception ex)
		{
			Debug(label + " watcher stop failed: " + DescribeFull(ex));
		}
	}

	private static bool LooksLikeHeartRateDevice(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}
		string lower = name.ToLowerInvariant();
		foreach (string hint in HrmNameHints)
		{
			if (lower.Contains(hint))
			{
				return true;
			}
		}
		return false;
	}

	private static ulong? TryGetAddress(DeviceInformation? info)
	{
		if (info == null)
		{
			return null;
		}
		try
		{
			if (info.Properties.TryGetValue("System.Devices.Aep.DeviceAddress", out object? value) && value is string text)
			{
				text = text.Replace(":", string.Empty).Replace("-", string.Empty).Trim();
				if (ulong.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong address))
				{
					return address;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	private static string FormatValue(object? value)
	{
		try
		{
			if (value == null)
			{
				return "(null)";
			}
			if (value is string text)
			{
				return text;
			}
			if (value is byte[] bytes)
			{
				return "0x" + BitConverter.ToString(bytes).Replace("-", string.Empty);
			}
			if (value is string[] array)
			{
				return "[" + string.Join(", ", array) + "]";
			}
			return value.ToString() ?? "(null)";
		}
		catch
		{
			return "(unreadable)";
		}
	}

	private static string PE(byte? protocolError)
	{
		if (!protocolError.HasValue)
		{
			return "none";
		}
		return "0x" + protocolError.Value.ToString("X2");
	}

	private static string DescribeUuid(Guid uuid)
	{
		if (uuid == HeartRateServiceUuid)
		{
			return "0x180D Heart Rate (" + uuid.ToString() + ")";
		}
		if (uuid == HeartRateMeasurementUuid)
		{
			return "0x2A37 Heart Rate Measurement (" + uuid.ToString() + ")";
		}
		if (uuid == CccdUuid)
		{
			return "0x2902 Client Characteristic Configuration (" + uuid.ToString() + ")";
		}
		return uuid.ToString();
	}

	private static string Describe(Exception ex)
	{
		if (ex is OperationCanceledException)
		{
			return "operation was canceled";
		}
		return ex.GetType().Name + ": " + ex.Message;
	}

	private static string DescribeFull(Exception ex)
	{
		StringBuilder builder = new StringBuilder();
		Exception? current = ex;
		int depth = 0;
		while (current != null && depth < 5)
		{
			if (depth > 0)
			{
				builder.Append(" <- ");
			}
			builder.Append(current.GetType().Name).Append(": ").Append(current.Message)
				.Append(" (HRESULT 0x").Append(current.HResult.ToString("X8")).Append(')');
			current = current.InnerException;
			depth++;
		}
		return builder.ToString();
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		CleanupConnection();
		_watcher = null;
	}
}
