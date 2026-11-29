using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace HeartixOSC;

public sealed class WeatherReader
{
	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(8.0)
	};

	private double? _lat;

	private double? _lon;

	private string? _city;

	private DateTime _locationResolvedAt = DateTime.MinValue;

	private static readonly TimeSpan LocationCacheLifetime = TimeSpan.FromHours(1.0);

	private string? _manualZip;

	private string? _manualState;

	public bool IsManualLocationSet => !string.IsNullOrWhiteSpace(_manualZip);

	public void SetManualLocation(string? zip, string? state)
	{
		_manualZip = (string.IsNullOrWhiteSpace(zip) ? null : zip.Trim());
		_manualState = (string.IsNullOrWhiteSpace(state) ? null : state.Trim());
		_lat = null;
		_lon = null;
		_city = null;
		_locationResolvedAt = DateTime.MinValue;
	}

	public async Task<WeatherInfo?> GetCurrentAsync()
	{
		_ = 2;
		try
		{
			double? lat = _lat;
			int num;
			if (lat.HasValue)
			{
				lat = _lon;
				if (lat.HasValue)
				{
					num = ((DateTime.UtcNow - _locationResolvedAt > LocationCacheLifetime) ? 1 : 0);
					goto IL_0062;
				}
			}
			num = 1;
			goto IL_0062;
			IL_0062:
			if (num != 0)
			{
				(double, double, string)? tuple = ((!IsManualLocationSet) ? (await ResolveLocationFromIpAsync()) : (await ResolveFromZipAsync(_manualZip, _manualState)));
				(double, double, string)? tuple2 = tuple;
				if (!tuple2.HasValue)
				{
					return null;
				}
				(double, double, string) value = tuple2.Value;
				lat = value.Item1;
				double? lon = value.Item2;
				_lat = lat;
				_lon = lon;
				_city = value.Item3;
				_locationResolvedAt = DateTime.UtcNow;
			}
			return await FetchWeatherAsync(_lat.Value, _lon.Value, _city ?? "");
		}
		catch
		{
			return null;
		}
	}

	private static async Task<(double Lat, double Lon, string City)?> ResolveFromZipAsync(string zip, string? state)
	{
		_ = 1;
		try
		{
			string text = (string.IsNullOrWhiteSpace(state) ? Uri.EscapeDataString(zip + ", USA") : Uri.EscapeDataString(zip + ", " + state + ", USA"));
			string requestUri = "https://nominatim.openstreetmap.org/search?q=" + text + "&format=json&limit=1&countrycodes=us";
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, requestUri);
			request.Headers.Add("User-Agent", "HeartixOSC/1.0 (VRChat chatbox tool)");
			using HttpResponseMessage response = await Http.SendAsync(request);
			using JsonDocument jsonDocument = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.GetArrayLength() == 0)
			{
				return null;
			}
			JsonElement jsonElement = rootElement[0];
			double item = double.Parse(jsonElement.GetProperty("lat").GetString() ?? "0", CultureInfo.InvariantCulture);
			double item2 = double.Parse(jsonElement.GetProperty("lon").GetString() ?? "0", CultureInfo.InvariantCulture);
			object obj;
			if (!jsonElement.TryGetProperty("display_name", out var value))
			{
				obj = zip;
			}
			else
			{
				string? text2 = value.GetString();
				obj = ((text2 != null) ? text2.Split(',')[0].Trim() : null) ?? zip;
			}
			string item3 = (string)obj;
			return (item, item2, item3);
		}
		catch
		{
			return null;
		}
	}

	private static async Task<(double Lat, double Lon, string City)?> ResolveLocationFromIpAsync()
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(await Http.GetStringAsync("http://ip-api.com/json/?fields=status,lat,lon,city"));
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.GetProperty("status").GetString() != "success")
			{
				return null;
			}
			double item = rootElement.GetProperty("lat").GetDouble();
			double item2 = rootElement.GetProperty("lon").GetDouble();
			JsonElement value;
			string item3 = (rootElement.TryGetProperty("city", out value) ? (value.GetString() ?? "") : "");
			return (item, item2, item3);
		}
		catch
		{
			return null;
		}
	}

	private static async Task<WeatherInfo?> FetchWeatherAsync(double lat, double lon, string city)
	{
		try
		{
			string requestUri = "https://api.open-meteo.com/v1/forecast?latitude=" + lat.ToString("F4", CultureInfo.InvariantCulture) + "&longitude=" + lon.ToString("F4", CultureInfo.InvariantCulture) + "&current=temperature_2m,weather_code&temperature_unit=fahrenheit";
			using JsonDocument jsonDocument = JsonDocument.Parse(await Http.GetStringAsync(requestUri));
			JsonElement property = jsonDocument.RootElement.GetProperty("current");
			double num = property.GetProperty("temperature_2m").GetDouble();
			int @int = property.GetProperty("weather_code").GetInt32();
			return new WeatherInfo
			{
				TempFahrenheit = num,
				TempCelsius = (num - 32.0) * 5.0 / 9.0,
				Condition = WeatherCodeToText(@int),
				City = city
			};
		}
		catch
		{
			return null;
		}
	}

	private static string WeatherCodeToText(int code)
	{
		switch (code)
		{
		case 0:
			return "Clear";
		case 1:
		case 2:
		case 3:
			return "Partly Cloudy";
		case 45:
		case 48:
			return "Fog";
		case 51:
		case 53:
		case 55:
			return "Drizzle";
		case 56:
		case 57:
			return "Freezing Drizzle";
		case 61:
		case 63:
		case 65:
			return "Rain";
		case 66:
		case 67:
			return "Freezing Rain";
		case 71:
		case 73:
		case 75:
			return "Snow";
		case 77:
			return "Snow Grains";
		case 80:
		case 81:
		case 82:
			return "Rain Showers";
		case 85:
		case 86:
			return "Snow Showers";
		case 95:
			return "Thunderstorm";
		case 96:
		case 99:
			return "Thunderstorm + Hail";
		default:
			return "Unknown";
		}
	}
}
