using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TransLinguaWindows;

public sealed class SettingsRepository
{
	private const int MaxSettingsBytes = 1000000;

	private const int MaxMigrationBackups = 5;

	private readonly string _directory;

	private readonly string _path;

	private readonly string? _legacyPath;

	private bool _writeBlockedForFutureSchema;

	public string? LoadNotice { get; private set; }

	public SettingsRepository(string directory, string? legacyPath = null)
	{
		_directory = directory;
		_path = Path.Combine(directory, "settings.json");
		_legacyPath = legacyPath;
	}

	private AppSettings LoadSettings()
	{
		LoadNotice = null;
		_writeBlockedForFutureSchema = false;
		string[] array = new string[3]
		{
			_path,
			_path + ".bak",
			_legacyPath
		};
		foreach (string text in array)
		{
			string text2 = ((text == _path) ? "primary" : ((text == _path + ".bak") ? "backup" : "legacy"));
			try
			{
				if (text == null || !File.Exists(text))
				{
					continue;
				}
				FileInfo fileInfo = new FileInfo(text);
				if (fileInfo.Length <= 0 || fileInfo.Length > 1000000)
				{
					DiagnosticLog.Warn("settings.load.skipped", "source=" + text2 + " reason=size");
					continue;
				}
				byte[] array2 = File.ReadAllBytes(text);
				AppSettings appSettings = JsonSerializer.Deserialize<AppSettings>(array2);
				if (appSettings == null)
				{
					continue;
				}
				if (appSettings.SchemaVersion > 4)
				{
					appSettings.Normalize();
					_writeBlockedForFutureSchema = true;
					LoadNotice = "Cấu hình này được tạo bởi phiên bản MSTrans mới hơn. App vẫn có thể dùng các mục đọc được nhưng sẽ không ghi đè cài đặt.";
					DiagnosticLog.Warn("settings.future_schema", $"source={text2} schema={appSettings.SchemaVersion}");
					return appSettings;
				}
				int num = Math.Max(0, appSettings.SchemaVersion);
				bool num2 = Migrate(appSettings);
				appSettings.Normalize();
				if (num2)
				{
					TryCreateMigrationBackup(array2, num, text2);
					AppendNotice($"Đã nâng cấu hình lên schema {4}; API key mã hóa được giữ nguyên.");
					DiagnosticLog.Info("settings.migrated", $"source={text2} from={num} to={4}");
				}
				if (text != _path)
				{
					AppendNotice((text == _legacyPath) ? "Đã khôi phục cấu hình và API key từ bản TransLingua cũ." : "Đã khôi phục cài đặt từ bản sao dự phòng.");
					DiagnosticLog.Warn("settings.recovered", "source=" + text2);
				}
				if (num2 || text != _path)
				{
					try
					{
						Save(appSettings);
						if (text != _path)
						{
							Save(appSettings);
						}
					}
					catch (Exception error)
					{
						DiagnosticLog.Error("settings.recovery_save.failed", error, "source=" + text2);
						AppendNotice("Không thể ghi bản cấu hình đã nâng cấp; bản đọc được hiện tại vẫn được dùng trong phiên này.");
					}
				}
				return appSettings;
			}
			catch (Exception error2)
			{
				DiagnosticLog.Error("settings.load.failed", error2, "source=" + text2);
				AppendNotice("Không đọc được một bản cài đặt trước đó; MSTrans đã thử bản dự phòng tiếp theo.");
			}
		}
		return new AppSettings();
	}

	private static bool Migrate(AppSettings settings)
	{
		if (settings.SchemaVersion >= 4)
		{
			return false;
		}
		if (settings.SchemaVersion <= 0 && string.IsNullOrWhiteSpace(settings.ReadSourceLanguage))
		{
			settings.ReadSourceLanguage = (string.IsNullOrWhiteSpace(settings.SourceLanguage) ? "auto" : settings.SourceLanguage);
		}
		settings.SchemaVersion = 4;
		return true;
	}

