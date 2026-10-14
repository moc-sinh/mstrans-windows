namespace TransLinguaWindows;

public static class SettingsStore
{
	private static readonly SettingsRepository Repository = new SettingsRepository(DirectoryPath, AppDataPaths.LegacySettingsPath);

	public static string DirectoryPath => AppDataPaths.RootDirectory;

	public static string? LoadNotice => Repository.LoadNotice;

	public static AppSettings Load()
	{
		return Repository.Load();
	}

	public static void Save(AppSettings settings)
	{
		Repository.Save(settings);
	}
}
