using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace HRMMonitor.Services;

public static class DevKeyManager
{
	private sealed class DevKeyDef
	{
		public readonly int Slot;

		public readonly byte[] Encrypted;

		public readonly string Hash;

		public readonly bool HwidLocked;

		public readonly string? FixedUsername;

		public DevKeyDef(int slot, byte[] enc, string hash, bool hwid, string? username = null)
		{
			Slot = slot;
			Encrypted = enc;
			Hash = hash;
			HwidLocked = hwid;
			FixedUsername = username;
		}
	}

	public enum DevKeyResult
	{
		NotADevKey,
		PasswordRequired,
		PasswordWrong,
		HwidMismatch,
		HwidNotBound,
		Valid
	}

	private static readonly byte[] _rotKey = new byte[32]
	{
		163, 127, 45, 145, 228, 92, 24, 187, 51, 106,
		240, 71, 158, 210, 132, 12, 113, 174, 59, 85,
		201, 23, 141, 246, 78, 34, 184, 96, 218, 57,
		117, 26
	};

	private static readonly byte[] _pepper = Encoding.UTF8.GetBytes("HRM-D3V-S3CR3T-K3Y-2025-CRIMSON");

	private static readonly DevKeyDef[] _keys = new DevKeyDef[9]
	{
		new DevKeyDef(1, new byte[13]
		{
			42, 238, 81, 216, 150, 16, 191, 253, 64, 37,
			142, 201, 11
		}, "d3d07a5b8accc4a4c48336ab5c47bd1f0b82fdf9b9350f93f66b18ba3563c656", hwid: false, "CRIMSON-OWNER"),
		new DevKeyDef(2, new byte[19]
		{
			147, 5, 215, 175, 32, 122, 63, 232, 95, 217,
			150, 18, 190, 234, 76, 36, 159, 217, 7
		}, "3b93e1a290c88ec28129422874c80676a26a862027c27fc8702bae9d7bb5d4d9", hwid: false, "Kagami Proud Latina"),
		new DevKeyDef(3, new byte[9] { 147, 16, 190, 251, 64, 59, 156, 222, 2 }, "7748710abe4f471d2e7c4679052110c760c6ea5080c49c3091c3978f0c36599c", hwid: false, "LEGENDZ"),
		new DevKeyDef(4, new byte[8] { 31, 169, 232, 93, 47, 156, 222, 2 }, "03df8e12dfd5f00ab11f2a1f21594734b01ad7f6e451c9efd226030eee1a2555", hwid: true),
		new DevKeyDef(5, new byte[9] { 150, 19, 180, 242, 64, 47, 156, 222, 2 }, "88403c4dd1086e974a36b32c2c81b57ae98212af154c1b82d9b3b0ea46b3f69c", hwid: true),
		new DevKeyDef(6, new byte[12]
		{
			242, 67, 194, 132, 10, 179, 251, 76, 59, 156,
			222, 2
		}, "d48d8b0b833df85c017e81ee8b7cf079ebfc7076ce015a0c5c0fce3010506f75", hwid: true),
		new DevKeyDef(7, Array.Empty<byte>(), "f62eac1b7489ab6d0ba6578994e7c7c7bde632e86df4fbefa34a83f42c05fbb5", hwid: false, "Milky"),
		new DevKeyDef(8, Array.Empty<byte>(), "d8cbc91eaf157d03a4f33a8fe99cd026d920ea0ca0f90391a7e6d47c8d7508b5", hwid: true, "devconvict"),
		new DevKeyDef(9, Array.Empty<byte>(), "818977521010abf4fb2e1b031b510b5c9c4094177fe2a1bca6353c47eab0e395", hwid: false, "milk")
	};

	private const string RegPath = "Software\\HRMMonitor\\v2\\DevKeys";

