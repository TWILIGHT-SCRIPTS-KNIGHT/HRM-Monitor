using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace HRMMonitor.Models;

public class AppSettings
{
	private const string RegPath = "Software\\HRMMonitor\\v2";

	private readonly RegistryKey _key;

	public static AppSettings Instance { get; } = new AppSettings();

	public bool OscEnabled
	{
		get
		{
			return GetBool("OscEnabled", def: false);
		}
		set
		{
			Set("OscEnabled", value);
		}
	}

	public string OscIp
	{
		get
		{
			string text = Get("OscIp", "127.0.0.1");
			if (string.IsNullOrWhiteSpace(text))
			{
				return "127.0.0.1";
			}
			return text;
		}
		set
		{
			Set("OscIp", string.IsNullOrWhiteSpace(value) ? "127.0.0.1" : value);
		}
	}

	public int OscPort
	{
		get
		{
			int num = GetInt("OscPort", 9000);
			if (num <= 0 || num > 65535)
			{
				return 9000;
			}
			return num;
		}
		set
		{
			Set("OscPort", value);
		}
	}

	public string OscHrParam
	{
		get
		{
			return Get("OscHrParam", "/avatar/parameters/HR");
		}
		set
		{
			Set("OscHrParam", value);
		}
	}

	public string OscPctParam
	{
		get
		{
			return Get("OscPctParam", "/avatar/parameters/HRPercent");
		}
		set
		{
			Set("OscPctParam", value);
		}
	}

	public bool ChatboxEnabled
	{
		get
		{
			return GetBool("ChatboxEnabled", def: false);
		}
		set
		{
			Set("ChatboxEnabled", value);
		}
	}

	public string ChatboxTemplate
	{
		get
		{
			return Get("ChatboxTemplate", "{icon} {bpm} BPM  ( {tier} )\n[{bar}]");
		}
		set
		{
			Set("ChatboxTemplate", value);
		}
	}

	public bool ChatboxSpotify
	{
		get
		{
			return GetBool("ChatboxSpotify", def: false);
		}
		set
		{
			Set("ChatboxSpotify", value);
		}
	}

	public double OverlayOpacity
	{
		get
		{
			return GetDouble("OverlayOpacity", 0.92);
		}
		set
		{
			Set("OverlayOpacity", value);
		}
	}

	public bool ShakeEnabled
	{
		get
		{
			return GetBool("ShakeEnabled", def: true);
		}
		set
		{
			Set("ShakeEnabled", value);
		}
	}

	public bool HeartbeatSoundEnabled
	{
		get
		{
			return GetBool("HeartbeatSound", def: true);
		}
		set
		{
			Set("HeartbeatSound", value);
		}
	}

	public bool HideToTray
	{
		get
		{
			return GetBool("HideToTray", def: true);
		}
		set
		{
			Set("HideToTray", value);
		}
	}

	public bool UnicodeEmojiMode
	{
		get
		{
			return GetBool("UnicodeEmoji", def: true);
		}
		set
		{
			Set("UnicodeEmoji", value);
		}
	}

	public bool InvisibleChatbox
	{
		get
		{
			return GetBool("InvisibleChatbox", def: false);
		}
		set
		{
			Set("InvisibleChatbox", value);
		}
	}

	public bool SharingEnabled
	{
		get
		{
			return GetBool("SharingEnabled", def: false);
		}
		set
		{
			Set("SharingEnabled", value);
		}
	}

	public string RoomCode
	{
		get
		{
			string text = _key.GetValue("RoomCode") as string;
			if (string.IsNullOrEmpty(text))
			{
				text = GenerateRoomCode();
				_key.SetValue("RoomCode", text);
			}
			return text;
		}
		set
		{
			Set("RoomCode", value);
		}
	}

	public string GroupRoomCodes
	{
		get
		{
			return Get("GroupRoomCodes", "");
		}
		set
		{
			Set("GroupRoomCodes", value);
		}
	}

	public string ViewerRoomCode
	{
		get
		{
			return Get("ViewerRoomCode", "");
		}
		set
		{
			Set("ViewerRoomCode", value);
		}
	}

	public bool SpotifyEnabled
	{
		get
		{
			return GetBool("SpotifyEnabled", def: false);
		}
		set
		{
			Set("SpotifyEnabled", value);
		}
	}

