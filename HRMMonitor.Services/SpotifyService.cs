using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HRMMonitor.Models;
using SpotifyAPI.Web;

namespace HRMMonitor.Services;

public class SpotifyService : IDisposable
{
	private SpotifyClient? _spotify;

	private HttpListener? _listener;

	private CancellationTokenSource _cts = new CancellationTokenSource();

	private TrackInfo? _last;

	public event Action<TrackInfo?>? TrackChanged;

	public event Action<string>? StatusChanged;

	public async Task AuthorizeAsync(string clientId, string clientSecret, string redirectUri)
	{
		await StopAsync();
		_cts = new CancellationTokenSource();
		Uri uri = new Uri(redirectUri);
		string text = $"http://{uri.Host}:{uri.Port}{uri.AbsolutePath}";
		if (!text.EndsWith("/"))
		{
			text += "/";
		}
		_listener = new HttpListener();
		_listener.Prefixes.Add(text);
		try
		{
			_listener.Start();
		}
		catch (HttpListenerException ex)
		{
			StatusChanged?.Invoke("error:listener " + ex.Message);
			return;
		}
		LoginRequest val = new LoginRequest(uri, clientId, LoginRequest.ResponseType.Code);
		val.Scope = new string[2] { "user-read-currently-playing", "user-read-playback-state" };
		Process.Start(new ProcessStartInfo(val.ToUri().ToString())
		{
			UseShellExecute = true
		});
		StatusChanged?.Invoke("authorizing");
		TaskCompletionSource<string?> tcs = new TaskCompletionSource<string>();
		Task.Run(async () =>
		{
			_ = 1;
			try
			{
				HttpListenerContext ctx = await _listener.GetContextAsync();
				string code = ctx.Request.QueryString["code"];
				byte[] bytes = Encoding.UTF8.GetBytes("<html><body><h2>HRM Monitor: authorized! You can close this tab.</h2></body></html>");
				ctx.Response.ContentType = "text/html";
				ctx.Response.ContentLength64 = bytes.Length;
				await ctx.Response.OutputStream.WriteAsync(bytes);
				ctx.Response.Close();
				tcs.TrySetResult(code);
			}
			catch
			{
				tcs.TrySetResult(null);
			}
		});
		string text2;
		try
		{
			text2 = await tcs.Task.WaitAsync(TimeSpan.FromMinutes(2.0));
		}
		catch
		{
			text2 = null;
		}
		_listener.Stop();
		_listener = null;
		if (string.IsNullOrEmpty(text2))
		{
			StatusChanged?.Invoke("error:auth timeout");
			return;
		}
		try
		{
			SpotifyClientConfig val2 = SpotifyClientConfig.CreateDefault();
			AuthorizationCodeTokenRequest val3 = new AuthorizationCodeTokenRequest(clientId, clientSecret, text2, uri);
			AuthorizationCodeTokenResponse val4 = await new OAuthClient(val2).RequestToken(val3);
			_spotify = new SpotifyClient(val4.AccessToken, "Bearer");
			AppSettings.Instance.SpotifyAccessToken = val4.AccessToken;
			AppSettings.Instance.SpotifyRefreshToken = val4.RefreshToken ?? "";
			AppSettings.Instance.SpotifyTokenExpiry = DateTimeOffset.UtcNow.AddSeconds(val4.ExpiresIn).ToUnixTimeSeconds();
			StatusChanged?.Invoke("connected");
		}
		catch (Exception ex2)
		{
			StatusChanged?.Invoke("error:" + ex2.Message);
		}
	}

	public async Task<bool> TryRestoreAsync(string clientId, string clientSecret)
	{
		AppSettings s = AppSettings.Instance;
		if (string.IsNullOrEmpty(s.SpotifyAccessToken))
		{
			return false;
		}
		try
		{
			if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= s.SpotifyTokenExpiry - 60 && !string.IsNullOrEmpty(s.SpotifyRefreshToken))
			{
				SpotifyClientConfig val = SpotifyClientConfig.CreateDefault();
				AuthorizationCodeRefreshRequest val2 = new AuthorizationCodeRefreshRequest(clientId, clientSecret, s.SpotifyRefreshToken);
				AuthorizationCodeRefreshResponse val3 = await new OAuthClient(val).RequestToken(val2);
				s.SpotifyAccessToken = val3.AccessToken;
				s.SpotifyTokenExpiry = DateTimeOffset.UtcNow.AddSeconds(val3.ExpiresIn).ToUnixTimeSeconds();
			}
			_spotify = new SpotifyClient(s.SpotifyAccessToken, "Bearer");
			StatusChanged?.Invoke("connected");
			return true;
		}
		catch
		{
			s.SpotifyAccessToken = "";
			s.SpotifyRefreshToken = "";
			return false;
		}
	}

	public Task StartAsync(string clientId, string clientSecret, string redirectUri)
	{
		StartPolling();
		return Task.CompletedTask;
	}

	public void Stop()
	{
		_cts.Cancel();
	}

	public void StartPolling()
	{
		_cts = new CancellationTokenSource();
		Task.Run(async () =>
		{
			while (!_cts.IsCancellationRequested)
			{
				if (_spotify != null)
				{
					try
					{
						CurrentlyPlaying val = await _spotify.Player.GetCurrentlyPlaying(new PlayerCurrentlyPlayingRequest(PlayerCurrentlyPlayingRequest.AdditionalTypes.All));
						TrackInfo trackInfo = null;
						IPlayableItem obj = ((val != null) ? val.Item : null);
						FullTrack val2 = (FullTrack)(object)((obj is FullTrack) ? obj : null);
						if (val2 != null)
						{
							trackInfo = new TrackInfo(val2.Name, string.Join(", ", val2.Artists.Select((SimpleArtist a) => a.Name)), val.IsPlaying);
						}
						if (!object.Equals(trackInfo, _last))
						{
							_last = trackInfo;
							TrackChanged?.Invoke(trackInfo);
						}
					}
					catch
					{
					}
				}
				await Task.Delay(3000, _cts.Token).ContinueWith((Task _) =>
				{
				});
			}
		}, _cts.Token);
	}

	public async Task StopAsync()
	{
		_cts.Cancel();
		_listener?.Stop();
		_listener = null;
		_spotify = null;
		_last = null;
		await Task.Delay(100);
		TrackChanged?.Invoke(null);
	}

	public void Dispose()
	{
		StopAsync().GetAwaiter().GetResult();
	}
}
