namespace HRMMonitor.Views;

internal static class StringExt
{
	public static string Truncate(this string s, int max)
	{
		if (s.Length > max)
		{
			return s.Substring(0, max) + "…";
		}
		return s;
	}
}
