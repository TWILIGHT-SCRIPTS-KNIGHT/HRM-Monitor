using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HRMMonitor.Models;

namespace HRMMonitor.Services;

public sealed class DiscordPresenceService : IDisposable
{
	private const int OpHandshake = 0;

	private const int OpFrame = 1;

	private const int OpClose = 2;

	private const int OpPing = 3;

	private const int OpPong = 4;

	private readonly long _startedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private readonly object _sync = new object();

	private CancellationTokenSource? _cts;

	private Task? _loop;

	private volatile bool _enabled;

	private volatile bool _reconnectRequested;

	private CancellationTokenSource? _connectionCts;

	private Stream? _pipe;

	private volatile string _clientId = "";

	private volatile int _bpm;

	private volatile string _track = "";

	private volatile string _artist = "";

	private volatile string _app = "";

	private volatile string _status = "Discord: off";

	private bool _disposed;

	public event Action<string>? StatusChanged;

	/// <summary>Supplied when no id is configured; keeps Rich Presence working unconfigured.</summary>
	public Func<CancellationToken, Task<string>>? AppIdResolver { get; set; }

	public void Configure(bool enabled, string clientId)
	{
		string id = (clientId ?? "").Trim();
		bool idChanged;
		lock (_sync)
		{
			idChanged = !string.Equals(_clientId, id, StringComparison.Ordinal);
			_enabled = enabled;
			_clientId = id;
		}
		if (_loop == null && !_disposed)
		{
			_cts = new CancellationTokenSource();
			_loop = Task.Run(() => LoopAsync(_cts.Token));
			return;
		}
		if (idChanged && _enabled)
		{
			// The application id is part of the handshake, so a new id only applies to a
			// fresh connection; without this the old app kept being shown.
			Reconnect("Discord: reconnecting");
		}
	}

