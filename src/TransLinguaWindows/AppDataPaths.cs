using System;
using System.IO;

namespace TransLinguaWindows;

public static class AppDataPaths
{
	private const string TestModeVariable = "MSTRANS_TEST_MODE";

	private const string TestDirectoryVariable = "MSTRANS_TEST_DATA_DIR";

	public static bool IsTestMode => string.Equals(Environment.GetEnvironmentVariable("MSTRANS_TEST_MODE"), "1", StringComparison.Ordinal);

	public static string RootDirectory
	{
		get
		{
			if (IsTestMode)
			{
				string environmentVariable = Environment.GetEnvironmentVariable("MSTRANS_TEST_DATA_DIR");
				if (!string.IsNullOrWhiteSpace(environmentVariable))
				{
					try
					{
						string fullPath = Path.GetFullPath(environmentVariable.Trim());
						string text = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
						string value = text + Path.DirectorySeparatorChar;
						if (string.Equals(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), text, StringComparison.OrdinalIgnoreCase) || fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase))
						{
							return fullPath;
						}
					}
					catch
					{
					}
				}
				return Path.Combine(Path.GetTempPath(), "MSTrans-Test-Fallback", Environment.ProcessId.ToString());
			}
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MSTrans");
		}
	}

	public static string LogsDirectory => Path.Combine(RootDirectory, "Logs");

	public static string MigrationBackupDirectory => Path.Combine(RootDirectory, "MigrationBackups");

	public static string? LegacySettingsPath
	{
		get
		{
			if (!IsTestMode)
			{
				return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TransLingua", "Windows", "settings.json");
			}
			return null;
		}
	}
}