	public static DevKeyResult Validate(string input, string password, out int slot)
	{
		slot = 0;
		if (string.IsNullOrWhiteSpace(input))
		{
			return DevKeyResult.NotADevKey;
		}
		DevKeyDef devKeyDef = FindDef(input.Trim());
		if (devKeyDef == null)
		{
			return DevKeyResult.NotADevKey;
		}
		slot = devKeyDef.Slot;
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		if (!(registryKey.GetValue($"pw_{devKeyDef.Slot}") is string stored))
		{
			return DevKeyResult.PasswordRequired;
		}
		if (!VerifyPassword(password, stored))
		{
			return DevKeyResult.PasswordWrong;
		}
		if (devKeyDef.HwidLocked)
		{
			string text = registryKey.GetValue($"hwid_{devKeyDef.Slot}") as string;
			string hwid = GetHwid();
			if (text == null)
			{
				return DevKeyResult.HwidNotBound;
			}
			if (text != hwid)
			{
				return DevKeyResult.HwidMismatch;
			}
		}
		return DevKeyResult.Valid;
	}

	public static bool SetPassword(int slot, string newPassword)
	{
		if (string.IsNullOrWhiteSpace(newPassword))
		{
			return false;
		}
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		if (registryKey.GetValue($"pw_{slot}") != null)
		{
			return false;
		}
		registryKey.SetValue($"pw_{slot}", HashPassword(newPassword));
		return true;
	}

	public static bool BindHwid(int slot)
	{
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		if (registryKey.GetValue($"hwid_{slot}") != null)
		{
			return false;
		}
		registryKey.SetValue($"hwid_{slot}", GetHwid());
		return true;
	}

	public static bool HasPassword(int slot)
	{
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		return registryKey?.GetValue($"pw_{slot}") != null;
	}

	public static bool HasHwid(int slot)
	{
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		return registryKey?.GetValue($"hwid_{slot}") != null;
	}

	public static string GetUsername(int slot)
	{
		DevKeyDef devKeyDef = _keys.FirstOrDefault((DevKeyDef k) => k.Slot == slot);
		if (devKeyDef == null)
		{
			return $"DEV-{slot}";
		}
		if (devKeyDef.FixedUsername != null)
		{
			return devKeyDef.FixedUsername;
		}
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		return (registryKey?.GetValue($"uname_{slot}") as string) ?? $"DEV-{slot}";
	}

	public static void SetUsername(int slot, string username)
	{
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		registryKey.SetValue($"uname_{slot}", username.Trim());
	}

	public static bool HasUsername(int slot)
	{
		if (_keys.FirstOrDefault((DevKeyDef k) => k.Slot == slot)?.FixedUsername != null)
		{
			return true;
		}
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\HRMMonitor\\v2\\DevKeys");
		return !string.IsNullOrEmpty(registryKey?.GetValue($"uname_{slot}") as string);
	}

	public static bool NeedsUsername(int slot)
	{
		return _keys.FirstOrDefault((DevKeyDef k) => k.Slot == slot)?.FixedUsername == null;
	}