	/// <summary>Drops the current connection so the loop handshakes again immediately.</summary>
	public void Reconnect(string? status = null)
	{
		if (!string.IsNullOrEmpty(status))
		{
			SetStatus(status);
		}
		_reconnectRequested = true;
		try
		{
			_connectionCts?.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
		try
		{
			// A pending pipe read does not always observe cancellation, so close it too.
			_pipe?.Dispose();
		}
		catch (ObjectDisposedException)
		{
		}
	}

	public void SetBpm(int bpm)
	{
		_bpm = bpm;
	}

	public void SetTrack(string? track, string? artist)
	{
		_track = track ?? "";
		_artist = artist ?? "";
	}

	/// <summary>The media app currently playing, shown through the {app} placeholder.</summary>
	public void SetApp(string? appName)
	{
		_app = appName ?? "";
	}

	private async Task LoopAsync(CancellationToken token)
	{
		while (!token.IsCancellationRequested)
		{
			if (!_enabled)
			{
				SetStatus("Discord: off");
				await Delay(2000, token);
				continue;
			}

			string clientId = _clientId;
			if (string.IsNullOrWhiteSpace(clientId) && AppIdResolver != null)
			{
				SetStatus("Discord: resolving application");
				try
				{
					clientId = (await AppIdResolver(token)) ?? string.Empty;
				}
				catch (OperationCanceledException)
				{
					return;
				}
				catch (Exception)
				{
					clientId = string.Empty;
				}
			}

			if (string.IsNullOrWhiteSpace(clientId))
			{
				// Discord has no public app lookup, so this is the expected state until an
				// application id is supplied. Say so instead of blaming the desktop app.
				SetStatus("Discord: no application id (Settings > Legacy)");
				await Delay(10000, token);
				continue;
			}

			_reconnectRequested = false;
			bool timedOut = false;
			try
			{
				await RunConnectionAsync(clientId, token);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception) when (_reconnectRequested)
			{
				// Asked for by Connect/Retry or a changed id, so the error is expected.
			}
			catch (TimeoutException)
			{
				timedOut = true;
				SetStatus("Discord: no reply from the desktop app");
			}
			catch (DiscordRpcException ex)
			{
				SetStatus("Discord: " + ex.Message);
			}
			catch (IOException)
			{
				SetStatus("Discord: desktop app not running");
			}
			catch (Exception)
			{
				SetStatus("Discord: connection failed");
			}
			if (_reconnectRequested)
			{
				continue;
			}
			// Discord sometimes ignores the first handshake after a forced close.
			await Delay(timedOut ? 1500 : 5000, token);
		}
	}

	private async Task RunConnectionAsync(string clientId, CancellationToken token)
	{
		using NamedPipeClientStream pipe = ConnectPipe();
		using CancellationTokenSource connectionCts = CancellationTokenSource.CreateLinkedTokenSource(token);
		_connectionCts = connectionCts;
		_pipe = pipe;

		await HandshakeAsync(pipe, clientId, connectionCts.Token);
		SetStatus("Discord: connected");

		Task drain = DrainAsync(pipe, connectionCts);
		try
		{
			await SendActivityAsync(pipe, connectionCts.Token);
			while (!connectionCts.IsCancellationRequested && _enabled
				&& (string.IsNullOrEmpty(_clientId) || clientId == _clientId))
			{
				await Task.Delay(5000, connectionCts.Token);
				await SendActivityAsync(pipe, connectionCts.Token);
			}
		}
		catch (OperationCanceledException)
		{
		}
		finally
		{
			_connectionCts = null;
			_pipe = null;
			connectionCts.Cancel();
			pipe.Dispose();
			try
			{
				await Task.WhenAny(drain, Task.Delay(1000));
			}
			catch
			{
			}
		}
	}

	private static NamedPipeClientStream ConnectPipe()
	{
		for (int i = 0; i < 10; i++)
		{
			NamedPipeClientStream pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
			try
			{
				pipe.Connect(100);
				return pipe;
			}
			catch (Exception)
			{
				pipe.Dispose();
			}
		}
		throw new IOException("Discord IPC pipe not found");
	}

	/// <summary>
	/// Sends the handshake and waits for READY. Discord answers a bad application id with
	/// a CLOSE frame, so the reply has to be inspected rather than assumed successful.
	/// </summary>
	private static async Task HandshakeAsync(Stream pipe, string clientId, CancellationToken token)
	{
		string json = JsonSerializer.Serialize(new
		{
			v = 1,
			client_id = clientId
		});
		await WriteFrameAsync(pipe, OpHandshake, json, token);

		while (true)
		{
			(int op, string payload) = await ReadFrameWithTimeoutAsync(pipe, token, 10);
			switch (op)
			{
			case OpClose:
				throw new DiscordRpcException(DescribeClose(payload));
			case OpPing:
				await WriteFrameAsync(pipe, OpPong, payload, token);
				continue;
			case OpFrame:
				if (payload.Contains("\"READY\"", StringComparison.Ordinal))
				{
					return;
				}
				continue;
			default:
				continue;
			}
		}
	}

	/// <summary>
	/// Reads one frame, giving up after <paramref name="seconds"/>. A cancelled token does
	/// not reliably interrupt a pending pipe read, so without this the loop could sit on a
	/// half-open connection forever and Rich Presence would never appear.
	/// </summary>
	private static async Task<(int Op, string Payload)> ReadFrameWithTimeoutAsync(Stream pipe, CancellationToken token, int seconds)
	{
		Task<(int Op, string Payload)> read = ReadFrameAsync(pipe, token);
		Task finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(seconds), CancellationToken.None));
		if (finished != read)
		{
			_ = read.ContinueWith(task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
			if (token.IsCancellationRequested)
			{
				throw new OperationCanceledException(token);
			}
			throw new TimeoutException();
		}
		return await read;
	}

