using System.Linq;

namespace HRMMonitor.Models;

public sealed record VrDeviceStat(
	string RoleKey,
	string DisplayName,
	string Model,
	int? BatteryPercent,
	bool IsCharging,
	bool IsConnected,
	bool HasBattery);

public sealed record VrRoleDefinition(string Key, string Label, string DefaultName, string DefaultOscParam);

public static class VrStatsRoles
{
	public const string Headset = "headset";

	public const string Left = "left";

	public const string Right = "right";

	public const string Tracker1 = "tracker1";

	public const string Tracker2 = "tracker2";

	public const string Tracker3 = "tracker3";

	public const string Tracker4 = "tracker4";

	public static readonly VrRoleDefinition[] All =
	[
		new VrRoleDefinition(Headset, "Headset", "Headset", "/avatar/parameters/VRHeadsetBattery"),
		new VrRoleDefinition(Left, "Left controller", "Left controller", "/avatar/parameters/VRLeftControllerBattery"),
		new VrRoleDefinition(Right, "Right controller", "Right controller", "/avatar/parameters/VRRightControllerBattery"),
		new VrRoleDefinition(Tracker1, "Tracker 1", "Tracker 1", "/avatar/parameters/VRTracker1Battery"),
		new VrRoleDefinition(Tracker2, "Tracker 2", "Tracker 2", "/avatar/parameters/VRTracker2Battery"),
		new VrRoleDefinition(Tracker3, "Tracker 3", "Tracker 3", "/avatar/parameters/VRTracker3Battery"),
		new VrRoleDefinition(Tracker4, "Tracker 4", "Tracker 4", "/avatar/parameters/VRTracker4Battery")
	];

	public static VrRoleDefinition? Find(string key)
	{
		return All.FirstOrDefault((VrRoleDefinition role) => role.Key == key);
	}

	public static string DefaultName(string key)
	{
		return Find(key)?.DefaultName ?? key;
	}

	public static string DefaultParam(string key)
	{
		return Find(key)?.DefaultOscParam ?? "";
	}
}
