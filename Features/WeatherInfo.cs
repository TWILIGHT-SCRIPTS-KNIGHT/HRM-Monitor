namespace HeartixOSC;

public sealed class WeatherInfo
{
	public double TempFahrenheit { get; init; }

	public double TempCelsius { get; init; }

	public string Condition { get; init; } = "";

	public string City { get; init; } = "";
}
