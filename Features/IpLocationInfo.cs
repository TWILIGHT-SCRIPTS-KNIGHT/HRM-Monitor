namespace HeartixOSC;

public sealed class IpLocationInfo
{
	public string City { get; init; } = "";

	public string Region { get; init; } = "";

	public string Country { get; init; } = "";

	public string Zip { get; init; } = "";

	public double Lat { get; init; }

	public double Lon { get; init; }

	public string DisplayTown
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(City))
			{
				if (!string.IsNullOrWhiteSpace(Region))
				{
					return City + ", " + Region;
				}
				return City;
			}
			return "Unknown";
		}
	}
}
