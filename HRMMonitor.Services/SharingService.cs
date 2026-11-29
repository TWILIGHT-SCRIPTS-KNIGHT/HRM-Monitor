using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HRMMonitor.Services;

public class SharingService : IDisposable
{
	private readonly HttpClient _http = new HttpClient();

	private CancellationTokenSource _cts = new CancellationTokenSource();

	private static string RelayBase => "https://multi-purpose-hrm-monitor-for-vrc-production.up.railway.app".TrimEnd('/');

	private static string RelaySecret => "hrmMonitorSecretKey2025xYzAbc123";

	public event Action<int>? BpmReceived;

	public event Action<string>? StatusChanged;

	public async Task PublishBpmAsync(string roomCode, int bpm)
	{
		try
		{
			string requestUri = RelayBase + "/relay/" + roomCode.ToUpperInvariant();
			HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, requestUri);
			httpRequestMessage.Headers.Add("x-hrm-secret", RelaySecret);
			httpRequestMessage.Content = new StringContent(JsonSerializer.Serialize(new { bpm }), Encoding.UTF8, "application/json");
			await _http.SendAsync(httpRequestMessage);
		}
		catch
		{
		}
	}

	public Task StartViewingAsync(string roomCode)
	{
		return StartViewerAsync(roomCode);
	}

	public void StopViewing()
	{
		StopAsync();
	}

	public async Task StartViewerAsync(string roomCode)
	{
		await StopAsync();
		_cts = new CancellationTokenSource();
		string sseUrl = RelayBase + "/relay/" + roomCode.ToUpperInvariant() + "/sse";
		Task.Run(async () =>
		{
			while (!_cts.IsCancellationRequested)
			{
				StatusChanged?.Invoke("connecting");
				try
				{
					using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, sseUrl);
					req.Headers.Add("x-hrm-secret", RelaySecret);
					req.Headers.Accept.ParseAdd("text/event-stream");
					using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, _cts.Token);
					resp.EnsureSuccessStatusCode();
					StatusChanged?.Invoke("connected");
					using Stream stream = await resp.Content.ReadAsStreamAsync(_cts.Token);
					using StreamReader reader = new StreamReader(stream);
					while (!_cts.IsCancellationRequested)
					{
						string text = await reader.ReadLineAsync(_cts.Token);
						if (text == null)
						{
							break;
						}
						if (!string.IsNullOrWhiteSpace(text) && !text.StartsWith(':') && text.StartsWith("data:"))
						{
							string text2 = text;
							string json = text2.Substring(5, text2.Length - 5).Trim();
							TryParseBpm(json);
						}
					}
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch
				{
					StatusChanged?.Invoke("connecting");
					await Task.Delay(3000, _cts.Token).ContinueWith((Task _) =>
					{
					});
				}
			}
			StatusChanged?.Invoke("disconnected");
		}, _cts.Token);
	}

	private void TryParseBpm(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			int @int = jsonDocument.RootElement.GetProperty("bpm").GetInt32();
			if (@int > 0)
			{
				BpmReceived?.Invoke(@int);
			}
		}
		catch
		{
		}
	}

	public async Task StopAsync()
	{
		_cts.Cancel();
		await Task.Delay(100);
		_cts = new CancellationTokenSource();
		StatusChanged?.Invoke("disconnected");
	}

	public async Task StartHostAsync(string roomCode, Func<int> getBpm)
	{
		await StopAsync();
		_cts = new CancellationTokenSource();
		StatusChanged?.Invoke("connected");
		Task.Run(async () =>
		{
			while (!_cts.IsCancellationRequested)
			{
				await PublishBpmAsync(roomCode, getBpm());
				await Task.Delay(2000, _cts.Token).ContinueWith((Task _) =>
				{
				});
			}
		}, _cts.Token);
	}

	public void Dispose()
	{
		_cts.Cancel();
		_http.Dispose();
	}
}
