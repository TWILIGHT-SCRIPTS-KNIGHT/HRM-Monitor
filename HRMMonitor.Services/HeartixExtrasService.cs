using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HeartixOSC;
using HRMMonitor.Models;
using HeartixOSC.Core.Lyrics;

namespace HRMMonitor.Services;

	public sealed class HeartixExtrasService : IDisposable
	{
		private readonly NowPlayingReader _nowPlaying = new NowPlayingReader();

	private readonly WeatherReader _weather = new WeatherReader();

	private readonly IpLocationReader _town = new IpLocationReader();

	private readonly LyricsReader _lyrics = new LyricsReader();

	private readonly StatusRotator _rotator = new StatusRotator();

	private readonly HeartRateSmoother _smoother = new HeartRateSmoother();

	private readonly HardwareSpecsReader _hardware = new HardwareSpecsReader();

	private bool _busy;

	private DateTime _nextStatusAt = DateTime.MinValue;

	private DateTime _nextWeatherAt = DateTime.MinValue;

	private DateTime _nextTownAt = DateTime.MinValue;

	private string? _lastTrackKey;

	private LyricTrack? _lyricTrack;

	private string? _lastZip;

	private string? _lastState;

	private string _positionKey = "";

	private TimeSpan _position;

	private DateTime _positionAt = DateTime.MinValue;

	private bool _positionPlaying;

	private TimeSpan _lastSmtcPosition = TimeSpan.MinValue;

	public NowPlayingInfo? Current { get; private set; }

	public WeatherInfo? CurrentWeather { get; private set; }

	public IpLocationInfo? CurrentTown { get; private set; }

	public string? CurrentStatus { get; private set; }

	public string? CurrentLyric { get; private set; }

		public HardwareInfo? CurrentHardware { get; private set; }

		public IReadOnlyList<VrDeviceStat>? VrStats { get; set; }


	public string HardwareStatus { get; private set; } = "Hardware: off";

	public string WeatherStatus { get; private set; } = "Weather: off";

	public string LyricsStatus { get; private set; } = "Lyrics: off";

	public int? Average => _smoother.Stats?.avg;

	public string? Trend => _smoother.TrendArrow;

	public event Action? Changed;

	

	public void Dispose()
	{
		_hardware.Dispose();
	}

	public void RecordBpm(int bpm)
	{
		_smoother.Add(bpm);
	}

	public void ApplyStatuses(FeatureSettings settings)
	{
		List<string> list = (from s in settings.Statuses.Split(new char[2] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
			select s.Trim() into s
			where s.Length > 0
			select s).ToList();
		_rotator.SetStatuses(list);
		_rotator.RandomMode = settings.StatusRandom;
		_rotator.WeightedRandom = settings.StatusWeighted;
		CurrentStatus = _rotator.Current;
		_nextStatusAt = DateTime.UtcNow.AddSeconds(Math.Max(3, settings.StatusRotateSeconds));
	}

	private TimeSpan EstimatedPosition(NowPlayingInfo info, DateTime now)
	{
		if (info.CacheKey != _positionKey || _positionAt == DateTime.MinValue)
		{
			_positionKey = info.CacheKey;
			_position = info.Position;
			_positionAt = now;
			_positionPlaying = info.IsPlaying;
			_lastSmtcPosition = info.Position;
			return _position;
		}
		bool smtcAdvanced = info.Position - _lastSmtcPosition >= TimeSpan.FromSeconds(0.4);
		bool smtcSeeked = Math.Abs((info.Position - _lastSmtcPosition).TotalSeconds) >= 2.5;
		bool smtcBackward = info.Position < _lastSmtcPosition;
		_lastSmtcPosition = info.Position;
		if (_positionPlaying && !info.IsPlaying)
		{
			TimeSpan projected = _position + (now - _positionAt);
			bool plausible = info.Position > TimeSpan.Zero
				&& (info.Position >= projected - TimeSpan.FromSeconds(3.0) || (smtcSeeked && !smtcAdvanced));
			_position = (plausible ? info.Position : projected);
			if (_position < TimeSpan.Zero)
			{
				_position = TimeSpan.Zero;
			}
			_positionAt = now;
			_positionPlaying = false;
			return _position;
		}
		if (!_positionPlaying && !info.IsPlaying)
		{
			if (smtcAdvanced)
			{
				_position = info.Position;
				_positionAt = now;
			}
			return _position;
		}
		if (!_positionPlaying && info.IsPlaying)
		{
			_positionAt = now;
			_positionPlaying = true;
			return _position;
		}
		TimeSpan estimate = _position + (now - _positionAt);
		TimeSpan drift = info.Position - estimate;
		bool fresh = smtcAdvanced && drift >= TimeSpan.FromSeconds(-2.5);
		bool backwardSeek = smtcSeeked && smtcBackward;
		if (fresh || backwardSeek)
		{
			_position = info.Position;
			_positionAt = now;
			return _position;
		}
		return estimate;
	}

	private static NowPlayingInfo WithPosition(NowPlayingInfo info, TimeSpan position)
	{
		return new NowPlayingInfo
		{
			Title = info.Title,
			Artist = info.Artist,
			Album = info.Album,
			AppName = info.AppName,
			IsPlaying = info.IsPlaying,
			Position = position,
			Duration = info.Duration
		};
	}

	/// <summary>
	/// Picks the lyric line for a playback position using the same scheduler the
	/// standalone app uses: honours embedded LRC offsets, drops into instrumental
	/// gaps instead of freezing on the previous line, and rotates long lines across
	/// the time the line is on screen.
	/// </summary>
	private static string? ResolveLyricText(LyricTrack? track, TimeSpan position)
	{
		if (track == null || !track.IsSynced)
		{
			return null;
		}

		LyricCursor cursor = LyricScheduler.Resolve(track, position, TimeSpan.Zero, TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(4));
		if (cursor.Kind != LyricCursorKind.Line)
		{
			return null;
		}

		string text = LyricSegmentFormatter.Build(cursor, position, 120, showNoteIcon: false, showGapMarker: false);
		return string.IsNullOrWhiteSpace(text) ? null : text;
	}

	public async Task RefreshAsync(FeatureSettings settings)
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			bool flag = settings.ShowNowPlaying || settings.ShowLyrics || settings.ShowMusicProgress;
			if (flag)
			{
				NowPlayingInfo nowPlayingInfo = await _nowPlaying.GetCurrentAsync();
				if (nowPlayingInfo != null && nowPlayingInfo.HasTrack)
				{
					nowPlayingInfo = WithPosition(nowPlayingInfo, EstimatedPosition(nowPlayingInfo, DateTime.UtcNow));
					Current = nowPlayingInfo;
					if (settings.ShowLyrics)
					{
						if (nowPlayingInfo.CacheKey != _lastTrackKey)
						{
							_lastTrackKey = nowPlayingInfo.CacheKey;
							_lyricTrack = await _lyrics.GetLyricsAsync(nowPlayingInfo.Title, nowPlayingInfo.Artist, nowPlayingInfo.Duration);
							LyricsStatus = ((_lyricTrack != null && _lyricTrack.IsSynced) ? ("Lyrics: " + _lyricTrack.StatusText) : "Lyrics: none found");
						}
						CurrentLyric = ResolveLyricText(_lyricTrack, nowPlayingInfo.Position);
					}
					else
					{
						CurrentLyric = null;
						LyricsStatus = "Lyrics: off";
					}
				}
				else
				{
					Current = null;
					_lyricTrack = null;
					CurrentLyric = null;
					_lastTrackKey = null;
					_positionKey = "";
					_positionAt = DateTime.MinValue;
					LyricsStatus = (settings.ShowLyrics ? "Lyrics: waiting for music" : "Lyrics: off");
				}
			}
			else
			{
				Current = null;
				CurrentLyric = null;
				LyricsStatus = "Lyrics: off";
			}
			if (settings.StatusEnabled)
			{
				if (CurrentStatus == null)
				{
					ApplyStatuses(settings);
				}
				else if (DateTime.UtcNow >= _nextStatusAt)
				{
					CurrentStatus = _rotator.Advance();
					_nextStatusAt = DateTime.UtcNow.AddSeconds(Math.Max(3, settings.StatusRotateSeconds));
				}
			}
			else
			{
				CurrentStatus = null;
			}
			if (settings.ShowWeather)
			{
				string zip = (settings.UseManualLocation ? settings.Zip : null);
				string state = (settings.UseManualLocation ? settings.State : null);
				if (zip != _lastZip || state != _lastState)
				{
					_weather.SetManualLocation(zip, state);
					_lastZip = zip;
					_lastState = state;
					CurrentWeather = null;
					_nextWeatherAt = DateTime.MinValue;
				}
				if (CurrentWeather == null || DateTime.UtcNow >= _nextWeatherAt)
				{
					CurrentWeather = await _weather.GetCurrentAsync();
					_nextWeatherAt = DateTime.UtcNow.AddMinutes(4.0);
					WeatherStatus = ((CurrentWeather == null) ? "Weather: unavailable" : $"Weather: {CurrentWeather.TempFahrenheit:F0}F {CurrentWeather.Condition}");
				}
			}
			else
			{
				CurrentWeather = null;
				WeatherStatus = "Weather: off";
			}
			if (settings.ShowTown)
			{
				if (CurrentTown == null || DateTime.UtcNow >= _nextTownAt)
				{
					CurrentTown = await _town.GetCurrentAsync();
					_nextTownAt = DateTime.UtcNow.AddHours(1.0);
				}
			}
			else
			{
				CurrentTown = null;
			}
			if (settings.SendHardwareSpecs)
			{
				CurrentHardware = await Task.Run(() => _hardware.GetCurrent());
				HardwareStatus = CurrentHardware == null
					? "Hardware: sensors unavailable"
					: "Hardware: " + (string.IsNullOrWhiteSpace(CurrentHardware.CpuName) ? "CPU" : CurrentHardware.CpuName)
						+ " / " + (string.IsNullOrWhiteSpace(CurrentHardware.GpuName) ? "GPU" : CurrentHardware.GpuName);
			}
			else
			{
				CurrentHardware = null;
				HardwareStatus = "Hardware: off";
			}
			Changed?.Invoke();
		}
		finally
		{
			_busy = false;
		}
	}

	public string Build(int? bpm, FeatureSettings settings, string? devTag = null, int limit = 144)
	{
		return RichChatboxBuilder.Build(bpm, settings.ShowTrend ? Trend : null, settings.ShowAverage ? Average : null, Current, CurrentStatus, settings.StatusEnabled, settings, settings.ShowTime ? new DateTime?(DateTime.Now) : null, CurrentWeather, CurrentTown, settings.ShowLyrics ? CurrentLyric : null, devTag, limit, CurrentHardware, VrStats);
	}
}