	public string SpotifyClientId
	{
		get
		{
			return Get("SpotifyClientId", "");
		}
		set
		{
			Set("SpotifyClientId", value);
		}
	}

	public string SpotifyClientSecret
	{
		get
		{
			return Get("SpotifyClientSecret", "");
		}
		set
		{
			Set("SpotifyClientSecret", value);
		}
	}

	public string SpotifyRedirectUri
	{
		get
		{
			return Get("SpotifyRedirectUri", "http://127.0.0.1:8888/callback");
		}
		set
		{
			Set("SpotifyRedirectUri", value);
		}
	}

	public string SpotifyAccessToken
	{
		get
		{
			return Get("SpotifyAccessToken", "");
		}
		set
		{
			Set("SpotifyAccessToken", value);
		}
	}

	public string SpotifyRefreshToken
	{
		get
		{
			return Get("SpotifyRefreshToken", "");
		}
		set
		{
			Set("SpotifyRefreshToken", value);
		}
	}

	public long SpotifyTokenExpiry
	{
		get
		{
			return GetInt("SpotifyTokenExpiry", 0);
		}
		set
		{
			_key.SetValue("SpotifyTokenExpiry", value.ToString());
		}
	}

	public bool SteamVrEnabled
	{
		get
		{
			return GetBool("SteamVrEnabled", def: false);
		}
		set
		{
			Set("SteamVrEnabled", value);
		}
	}

	public string VrHand
	{
		get
		{
			return Get("VrHand", "Left");
		}
		set
		{
			Set("VrHand", value);
		}
	}

	public bool VrRaiseToView
	{
		get
		{
			return GetBool("VrRaiseToView", def: true);
		}
		set
		{
			Set("VrRaiseToView", value);
		}
	}

	public float VrOverlaySize
	{
		get
		{
			if (!float.TryParse(Get("VrOverlaySize", "0.08"), out var result))
			{
				return 0.08f;
			}
			return Math.Clamp(result, 0.03f, 0.3f);
		}
		set
		{
			Set("VrOverlaySize", Math.Clamp(value, 0.03f, 0.3f).ToString());
		}
	}

	public float VrRotation
	{
		get
		{
			if (!float.TryParse(Get("VrRotation", "0"), out var result))
			{
				return 0f;
			}
			return Math.Clamp(result, -180f, 180f);
		}
		set
		{
			Set("VrRotation", Math.Clamp(value, -180f, 180f).ToString());
		}
	}

	public float VrPitch
	{
		get
		{
			if (!float.TryParse(Get("VrPitch", "0"), out var result))
			{
				return 0f;
			}
			return Math.Clamp(result, -180f, 180f);
		}
		set
		{
			Set("VrPitch", Math.Clamp(value, -180f, 180f).ToString());
		}
	}

	public float VrYaw
	{
		get
		{
			if (!float.TryParse(Get("VrYaw", "0"), out var result))
			{
				return 0f;
			}
			return Math.Clamp(result, -180f, 180f);
		}
		set
		{
			Set("VrYaw", Math.Clamp(value, -180f, 180f).ToString());
		}
	}

	public bool DiscordPresenceEnabled
	{
		get
		{
			return GetBool("DiscordPresenceEnabled", def: false);
		}
		set
		{
			Set("DiscordPresenceEnabled", value);
		}
	}

	public string DiscordAppIdUrl
	{
		get
		{
			return Get("DiscordAppIdUrl", "https://multi-purpose-hrm-monitor-for-vrc-production.up.railway.app/discord/app");
		}
		set
		{
			Set("DiscordAppIdUrl", value?.Trim() ?? "");
		}
	}

	public string DiscordAppIdCache
	{
		get
		{
			return Get("DiscordAppIdCache", "");
		}
		set
		{
			Set("DiscordAppIdCache", value?.Trim() ?? "");
		}
	}

	public int DiscordAppIdCachedAt
	{
		get
		{
			return GetInt("DiscordAppIdCachedAt", 0);
		}
		set
		{
			Set("DiscordAppIdCachedAt", value);
		}
	}

	public bool DiscordUseManualAppId
	{
		get
		{
			return GetBool("DiscordUseManualAppId", def: false);
		}
		set
		{
			Set("DiscordUseManualAppId", value);
		}
	}