	public static void WriteReferenceFile()
	{
		try
		{
			string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "HRM Monitor - Dev Keys.txt");
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine("╔══════════════════════════════════════════════════════════╗");
			stringBuilder.AppendLine("║         HRM MONITOR v2 — DEVELOPER KEYS REFERENCE        ║");
			stringBuilder.AppendLine("╚══════════════════════════════════════════════════════════╝");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("KEEP THIS FILE PRIVATE. Do not share with anyone.");
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(11, 1, stringBuilder2);
			handler.AppendLiteral("Generated: ");
			handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss");
			stringBuilder2.AppendLine(ref handler);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("┌─────────────────────────────────────────────────────────┐");
			stringBuilder.AppendLine("│  KEY  │ ENTER THIS IN THE LICENSE FIELD                 │");
			stringBuilder.AppendLine("├─────────────────────────────────────────────────────────┤");
			stringBuilder.AppendLine("│  1    │ mrdreadnaught          (CRIMSON-OWNER)           │");
			stringBuilder.AppendLine("│  2    │ abusivelatinakagami    (Kagami Proud Latina)     │");
			stringBuilder.AppendLine("│  3    │ devlegend              (LEGENDZ)                 │");
			stringBuilder.AppendLine("│  4    │ devxxtra               (HWID-locked + custom)    │");
			stringBuilder.AppendLine("│  5    │ devxenoma              (HWID-locked + custom)    │");
			stringBuilder.AppendLine("│  6    │ devlightsout           (HWID-locked + custom)    │");
			stringBuilder.AppendLine("│  7    │ Milky                  (Milky)                   │");
			stringBuilder.AppendLine("│  8    │ devconvict             (HWID-locked + custom)    │");
			stringBuilder.AppendLine("│  9    │ milk                   (milk)                    │");
			stringBuilder.AppendLine("└─────────────────────────────────────────────────────────┘");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("ACTIVATION STEPS");
			stringBuilder.AppendLine("────────────────");
			stringBuilder.AppendLine("1. Open HRM Monitor → Settings tab → License section.");
			stringBuilder.AppendLine("2. Type your key exactly as shown above.");
			stringBuilder.AppendLine("3. Click [Activate] — a password prompt will appear.");
			stringBuilder.AppendLine("4. Set your password (ONE TIME ONLY — cannot be changed later).");
			stringBuilder.AppendLine("5. Keys 4-6: your machine will be permanently HWID-locked.");
			stringBuilder.AppendLine("6. Keys 4-6: you will also be prompted to set a display name.");
			stringBuilder.AppendLine("7. Key 7 (Milky): fixed name, password-protected, not HWID-locked.");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("FEATURES");
			stringBuilder.AppendLine("────────");
			stringBuilder.AppendLine("• Unlimited daily usage (no 6-hour limit).");
			stringBuilder.AppendLine("• 'DEVELOPER • [your name]' badge shown in the VRC overlay.");
			stringBuilder.AppendLine("• Dev name appended to VRChat chatbox messages.");
			stringBuilder.AppendLine("• All premium/UI customization features unlocked.");
			stringBuilder.AppendLine("• Right-click the overlay to toggle always-on-top.");
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("NOTES");
			stringBuilder.AppendLine("─────");
			stringBuilder.AppendLine("• Keys 1-3: work on any machine, password-protected only.");
			stringBuilder.AppendLine("• Keys 4-6: HWID-locked to the first machine they are activated on.");
			stringBuilder.AppendLine("• Passwords are PBKDF2-SHA256 hashed — they cannot be recovered.");
			stringBuilder.AppendLine("  If you forget your password, contact CRIMSON to reset it.");
			stringBuilder.AppendLine("• HWID lock is based on Windows MachineGuid + machine name.");
			stringBuilder.AppendLine("  Reinstalling Windows or changing PC will break keys 4-6.");
			File.WriteAllText(path, stringBuilder.ToString(), Encoding.UTF8);
		}
		catch
		{
		}
	}

	private static DevKeyDef? FindDef(string input)
	{
		string inputHash = PepperHash(input);
		return _keys.FirstOrDefault((DevKeyDef k) => k.Hash == inputHash);
	}

	private static string PepperHash(string value)
	{
		return Convert.ToHexString(SHA256.HashData(_pepper.Concat(Encoding.UTF8.GetBytes(value)).ToArray())).ToLowerInvariant();
	}

	private static string HashPassword(string password)
	{
		byte[] bytes = RandomNumberGenerator.GetBytes(16);
		byte[] inArray = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), bytes, 100000, HashAlgorithmName.SHA256, 32);
		return Convert.ToBase64String(bytes) + ":" + Convert.ToBase64String(inArray);
	}

	private static bool VerifyPassword(string password, string stored)
	{
		try
		{
			string[] array = stored.Split(':');
			byte[] salt = Convert.FromBase64String(array[0]);
			byte[] array2 = Convert.FromBase64String(array[1]);
			return CryptographicOperations.FixedTimeEquals(right: Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 100000, HashAlgorithmName.SHA256, 32), left: array2);
		}
		catch
		{
			return false;
		}
	}

	private static string GetHwid()
	{
		string text = (Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography")?.GetValue("MachineGuid") as string) ?? "unknown";
		string s = "HWID:" + text + ":" + Environment.MachineName;
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant().Substring(0, 32);
	}
}
