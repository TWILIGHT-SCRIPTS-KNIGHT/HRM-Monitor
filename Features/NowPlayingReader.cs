using System;
using System.Threading.Tasks;
using Windows.Media.Control;

namespace HeartixOSC;

public sealed class NowPlayingReader
{
	public async Task<NowPlayingInfo?> GetCurrentAsync()
	{
		_ = 1;
		try
		{
			GlobalSystemMediaTransportControlsSession session = (await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetCurrentSession();
			if (session == null)
			{
				return null;
			}
			GlobalSystemMediaTransportControlsSessionMediaProperties globalSystemMediaTransportControlsSessionMediaProperties = await session.TryGetMediaPropertiesAsync();
			if (globalSystemMediaTransportControlsSessionMediaProperties == null)
			{
				return null;
			}
			GlobalSystemMediaTransportControlsSessionPlaybackInfo playbackInfo = session.GetPlaybackInfo();
			bool isPlaying = (object)playbackInfo != null && playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
			TimeSpan position = TimeSpan.Zero;
			TimeSpan timeSpan = TimeSpan.Zero;
			try
			{
				GlobalSystemMediaTransportControlsSessionTimelineProperties timelineProperties = session.GetTimelineProperties();
				position = timelineProperties.Position;
				timeSpan = timelineProperties.EndTime - timelineProperties.StartTime;
				if (timeSpan < TimeSpan.Zero)
				{
					timeSpan = TimeSpan.Zero;
				}
			}
			catch
			{
			}
			return new NowPlayingInfo
			{
				Title = (globalSystemMediaTransportControlsSessionMediaProperties.Title ?? ""),
				Artist = (globalSystemMediaTransportControlsSessionMediaProperties.Artist ?? ""),
				Album = (globalSystemMediaTransportControlsSessionMediaProperties.AlbumTitle ?? ""),
				AppName = (session.SourceAppUserModelId ?? ""),
				IsPlaying = isPlaying,
				Position = position,
				Duration = timeSpan
			};
		}
		catch
		{
			return null;
		}
	}
}
