using System;
using System.ComponentModel;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace TransLinguaWindows;

public partial class SettingsWindow : Window
{
	private AppSettings _current;

	private readonly Func<ShortcutBinding, ShortcutBinding, string?> _activateShortcuts;

	private readonly Action<AppSettings> _persistSettings;

	private readonly Func<AppSettings> _reloadSettings;

	private readonly Action? _suspendShortcuts;

	private readonly Func<AppSettings, string?>? _activateAll;

	private ShortcutBinding _readShortcut;

	private ShortcutBinding _writeShortcut;

	private Button? _captureButton;

	private bool _loading = true;

	private bool _connectionDirty;

	private CancellationTokenSource? _connectionTest;

	public AppSettings? SavedSettings { get; private set; }

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

	public SettingsWindow(AppSettings settings, Func<ShortcutBinding, ShortcutBinding, string?> activateShortcuts, Action<AppSettings>? persistSettings = null, Func<AppSettings>? reloadSettings = null, Action? suspendShortcuts = null, Func<AppSettings, string?>? activateAll = null)
	{
		InitializeComponent();
		_current = settings.Clone();
		_current.Normalize();
		settings = _current;
		_activateShortcuts = activateShortcuts;
		_persistSettings = persistSettings ?? new Action<AppSettings>(SettingsStore.Save);
		_reloadSettings = reloadSettings ?? new Func<AppSettings>(SettingsStore.Load);
		_suspendShortcuts = suspendShortcuts;
		_activateAll = activateAll;
		_readShortcut = settings.ReadShortcut.Clone();
		_writeShortcut = settings.WriteShortcut.Clone();
		_loading = true;
		OpenAiKeyBox.Password = settings.OpenAiKey;
		SetCheckboxes(_readShortcut, ReadCtrl, ReadAlt, ReadShift, ReadWin);
		SetCheckboxes(_writeShortcut, WriteCtrl, WriteAlt, WriteShift, WriteWin);
		QuickReadTargetCombo.ItemsSource = (QuickWriteTargetCombo.ItemsSource = LanguageCatalog.All);
		QuickReadTargetCombo.SelectedValue = settings.ReadTarget;
		QuickWriteTargetCombo.SelectedValue = settings.WriteTarget;
		ToneSettingCombo.ItemsSource = new[]
		{
			new { Code = "natural", Name = "Tự nhiên" },
			new { Code = "polite", Name = "Lịch sự" },
			new { Code = "casual", Name = "Thân mật" }
		};
		ToneSettingCombo.SelectedValue = settings.Tone;
		SelectionButtonCheck.IsChecked = settings.SelectionButtonEnabled;
		DraftCheck.IsChecked = settings.DraftTranslateEnabled;
		FastReplaceCheck.IsChecked = settings.FastReplaceOutgoing;
		AutoCopyQuickCheck.IsChecked = settings.AutoCopyQuickResult;
		NumberCheck.IsChecked = settings.NumberCheckEnabled;
		ContextEnabledCheck.IsChecked = settings.ContextEnabled;
		ContextMessageLimitCombo.ItemsSource = new int[9] { 3, 5, 8, 10, 12, 15, 20, 30, 40 };
		ContextMessageLimitCombo.SelectedItem = settings.ContextMessageLimit;
		if (ContextMessageLimitCombo.SelectedItem == null)
		{
			ContextMessageLimitCombo.SelectedItem = 12;
		}
		BackgroundCheck.IsChecked = settings.BackgroundContextEnabled;
		TradeTermsCheck.IsChecked = settings.TradeTermsEnabled;
		GlossaryBox.Text = settings.GlossaryText;
		_loading = false;
		UpdateExperienceFields();
		RefreshCredentialState();
		RefreshShortcutPreview();
		SelectTab(settings.IsConfigured);
	}

	private static void SetCheckboxes(ShortcutBinding binding, CheckBox ctrl, CheckBox alt, CheckBox shift, CheckBox win)
	{
		ctrl.IsChecked = binding.Ctrl;
		alt.IsChecked = binding.Alt;
		shift.IsChecked = binding.Shift;
		win.IsChecked = binding.Win;
	}