	private void TryCreateMigrationBackup(byte[] raw, int fromVersion, string source)
	{
		try
		{
			string text = Path.Combine(_directory, "MigrationBackups");
			Directory.CreateDirectory(text);
			string value = DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff");
			bool flag;
			switch (source)
			{
			case "primary":
			case "backup":
			case "legacy":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			string value2 = (flag ? source : "unknown");
			File.WriteAllBytes(Path.Combine(text, $"settings-v{fromVersion}-{value2}-{value}.json"), raw);
			foreach (FileInfo item in (from x in new DirectoryInfo(text).GetFiles("settings-v*.json")
				orderby x.LastWriteTimeUtc descending
				select x).Skip(5))
			{
				try
				{
					item.Delete();
				}
				catch
				{
				}
			}
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("settings.migration_backup.failed", error, $"from={fromVersion} source={source}");
		}
	}

	private void AppendNotice(string notice)
	{
		LoadNotice = (string.IsNullOrWhiteSpace(LoadNotice) ? notice : (LoadNotice + " " + notice));
	}

	public AppSettings Load()
	{
		return LoadSettings();
	}

	private int? TryReadPrimarySchema()
	{
		try
		{
			if (!File.Exists(_path))
			{
				return null;
			}
			FileInfo fileInfo = new FileInfo(_path);
			if (fileInfo.Length <= 0 || fileInfo.Length > 1000000)
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(_path));
			if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			JsonElement value;
			int value2;
			return (jsonDocument.RootElement.TryGetProperty("SchemaVersion", out value) && value.TryGetInt32(out value2)) ? value2 : 0;
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException || ex is JsonException) ? 1 : 0) != 0)
		{
			return null;
		}
	}

	public void Save(AppSettings settings)
	{
		int? num = TryReadPrimarySchema();
		if (!_writeBlockedForFutureSchema && settings.SchemaVersion <= 4 && (!num.HasValue || num.GetValueOrDefault() <= 4))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_path));
			AppSettings appSettings = settings.Clone();
			appSettings.Normalize();
			appSettings.SchemaVersion = 4;
			string text = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
			try
			{
				byte[] array = JsonSerializer.SerializeToUtf8Bytes(appSettings, new JsonSerializerOptions
				{
					WriteIndented = true
				});
				using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
				{
					fileStream.Write(array);
					fileStream.Flush(flushToDisk: true);
				}
				AppSettings appSettings2 = JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(text)) ?? throw new IOException("Không đọc lại được cài đặt vừa lưu.");
				if (appSettings2.SchemaVersion != 4 || appSettings2.ProtectedOpenAiKey != appSettings.ProtectedOpenAiKey || appSettings2.ProtectedGatewayToken != appSettings.ProtectedGatewayToken)
				{
					throw new IOException("Không xác minh được cài đặt/credential vừa lưu.");
				}
				if (File.Exists(_path))
				{
					File.Replace(text, _path, _path + ".bak", ignoreMetadataErrors: true);
				}
				else
				{
					File.Move(text, _path);
				}
				if (File.Exists(_path + ".bak"))
				{
					AppSettings appSettings3 = null;
					try
					{
						appSettings3 = JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(_path + ".bak"));
					}
					catch (JsonException)
					{
					}
					if (appSettings3 != null && ((string.IsNullOrEmpty(appSettings.ProtectedOpenAiKey) && !string.IsNullOrEmpty(appSettings3.ProtectedOpenAiKey)) || (string.IsNullOrEmpty(appSettings.ProtectedGatewayToken) && !string.IsNullOrEmpty(appSettings3.ProtectedGatewayToken))))
					{
						File.Copy(_path, _path + ".bak", overwrite: true);
					}
				}
				return;
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("settings.save.failed", error);
				throw;
			}
			finally
			{
				try
				{
					if (File.Exists(text))
					{
						File.Delete(text);
					}
				}
				catch (Exception error2)
				{
					DiagnosticLog.Error("settings.temp_cleanup.failed", error2);
				}
			}
		}
		_writeBlockedForFutureSchema = true;
		throw new InvalidOperationException("Cài đặt thuộc phiên bản MSTrans mới hơn; bản hiện tại không ghi đè để tránh mất dữ liệu.");
	}
}
