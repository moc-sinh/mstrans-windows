using System;
using System.Reflection;

namespace TransLinguaWindows;

public static class AppIdentity
{
	public const string ProductName = "MSTrans";

	public static Version Version => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 8, 1, 0);

	public static string DisplayVersion => $"{Version.Major}.{Version.Minor}.{Math.Max(0, Version.Build)}";

	public static string UserAgent => "MSTrans/" + DisplayVersion;
}