	private void Window_SourceInitialized(object? sender, EventArgs e)
	{
		int value = 1;
		DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref value, 4);
	}

	private void Window_Loaded(object sender, RoutedEventArgs e)
	{
		ChatWindows.FitWindow(this, 510.0, 570.0);
	}

	private void ShortcutTab_Click(object sender, RoutedEventArgs e)
	{
		SelectTab(shortcuts: true);
	}

	private void ConnectionTab_Click(object sender, RoutedEventArgs e)
	{
		SelectTab(shortcuts: false);
	}

	private void SelectTab(bool shortcuts)
	{
		ShortcutPanel.Visibility = ((!shortcuts) ? Visibility.Collapsed : Visibility.Visible);
		ConnectionPanel.Visibility = (shortcuts ? Visibility.Collapsed : Visibility.Visible);
		ShortcutTabButton.Background = (shortcuts ? FindBrush("AccentBrush") : FindBrush("CardBrush"));
		ConnectionTabButton.Background = (shortcuts ? FindBrush("CardBrush") : FindBrush("AccentBrush"));
		ShortcutTabButton.Foreground = (shortcuts ? FindBrush("DarkInkBrush") : FindBrush("InkBrush"));
		ConnectionTabButton.Foreground = (shortcuts ? FindBrush("InkBrush") : FindBrush("DarkInkBrush"));
		DefaultsButton.Visibility = ((!shortcuts) ? Visibility.Hidden : Visibility.Visible);
		ErrorText.Text = "";
	}

	private Brush FindBrush(string key)
	{
		return (Brush)FindResource(key);
	}

	private void Credential_Changed(object sender, RoutedEventArgs e)
	{
		if (!_loading && ConnectionStatusText != null)
		{
			_connectionDirty = true;
			ConnectionStatusText.Text = "Có thay đổi chưa lưu. Bấm Lưu kết nối AI.";
		}
	}

	private void RefreshCredentialState()
	{
		bool flag = !string.IsNullOrWhiteSpace(_current.OpenAiKey);
		SavedKeyText.Text = (flag ? "API key đã lưu trên máy. MSTrans tự dùng lại mỗi lần mở." : ((!string.IsNullOrWhiteSpace(_current.ProtectedOpenAiKey)) ? "Windows không mở được key đã lưu. Hãy nhập lại trên tài khoản Windows này." : "Chưa có API key. Nhập một lần rồi bấm Lưu kết nối AI."));
		RemoveKeyButton.IsEnabled = !string.IsNullOrEmpty(_current.ProtectedOpenAiKey);
	}

	private void Experience_Changed(object sender, RoutedEventArgs e)
	{
		if (!_loading)
		{
			UpdateExperienceFields();
		}
	}

	private void UpdateExperienceFields()
	{
		if (ContextMessageLimitCombo != null && BackgroundCheck != null)
		{
			bool context = ContextEnabledCheck.IsChecked == true;
			ContextMessageLimitCombo.IsEnabled = context;
			BackgroundCheck.IsEnabled = context;
		}
	}

	private void ShortcutModifierChanged(object sender, RoutedEventArgs e)
	{
		if (!_loading && ReadCtrl != null && WriteCtrl != null)
		{
			ReadModifiers(_readShortcut, ReadCtrl, ReadAlt, ReadShift, ReadWin);
			ReadModifiers(_writeShortcut, WriteCtrl, WriteAlt, WriteShift, WriteWin);
			RefreshShortcutPreview();
			ErrorText.Text = "";
		}
	}

	private static void ReadModifiers(ShortcutBinding binding, CheckBox ctrl, CheckBox alt, CheckBox shift, CheckBox win)
	{
		binding.Ctrl = ctrl.IsChecked == true;
		binding.Alt = alt.IsChecked == true;
		binding.Shift = shift.IsChecked == true;
		binding.Win = win.IsChecked == true;
	}

	private void RefreshShortcutPreview()
	{
		ReadShortcutPreview.Text = _readShortcut.Display;
		WriteShortcutPreview.Text = _writeShortcut.Display;
		if (_captureButton != ReadKeyButton)
		{
			ReadKeyButton.Content = (Enum.TryParse<Key>(_readShortcut.MainKey, out var result) ? ShortcutBinding.KeyLabel(result) : "Chọn phím");
		}
		if (_captureButton != WriteKeyButton)
		{
			WriteKeyButton.Content = (Enum.TryParse<Key>(_writeShortcut.MainKey, out var result2) ? ShortcutBinding.KeyLabel(result2) : "Chọn phím");
		}
	}

	private void ReadKeyButton_Click(object sender, RoutedEventArgs e)
	{
		BeginCapture(ReadKeyButton);
	}

	private void WriteKeyButton_Click(object sender, RoutedEventArgs e)
	{
		BeginCapture(WriteKeyButton);
	}

	private void BeginCapture(Button button)
	{
		_captureButton = button;
		RefreshShortcutPreview();
		button.Content = "Nhấn phím…";
		button.Focus();
		ErrorText.Text = "";
	}

	private void KeyButton_PreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (_captureButton != sender)
		{
			return;
		}
		Key key = ((e.Key == Key.System) ? e.SystemKey : e.Key);
		e.Handled = true;
		switch (key)
		{
		case Key.Escape:
			_captureButton = null;
			RefreshShortcutPreview();
			return;
		case Key.LWin:
		case Key.RWin:
		case Key.LeftShift:
		case Key.RightShift:
		case Key.LeftCtrl:
		case Key.RightCtrl:
		case Key.LeftAlt:
		case Key.RightAlt:
			return;
		}
		if (!ShortcutBinding.IsAllowedKey(key))
		{
			ErrorText.Text = "Phím này không phù hợp. Hãy chọn chữ, số, F1–F11 hoặc dấu.";
			return;
		}
		if (sender == ReadKeyButton)
		{
			_readShortcut.MainKey = key.ToString();
		}
		else
		{
			_writeShortcut.MainKey = key.ToString();
		}
		_captureButton = null;
		RefreshShortcutPreview();
		ErrorText.Text = "";
	}

	private void KeyButton_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
	{
		if (_captureButton == sender)
		{
			_captureButton = null;
			RefreshShortcutPreview();
		}
	}

	private void Defaults_Click(object sender, RoutedEventArgs e)
	{
		UseShortcuts(ShortcutBinding.ReadDefault(), ShortcutBinding.WriteDefault());
	}

	private void FunctionKeys_Click(object sender, RoutedEventArgs e)
	{
		UseShortcuts(new ShortcutBinding
		{
			Ctrl = false,
			Alt = false,
			MainKey = "F1"
		}, new ShortcutBinding
		{
			Ctrl = false,
			Alt = false,
			MainKey = "F2"
		});
	}

	private void UseShortcuts(ShortcutBinding read, ShortcutBinding write)
	{
		_readShortcut = read;
		_writeShortcut = write;
		_loading = true;
		SetCheckboxes(_readShortcut, ReadCtrl, ReadAlt, ReadShift, ReadWin);
		SetCheckboxes(_writeShortcut, WriteCtrl, WriteAlt, WriteShift, WriteWin);
		_loading = false;
		_captureButton = null;
		RefreshShortcutPreview();
		ErrorText.Text = "";
	}

	private void Save_Click(object sender, RoutedEventArgs e)
	{
		ErrorText.Text = "";
		if (_connectionDirty && !SaveConnection(requireKey: false))
		{
			return;
		}
		if (!_readShortcut.TryGetNative(out uint modifiers, out uint virtualKey, out string error))
		{
			SelectTab(shortcuts: true);
			ErrorText.Text = "Đọc tin: " + error;
			return;
		}
		if (!_writeShortcut.TryGetNative(out uint modifiers2, out uint virtualKey2, out string error2))
		{
			SelectTab(shortcuts: true);
			ErrorText.Text = "Soạn tin: " + error2;
			return;
		}
		if (modifiers == modifiers2 && virtualKey == virtualKey2)
		{
			SelectTab(shortcuts: true);
			ErrorText.Text = "Phím Đọc tin và Soạn tin cần khác nhau.";
			return;
		}
		AppSettings appSettings = _current.Clone();
		try
		{
			appSettings.ReadShortcut = _readShortcut.Clone();
			appSettings.WriteShortcut = _writeShortcut.Clone();
			appSettings.ReadTarget = (QuickReadTargetCombo.SelectedItem as Language)?.Code ?? "vi";
			appSettings.WriteTarget = (QuickWriteTargetCombo.SelectedItem as Language)?.Code ?? "en";
			appSettings.Tone = (ToneSettingCombo.SelectedValue as string) ?? "natural";
			appSettings.SelectionButtonEnabled = SelectionButtonCheck.IsChecked == true;
			appSettings.DraftTranslateEnabled = DraftCheck.IsChecked == true;
			appSettings.FastReplaceOutgoing = FastReplaceCheck.IsChecked == true;
			appSettings.AutoCopyQuickResult = AutoCopyQuickCheck.IsChecked == true;
			appSettings.NumberCheckEnabled = NumberCheck.IsChecked == true;
			appSettings.ContextEnabled = ContextEnabledCheck.IsChecked == true;
			appSettings.ContextMessageLimit = ((ContextMessageLimitCombo.SelectedItem is int num) ? num : 12);
			appSettings.BackgroundContextEnabled = BackgroundCheck.IsChecked == true;
			appSettings.TradeTermsEnabled = TradeTermsCheck.IsChecked == true;
			appSettings.GlossaryText = GlossaryBox.Text.Trim();
			appSettings.Normalize();
			string text = ((_activateAll != null) ? _activateAll(appSettings) : _activateShortcuts(appSettings.ReadShortcut, appSettings.WriteShortcut));
			if (text != null)
			{
				_suspendShortcuts?.Invoke();
				SelectTab(shortcuts: true);
				ErrorText.Text = text + (_current.IsConfigured ? " Kết nối AI đã lưu vẫn được giữ." : "");
				return;
			}
			try
			{
				_persistSettings(appSettings);
			}
			catch
			{
				_suspendShortcuts?.Invoke();
				throw;
			}
			SavedSettings = appSettings;
			base.DialogResult = true;
		}
		catch
		{
			ErrorText.Text = "Không lưu được cài đặt. Kiểm tra quyền ghi trên máy.";
		}
	}

	public bool SaveConnection(bool requireKey = true)
	{
		ErrorText.Text = "";
		AppSettings appSettings = _current.Clone();
		if (requireKey && string.IsNullOrWhiteSpace(OpenAiKeyBox.Password) && string.IsNullOrWhiteSpace(appSettings.OpenAiKey))
		{
			SelectTab(shortcuts: false);
			ErrorText.Text = "Nhập API key trước khi lưu kết nối.";
			return false;
		}
		try
		{
			string text = OpenAiKeyBox.Password.Trim();
			if (text.Length > 0 && text != appSettings.OpenAiKey)
			{
				appSettings.ProtectedOpenAiKey = TransLinguaWindows.SecretProtector.Protect(text);
			}
			_persistSettings(appSettings);
			AppSettings appSettings2 = _reloadSettings();
			if (appSettings2.ProtectedOpenAiKey != appSettings.ProtectedOpenAiKey || appSettings2.OpenAiKey != appSettings.OpenAiKey)
			{
				throw new InvalidOperationException("Không xác minh được key đã lưu.");
			}
			_current = appSettings;
			SavedSettings = appSettings;
			_connectionDirty = false;
			RefreshCredentialState();
			ConnectionStatusText.Text = "Đã lưu và khôi phục lại thành công. Lần sau mở app sẽ tự dùng key này.";
			return true;
		}
		catch
		{
			ErrorText.Text = "Không lưu được kết nối. Kiểm tra quyền ghi vào thư mục MSTrans của tài khoản Windows.";
			return false;
		}
	}

	private void SaveConnection_Click(object sender, RoutedEventArgs e)
	{
		SaveConnection();
	}

	private void RemoveKey_Click(object sender, RoutedEventArgs e)
	{
		try
		{
			AppSettings appSettings = _current.Clone();
			appSettings.ProtectedOpenAiKey = "";
			_persistSettings(appSettings);
			_current = appSettings;
			SavedSettings = appSettings;
			_loading = true;
			OpenAiKeyBox.Clear();
			_loading = false;
			_connectionDirty = false;
			RefreshCredentialState();
			ConnectionStatusText.Text = "Đã xóa API key theo yêu cầu.";
		}
		catch
		{
			ErrorText.Text = "Không xóa được key đã lưu.";
		}
	}

	private async void TestConnection_Click(object sender, RoutedEventArgs e)
	{
		if (_connectionTest != null || !SaveConnection())
		{
			return;
		}
		_connectionTest = new CancellationTokenSource();
		TestConnectionButton.IsEnabled = false;
		ConnectionSaveButton.IsEnabled = false;
		SaveAllSettingsButton.IsEnabled = false;
		ConnectionPanel.IsEnabled = false;
		ConnectionStatusText.Text = "Đang kiểm tra kết nối bằng một câu mẫu ngắn…";
		try
		{
			await AssistantClient.SendAsync(_current, new AssistantRequest("translate", "Hello.", "en", "vi", "auto", "natural"), _connectionTest.Token);
			ConnectionStatusText.Text = "Kết nối thành công. Key đã lưu và dịch vụ trả lời bình thường.";
		}
		catch (OperationCanceledException)
		{
			ConnectionStatusText.Text = "Đã dừng kiểm tra hoặc kết nối hết thời gian chờ.";
		}
		catch (Exception ex2)
		{
			ErrorText.Text = ((ex2 is HttpRequestException) ? "Không kết nối được. Kiểm tra Internet rồi thử lại." : ex2.Message);
			ConnectionStatusText.Text = "Key vẫn được lưu trên máy.";
		}
		finally
		{
			_connectionTest.Dispose();
			_connectionTest = null;
			TestConnectionButton.IsEnabled = true;
			ConnectionSaveButton.IsEnabled = true;
			SaveAllSettingsButton.IsEnabled = true;
			ConnectionPanel.IsEnabled = true;
		}
	}

	private void Window_Closing(object? sender, CancelEventArgs e)
	{
		_connectionTest?.Cancel();
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		base.DialogResult = false;
	}
}
