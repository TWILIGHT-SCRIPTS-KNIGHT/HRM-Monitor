using System;

namespace HeartixOSC;

public sealed class NowPlayingInfo
{
	public string Title { get; init; } = "";

	public string Artist { get; init; } = "";

	public string Album { get; init; } = "";

	public string AppName { get; init; } = "";

	public bool IsPlaying { get; init; }

	public TimeSpan Position { get; init; }

	public TimeSpan Duration { get; init; }

	public bool HasTrack => !string.IsNullOrWhiteSpace(Title);

	public string CacheKey => Artist + "|" + Title;
}