	public string DiscordClientId
	{
		get
		{
			return Get("DiscordClientId", "");
		}
		set
		{
			Set("DiscordClientId", value?.Trim() ?? "");
		}
	}

	public string DiscordDetailsTemplate
	{
		get
		{
			return Get("DiscordDetailsTemplate", "♥ {heartrate}");
		}
		set
		{
			Set("DiscordDetailsTemplate", value ?? "");
		}
	}

	public string DiscordStateTemplate
	{
		get
		{
			return Get("DiscordStateTemplate", "{nowplaying}");
		}
		set
		{
			Set("DiscordStateTemplate", value ?? "");
		}
	}

	/// <summary>
	/// Discord activity type sent with SET_ACTIVITY. Playing (0) is the default because it
	/// is the shape Discord has always rendered; Competing (5) ranks higher in the activity
	/// list (competing &gt; streaming &gt; playing &gt; watching/listening) and is one click away.
	/// RPC accepts only 0, 2, 3 and 5.
	/// </summary>
	public int DiscordActivityType
	{
		get
		{
			return GetInt("DiscordActivityType", 0);
		}
		set
		{
			Set("DiscordActivityType", value);
		}
	}

	public bool DiscordShowElapsed
	{
		get
		{
			return GetBool("DiscordShowElapsed", def: true);
		}
		set
		{
			Set("DiscordShowElapsed", value);
		}
	}

	public float VrOffsetX
	{
		get
		{
			return GetFloat("VrOffsetX", 0f);
		}
		set
		{
			Set("VrOffsetX", value.ToString());
		}
	}

	public float VrOffsetY
	{
		get
		{
			return GetFloat("VrOffsetY", 0f);
		}
		set
		{
			Set("VrOffsetY", value.ToString());
		}
	}

	public float VrOffsetZ
	{
		get
		{
			return GetFloat("VrOffsetZ", 0f);
		}
		set
		{
			Set("VrOffsetZ", value.ToString());
		}
	}

	/// <summary>
	/// The dev key password, remembered across launches so a dev key logs in
	/// automatically. It is encrypted against this machine, so a copied registry
	/// value does not decrypt anywhere else.
	/// </summary>
	public string DevPassword
	{
		get
		{
			return Unprotect(Get("DevPasswordEnc", ""));
		}
		set
		{
			string plain = value ?? "";
			Set("DevPasswordEnc", (plain.Length == 0) ? "" : Protect(plain));
		}
	}

