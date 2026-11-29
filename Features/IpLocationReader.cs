using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace HeartixOSC;

public sealed class IpLocationReader
{
	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(8.0)
	};

	private IpLocationInfo? _cached;

	private DateTime _cachedAt = DateTime.MinValue;

	private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(1.0);

	public async Task<IpLocationInfo?> GetCurrentAsync(bool force = false)
	{
		if (!force && _cached != null && DateTime.UtcNow - _cachedAt < CacheLifetime)
		{
			return _cached;
		}
		IpLocationInfo ipLocationInfo = await FetchAsync();
		if (ipLocationInfo != null)
		{
			_cached = ipLocationInfo;
			_cachedAt = DateTime.UtcNow;
		}
		return ipLocationInfo;
	}

	private static async Task<IpLocationInfo?> FetchAsync()
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(await Http.GetStringAsync("http://ip-api.com/json/?fields=status,city,regionName,country,zip,lat,lon"));
			JsonElement rootElement = jsonDocument.RootElement;
			JsonElement value2;
			JsonElement value3;
			JsonElement value4;
			JsonElement value5;
			JsonElement value6;
			JsonElement value7;
			if (rootElement.TryGetProperty("status", out var value) && value.GetString() == "success")
			{
				return new IpLocationInfo
				{
					City = (rootElement.TryGetProperty("city", out value2) ? (value2.GetString() ?? "") : ""),
					Region = (rootElement.TryGetProperty("regionName", out value3) ? (value3.GetString() ?? "") : ""),
					Country = (rootElement.TryGetProperty("country", out value4) ? (value4.GetString() ?? "") : ""),
					Zip = (rootElement.TryGetProperty("zip", out value5) ? (value5.GetString() ?? "") : ""),
					Lat = (rootElement.TryGetProperty("lat", out value6) ? value6.GetDouble() : 0.0),
					Lon = (rootElement.TryGetProperty("lon", out value7) ? value7.GetDouble() : 0.0)
				};
			}
		}
		catch
		{
		}
		try
		{
			using JsonDocument jsonDocument2 = JsonDocument.Parse(await Http.GetStringAsync("https://ipapi.co/json/"));
			JsonElement rootElement2 = jsonDocument2.RootElement;
			JsonElement value8;
			JsonElement value9;
			JsonElement value10;
			JsonElement value11;
			JsonElement value12;
			JsonElement value13;
			return new IpLocationInfo
			{
				City = (rootElement2.TryGetProperty("city", out value8) ? (value8.GetString() ?? "") : ""),
				Region = (rootElement2.TryGetProperty("region", out value9) ? (value9.GetString() ?? "") : ""),
				Country = (rootElement2.TryGetProperty("country_name", out value10) ? (value10.GetString() ?? "") : ""),
				Zip = (rootElement2.TryGetProperty("postal", out value11) ? (value11.GetString() ?? "") : ""),
				Lat = (rootElement2.TryGetProperty("latitude", out value12) ? value12.GetDouble() : 0.0),
				Lon = (rootElement2.TryGetProperty("longitude", out value13) ? value13.GetDouble() : 0.0)
			};
		}
		catch
		{
			return null;
		}
	}
}