	private static string DescribeClose(string payload)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(payload);
			string message = document.RootElement.TryGetProperty("message", out JsonElement m) ? (m.GetString() ?? "") : "";
			string code = document.RootElement.TryGetProperty("code", out JsonElement c) ? c.GetRawText() : "";
			if (message.Contains("invalid", StringComparison.OrdinalIgnoreCase))
			{
				return "invalid application id";
			}
			if (!string.IsNullOrWhiteSpace(message))
			{
				return $"closed ({code}) {message}";
			}
		}
		catch (JsonException)
		{
		}
		return "handshake rejected";
	}

	private static string DescribeError(string payload)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(payload);
			if (document.RootElement.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.Object
				&& data.TryGetProperty("message", out JsonElement nested) && !string.IsNullOrWhiteSpace(nested.GetString()))
			{
				return nested.GetString() ?? "activity rejected";
			}
			if (document.RootElement.TryGetProperty("message", out JsonElement message) && !string.IsNullOrWhiteSpace(message.GetString()))
			{
				return message.GetString() ?? "activity rejected";
			}
		}
		catch (JsonException)
		{
		}
		return "activity rejected";
	}

	private async Task SendActivityAsync(Stream pipe, CancellationToken token)
	{
		Dictionary<string, object?> activity = BuildActivity(AppSettings.Instance);
		string json = JsonSerializer.Serialize(new
		{
			cmd = "SET_ACTIVITY",
			args = new
			{
				pid = Environment.ProcessId,
				activity
			},
			nonce = Guid.NewGuid().ToString()
		});
		await WriteFrameAsync(pipe, OpFrame, json, token);
	}

	/// <summary>
	/// Builds the presence payload from the user's templates. An empty template hides
	/// that line instead of posting a blank one, so either line can be switched off.
	/// </summary>
	private Dictionary<string, object?> BuildActivity(AppSettings settings)
	{
		int bpm = _bpm;
		string track = _track.Trim();
		string artist = _artist.Trim();
		string tier = ((bpm >= settings.BpmHigh) ? "HIGH" : ((bpm >= settings.BpmMed) ? "MED" : "LOW"));
		string nowPlaying = (string.IsNullOrWhiteSpace(track)
			? "♥ Heartix Monitor " + AppVersion.Display
			: (string.IsNullOrWhiteSpace(artist) ? "♪ " + track : "♪ " + track + " — " + artist));
		Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["{bpm}"] = ((bpm > 0) ? bpm.ToString() : "—"),
			["{tier}"] = tier,
			["{heartrate}"] = ((bpm > 0) ? $"{bpm} BPM · {tier}" : "Waiting for heart rate"),
			["{heart}"] = "♥",
			["{track}"] = track,
			["{artist}"] = artist,
			["{app}"] = MediaAppNames.Display(_app),
			["{nowplaying}"] = nowPlaying,
			["{version}"] = AppVersion.Display,
			["{time}"] = DateTime.Now.ToString("h:mm tt"),
			["{elapsed}"] = FormatElapsed(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - _startedAt)
		};
		string details = RenderTemplate(settings.DiscordDetailsTemplate, values);
		string state = RenderTemplate(settings.DiscordStateTemplate, values);
		Dictionary<string, object?> activity = new Dictionary<string, object?>();
		if (!string.IsNullOrWhiteSpace(details))
		{
			activity["details"] = Trim(details, 128);
		}
		if (!string.IsNullOrWhiteSpace(state))
		{
			activity["state"] = Trim(state, 128);
		}
		if (activity.Count == 0)
		{
			activity["details"] = "♥ Heartix Monitor " + AppVersion.Display;
		}
		if (settings.DiscordShowElapsed)
		{
			activity["timestamps"] = new
			{
				start = _startedAt
			};
		}
		// Discord ranks presence by activity type: competing beats streaming, playing
		// and listening/watching, which is what keeps other apps from hiding this one.
		// RPC only accepts 0 (playing), 2 (listening), 3 (watching) and 5 (competing).
		int type = settings.DiscordActivityType;
		activity["type"] = ((type == 0 || type == 2 || type == 3 || type == 5) ? type : 0);
		return activity;
	}

	private static string RenderTemplate(string? template, Dictionary<string, string> values)
	{
		if (string.IsNullOrWhiteSpace(template))
		{
			return "";
		}
		string text = template.Replace("\r", " ").Replace("\n", " ");
		foreach (KeyValuePair<string, string> pair in values)
		{
			text = text.Replace(pair.Key, pair.Value, StringComparison.OrdinalIgnoreCase);
		}
		while (text.Contains("  ", StringComparison.Ordinal))
		{
			text = text.Replace("  ", " ", StringComparison.Ordinal);
		}
		return text.Trim().Trim(' ', '·', '—', '|', '•', ',', '-');
	}

	private static string FormatElapsed(long seconds)
	{
		if (seconds < 0)
		{
			seconds = 0;
		}
		long hours = seconds / 3600;
		long minutes = seconds % 3600 / 60;
		return ((hours > 0) ? $"{hours}h {minutes:00}m" : $"{minutes}m");
	}

	private async Task DrainAsync(Stream pipe, CancellationTokenSource connectionCts)
	{
		try
		{
			while (!connectionCts.IsCancellationRequested)
			{
				(int op, string payload) = await ReadFrameAsync(pipe, connectionCts.Token);
				if (op == OpPing)
				{
					await WriteFrameAsync(pipe, OpPong, payload, connectionCts.Token);
				}
				else if (op == OpClose)
				{
					SetStatus("Discord: " + DescribeClose(payload));
					connectionCts.Cancel();
					return;
				}
				else if (payload.Contains("\"ERROR\"", StringComparison.Ordinal))
				{
					// Discord reports a rejected activity as an ERROR event. Without this the
					// app kept saying "connected" while nothing appeared on the profile.
					SetStatus("Discord: " + DescribeError(payload));
				}
			}
		}
		catch
		{
			if (!connectionCts.IsCancellationRequested)
			{
				connectionCts.Cancel();
			}
		}
	}

	private static async Task WriteFrameAsync(Stream pipe, int opcode, string json, CancellationToken token)
	{
		byte[] payload = Encoding.UTF8.GetBytes(json);
		byte[] header = new byte[8];
		BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0, 4), opcode);
		BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4, 4), payload.Length);
		await pipe.WriteAsync(header, token);
		await pipe.WriteAsync(payload, token);
		await pipe.FlushAsync(token);
	}

	private static async Task<(int Opcode, string Payload)> ReadFrameAsync(Stream pipe, CancellationToken token)
	{
		byte[] header = new byte[8];
		await ReadExactAsync(pipe, header, token);
		int opcode = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(0, 4));
		int length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4, 4));
		if (length <= 0)
		{
			return (opcode, string.Empty);
		}
		byte[] payload = new byte[length];
		await ReadExactAsync(pipe, payload, token);
		return (opcode, Encoding.UTF8.GetString(payload));
	}

	private static async Task ReadExactAsync(Stream pipe, byte[] buffer, CancellationToken token)
	{
		int offset = 0;
		while (offset < buffer.Length)
		{
			int read = await pipe.ReadAsync(buffer.AsMemory(offset), token);
			if (read <= 0)
			{
				throw new EndOfStreamException();
			}
			offset += read;
		}
	}

	private static string Trim(string value, int max)
	{
		if (value.Length <= max)
		{
			return value;
		}
		return value.Substring(0, max - 1) + "…";
	}

	private static async Task Delay(int milliseconds, CancellationToken token)
	{
		try
		{
			await Task.Delay(milliseconds, token);
		}
		catch (OperationCanceledException)
		{
		}
	}

	private void SetStatus(string status)
	{
		if (status == _status)
		{
			return;
		}
		_status = status;
		try
		{
			StatusChanged?.Invoke(status);
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}
		_disposed = true;
		try
		{
			_cts?.Cancel();
		}
		catch
		{
		}
		try
		{
			_loop?.Wait(500);
		}
		catch
		{
		}
		_cts?.Dispose();
		_cts = null;
	}
}

/// <summary>Raised when Discord rejects the handshake, so the reason can reach the UI.</summary>
public sealed class DiscordRpcException : Exception
{
	public DiscordRpcException(string message)
		: base(message)
	{
	}
}