	private static byte[] PasswordKey()
	{
		string machineGuid = (Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography")?.GetValue("MachineGuid") as string) ?? "unknown";
		return SHA256.HashData(Encoding.UTF8.GetBytes("HRM-DEV-PASSWORD|" + machineGuid + "|" + Environment.MachineName));
	}

	private static string Protect(string value)
	{
		try
		{
			using Aes aes = Aes.Create();
			aes.Key = PasswordKey();
			aes.GenerateIV();
			byte[] cipher = aes.EncryptCbc(Encoding.UTF8.GetBytes(value), aes.IV, PaddingMode.PKCS7);
			byte[] payload = new byte[aes.IV.Length + cipher.Length];
			Buffer.BlockCopy(aes.IV, 0, payload, 0, aes.IV.Length);
			Buffer.BlockCopy(cipher, 0, payload, aes.IV.Length, cipher.Length);
			return Convert.ToBase64String(payload);
		}
		catch
		{
			return "";
		}
	}

	private static string Unprotect(string stored)
	{
		if (string.IsNullOrWhiteSpace(stored))
		{
			return "";
		}
		try
		{
			byte[] payload = Convert.FromBase64String(stored);
			using Aes aes = Aes.Create();
			aes.Key = PasswordKey();
			int ivLength = aes.BlockSize / 8;
			if (payload.Length <= ivLength)
			{
				return "";
			}
			byte[] iv = new byte[ivLength];
			Buffer.BlockCopy(payload, 0, iv, 0, ivLength);
			return Encoding.UTF8.GetString(aes.DecryptCbc(payload.AsSpan(ivLength), iv, PaddingMode.PKCS7));
		}
		catch
		{
			return "";
		}
	}

	public bool HrAutoConnect
	{
		get
		{
			return GetBool("HrAutoConnect", def: true);
		}
		set
		{
			Set("HrAutoConnect", value);
		}
	}

	public string AccentColor
	{
		get
		{
			return Get("AccentColor", "#FFe03535");
		}
		set
		{
			Set("AccentColor", value);
		}
	}

	public string Theme
	{
		get
		{
			return Get("Theme", "Dark");
		}
		set
		{
			Set("Theme", value);
		}
	}

	public string UiFont
	{
		get
		{
			return Get("UiFont", "Quicksand");
		}
		set
		{
			Set("UiFont", value);
		}
	}

	public double UiScalePercent
	{
		get
		{
			return GetDouble("UiScalePercent", 100.0);
		}
		set
		{
			Set("UiScalePercent", value);
		}
	}

	public double GlassOpacityPercent
	{
		get
		{
			return GetDouble("GlassOpacityPercent", 65.0);
		}
		set
		{
			Set("GlassOpacityPercent", value);
		}
	}

	public bool TrueTransparency
	{
		get
		{
			return GetBool("TrueTransparency", def: false);
		}
		set
		{
			Set("TrueTransparency", value);
		}
	}

	public bool ShowDevTag
	{
		get
		{
			return GetBool("ShowDevTag", def: true);
		}
		set
		{
			Set("ShowDevTag", value);
		}
	}

	public string LicenseKey
	{
		get
		{
			return Get("LicenseKey", "");
		}
		set
		{
			Set("LicenseKey", value);
		}
	}

	public string UsageDate
	{
		get
		{
			return Get("UsageDate", "");
		}
		set
		{
			Set("UsageDate", value);
		}
	}

	public int UsageSeconds
	{
		get
		{
			return GetInt("UsageSeconds", 0);
		}
		set
		{
			Set("UsageSeconds", value);
		}
	}

	public string Pronoun
	{
		get
		{
			return Get("Pronoun", "My");
		}
		set
		{
			Set("Pronoun", value);
		}
	}

	public bool FriendHrOscEnabled
	{
		get
		{
			return GetBool("FriendHrOscEnabled", def: false);
		}
		set
		{
			Set("FriendHrOscEnabled", value);
		}
	}

	public string FriendHrOscParam
	{
		get
		{
			return Get("FriendHrOscParam", "/avatar/parameters/FriendHR");
		}
		set
		{
			Set("FriendHrOscParam", value);
		}
	}

	public int BpmHigh
	{
		get
		{
			return GetInt("BpmHigh", 140);
		}
		set
		{
			Set("BpmHigh", value);
		}
	}

	public int BpmMed
	{
		get
		{
			return GetInt("BpmMed", 100);
		}
		set
		{
			Set("BpmMed", value);
		}
	}

	private AppSettings()
	{
		_key = Registry.CurrentUser.CreateSubKey("Software\\HRMMonitor\\v2");
	}

	private string Get(string key, string def)
	{
		return (_key.GetValue(key) as string) ?? def;
	}

	private bool GetBool(string key, bool def)
	{
		if (!(_key.GetValue(key) is int num))
		{
			return def;
		}
		return num != 0;
	}

	private int GetInt(string key, int def)
	{
		object value = _key.GetValue(key);
		if (value is int)
		{
			return (int)value;
		}
		return def;
	}

	private double GetDouble(string key, double def)
	{
		if (!double.TryParse(_key.GetValue(key) as string, out var result))
		{
			return def;
		}
		return result;
	}

	private float GetFloat(string key, float def)
	{
		if (!float.TryParse(_key.GetValue(key) as string, out var result))
		{
			return def;
		}
		return result;
	}

	private void Set(string key, string value)
	{
		_key.SetValue(key, value);
	}

	private void Set(string key, bool value)
	{
		_key.SetValue(key, value ? 1 : 0);
	}

	private void Set(string key, int value)
	{
		_key.SetValue(key, value);
	}

	private void Set(string key, double value)
	{
		_key.SetValue(key, value.ToString());
	}

	private static string GenerateRoomCode()
	{
		Random rng = new Random();
		return new string((from _ in Enumerable.Range(0, 6)
			select "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"[rng.Next("ABCDEFGHJKLMNPQRSTUVWXYZ23456789".Length)]).ToArray());
	}
}
