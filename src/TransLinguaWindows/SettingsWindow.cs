using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace TransLinguaWindows;

public partial class SettingsWindow : Window
{
	private AppSettings _current;

	private readonly Func<ShortcutBinding, ShortcutBinding, ShortcutBinding, bool, string?> _activateShortcuts;

	private readonly Action<AppSettings> _persistSettings;

	private readonly Func<AppSettings> _reloadSettings;

	private readonly Action? _suspendShortcuts;

	private readonly Func<AppSettings, string?>? _activateAll;

	private ShortcutBinding _readShortcut;

	private ShortcutBinding _writeShortcut;

	private ShortcutBinding _smartShortcut;

	private ShortcutBinding _conversationShortcut;

	private Button? _captureButton;

	private bool _loading = true;

	private bool _connectionDirty;

	private CancellationTokenSource? _connectionTest;

	private readonly List<(CheckBox Box, OptimizationOptions.Option Option)> _optionBoxes = new List<(CheckBox, OptimizationOptions.Option)>();

	private TextBlock? _costSummary;

	public AppSettings? SavedSettings { get; private set; }

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

	public SettingsWindow(AppSettings settings, Func<ShortcutBinding, ShortcutBinding, ShortcutBinding, bool, string?> activateShortcuts, Action<AppSettings>? persistSettings = null, Func<AppSettings>? reloadSettings = null, Action? suspendShortcuts = null, Func<AppSettings, string?>? activateAll = null)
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
		_smartShortcut = settings.SmartShortcut.Clone();
		_conversationShortcut = settings.ConversationShortcut.Clone();
		_loading = true;
		DirectRadio.IsChecked = settings.ConnectionMode != "gateway";
		GatewayRadio.IsChecked = settings.ConnectionMode == "gateway";
		GatewayUrlBox.Text = settings.GatewayUrl;
		OpenAiKeyBox.Password = settings.OpenAiKey;
		GatewayTokenBox.Password = settings.GatewayToken;
		SetCheckboxes(_readShortcut, ReadCtrl, ReadAlt, ReadShift, ReadWin);
		SetCheckboxes(_writeShortcut, WriteCtrl, WriteAlt, WriteShift, WriteWin);
		SetCheckboxes(_smartShortcut, SmartCtrl, SmartAlt, SmartShift, SmartWin);
		SetCheckboxes(_conversationShortcut, ConversationCtrl, ConversationAlt, ConversationShift, ConversationWin);
		ConversationEnabledCheck.IsChecked = settings.ConversationTranslateEnabled;
		SmartTranslateCheck.IsChecked = settings.SmartTranslateEnabled;
		FastReplaceCheck.IsChecked = settings.FastReplaceOutgoing;
		AutoTranslateCheck.IsChecked = settings.AutoTranslateOnCapture;
		QuickTranslateCheck.IsChecked = settings.QuickTranslateEnabled;
		SelectionButtonCheck.IsChecked = settings.SelectionButtonEnabled;
		AutoCopyQuickCheck.IsChecked = settings.AutoCopyQuickResult;
		QuickReadTargetCombo.ItemsSource = (QuickWriteTargetCombo.ItemsSource = LanguageCatalog.All);
		QuickReadTargetCombo.SelectedValue = settings.ReadTarget;
		QuickWriteTargetCombo.SelectedValue = settings.WriteTarget;
		CompactModeCheck.IsChecked = settings.CompactMode;
		ContextEnabledCheck.IsChecked = settings.ContextEnabled;
		ContextMessageLimitCombo.ItemsSource = new int[11]
		{
			0, 3, 5, 8, 10, 12, 15, 20, 30, 40,
			60
		};
		ContextMessageLimitCombo.SelectedItem = settings.ContextMessageLimit;
		if (ContextMessageLimitCombo.SelectedItem == null)
		{
			ContextMessageLimitCombo.SelectedItem = 12;
		}
		GlossaryBox.Text = settings.GlossaryText;
		AddOptimizationSection(settings);
		ClipboardCaptureRadio.IsChecked = settings.CaptureMode == "clipboard";
		SelectionCaptureRadio.IsChecked = settings.CaptureMode != "clipboard";
		_loading = false;
		UpdateSmartFields();
		UpdateExperienceFields();
		RefreshCredentialState();
		RefreshShortcutPreview();
		UpdateConnectionFields();
		SelectTab(settings.IsConfigured);
	}

	private void AddOptimizationSection(AppSettings settings)
	{
		try
		{
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new TextBlock
			{
				Text = "Tối ưu & chi phí",
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold,
				Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
			});
			_costSummary = new TextBlock
			{
				TextWrapping = TextWrapping.Wrap,
				FontSize = 11.0,
				Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush"),
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			stackPanel.Children.Add(_costSummary);
			foreach (OptimizationOptions.Option option in OptimizationOptions.All)
			{
				StackPanel stackPanel2 = new StackPanel();
				stackPanel2.Children.Add(new TextBlock
				{
					Text = option.Label,
					TextWrapping = TextWrapping.Wrap
				});
				stackPanel2.Children.Add(new TextBlock
				{
					Text = option.Cost,
					FontSize = 11.0,
					Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush"),
					TextWrapping = TextWrapping.Wrap
				});
				CheckBox box = new CheckBox
				{
					IsChecked = option.Get(settings),
					Content = stackPanel2,
					Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
				};
				box.Click += delegate
				{
					if (option.Key == "contact" && box.IsChecked == true && !_current.ContactMemoryEnabled && MessageBox.Show("Bật nhớ dài hạn theo từng người?\n\nMSTrans sẽ lưu một ghi chú ngắn cho mỗi người chat (xưng hô, tên, thuật ngữ, vài thông tin đã nói rõ), tóm tắt từ chính các tin bạn đã dịch (thêm 1 yêu cầu nhỏ tới OpenAI sau ~6 lượt dịch). Ghi chú lưu trên máy này, mã hoá theo tài khoản Windows, tự xoá sau 90 ngày; không lưu số điện thoại, số tài khoản, OTP, mật khẩu.", "MSTrans · Nhớ theo người", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
					{
						box.IsChecked = false;
					}
					RefreshCostSummary();
				};
				stackPanel.Children.Add(box);
				_optionBoxes.Add((box, option));
			}
			ShortcutPanel.Children.Add(new Border
			{
				Background = (System.Windows.Media.Brush)FindResource("CardBrush"),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(17.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0),
				Child = stackPanel
			});
			RefreshCostSummary();
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("settings.optimization_section", error);
		}
	}

	private void RefreshCostSummary()
	{
		if (_costSummary == null)
		{
			return;
		}
		AppSettings appSettings = _current.Clone();
		foreach (var optionBox in _optionBoxes)
		{
			var (checkBox, _) = optionBox;
			optionBox.Option.Set(appSettings, checkBox.IsChecked == true);
		}
		_costSummary.Text = OptimizationOptions.CostSummary(appSettings);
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

	private void Connection_Checked(object sender, RoutedEventArgs e)
	{
		UpdateConnectionFields();
		Credential_Changed(sender, e);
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
		SavedGatewayTokenText.Text = (string.IsNullOrEmpty(_current.GatewayToken) ? "Chưa có mã Gateway." : "Mã Gateway đã lưu và được tự khôi phục.");
		RemoveKeyButton.IsEnabled = !string.IsNullOrEmpty(_current.ProtectedOpenAiKey);
	}

	private void UpdateConnectionFields()
	{
		if (DirectFields != null && GatewayFields != null)
		{
			DirectFields.IsEnabled = DirectRadio.IsChecked == true;
			GatewayFields.IsEnabled = GatewayRadio.IsChecked == true;
			DirectFields.Visibility = ((DirectRadio.IsChecked != true) ? Visibility.Collapsed : Visibility.Visible);
			GatewayFields.Visibility = ((GatewayRadio.IsChecked != true) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void SmartEnabledChanged(object sender, RoutedEventArgs e)
	{
		if (!_loading && SmartModifiersPanel != null && SmartKeyRow != null)
		{
			UpdateSmartFields();
			UpdateExperienceFields();
			ErrorText.Text = "";
		}
	}

	private void UpdateSmartFields()
	{
		if (SmartModifiersPanel != null && SmartKeyRow != null)
		{
			bool valueOrDefault = SmartTranslateCheck.IsChecked == true;
			SmartModifiersPanel.IsEnabled = valueOrDefault;
			SmartKeyRow.IsEnabled = valueOrDefault;
		}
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
		if (SelectionButtonCheck != null && ConversationKeyRow != null && ContextMessageLimitCombo != null)
		{
			bool valueOrDefault = QuickTranslateCheck.IsChecked == true;
			CheckBox selectionButtonCheck = SelectionButtonCheck;
			bool flag = (AutoCopyQuickCheck.IsEnabled = valueOrDefault);
			bool isEnabled = flag;
			selectionButtonCheck.IsEnabled = isEnabled;
			FastReplaceCheck.IsEnabled = valueOrDefault && SmartTranslateCheck.IsChecked == true;
			QuickReadTargetCombo.IsEnabled = valueOrDefault;
			QuickWriteTargetCombo.IsEnabled = valueOrDefault;
			CompactModeCheck.IsEnabled = valueOrDefault;
			Grid conversationKeyRow = ConversationKeyRow;
			flag = (ConversationModifiersPanel.IsEnabled = ConversationEnabledCheck.IsChecked == true);
			isEnabled = flag;
			conversationKeyRow.IsEnabled = isEnabled;
			ContextMessageLimitCombo.IsEnabled = ContextEnabledCheck.IsChecked == true;
		}
	}

	private void ShortcutModifierChanged(object sender, RoutedEventArgs e)
	{
		if (!_loading && ReadCtrl != null && WriteCtrl != null && SmartCtrl != null)
		{
			ReadModifiers(_readShortcut, ReadCtrl, ReadAlt, ReadShift, ReadWin);
			ReadModifiers(_writeShortcut, WriteCtrl, WriteAlt, WriteShift, WriteWin);
			ReadModifiers(_smartShortcut, SmartCtrl, SmartAlt, SmartShift, SmartWin);
			ReadModifiers(_conversationShortcut, ConversationCtrl, ConversationAlt, ConversationShift, ConversationWin);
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
		SmartShortcutPreview.Text = _smartShortcut.Display;
		ConversationShortcutPreview.Text = _conversationShortcut.Display;
		if (_captureButton != ConversationKeyButton)
		{
			ConversationKeyButton.Content = (Enum.TryParse<Key>(_conversationShortcut.MainKey, out var result) ? ShortcutBinding.KeyLabel(result) : "Chọn phím");
		}
		if (_captureButton != ReadKeyButton)
		{
			ReadKeyButton.Content = (Enum.TryParse<Key>(_readShortcut.MainKey, out var result2) ? ShortcutBinding.KeyLabel(result2) : "Chọn phím");
		}
		if (_captureButton != WriteKeyButton)
		{
			WriteKeyButton.Content = (Enum.TryParse<Key>(_writeShortcut.MainKey, out var result3) ? ShortcutBinding.KeyLabel(result3) : "Chọn phím");
		}
		if (_captureButton != SmartKeyButton)
		{
			SmartKeyButton.Content = (Enum.TryParse<Key>(_smartShortcut.MainKey, out var result4) ? ShortcutBinding.KeyLabel(result4) : "Chọn phím");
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

	private void SmartKeyButton_Click(object sender, RoutedEventArgs e)
	{
		BeginCapture(SmartKeyButton);
	}

	private void ConversationKeyButton_Click(object sender, RoutedEventArgs e)
	{
		BeginCapture(ConversationKeyButton);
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
		bool flag;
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
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return;
		}
		if (!ShortcutBinding.IsAllowedKey(key))
		{
			ErrorText.Text = "Phím này không phù hợp. Hãy chọn chữ, số, F1–F12 hoặc dấu.";
			return;
		}
		if (sender == ReadKeyButton)
		{
			_readShortcut.MainKey = key.ToString();
		}
		else if (sender == WriteKeyButton)
		{
			_writeShortcut.MainKey = key.ToString();
		}
		else if (sender == ConversationKeyButton)
		{
			_conversationShortcut.MainKey = key.ToString();
		}
		else
		{
			_smartShortcut.MainKey = key.ToString();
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
		_readShortcut = ShortcutBinding.ReadDefault();
		_writeShortcut = ShortcutBinding.WriteDefault();
		_smartShortcut = ShortcutBinding.SmartDefault();
		_conversationShortcut = ShortcutBinding.ConversationDefault();
		_loading = true;
		SetCheckboxes(_readShortcut, ReadCtrl, ReadAlt, ReadShift, ReadWin);
		SetCheckboxes(_writeShortcut, WriteCtrl, WriteAlt, WriteShift, WriteWin);
		SetCheckboxes(_smartShortcut, SmartCtrl, SmartAlt, SmartShift, SmartWin);
		SetCheckboxes(_conversationShortcut, ConversationCtrl, ConversationAlt, ConversationShift, ConversationWin);
		_loading = false;
		_captureButton = null;
		RefreshShortcutPreview();
		ErrorText.Text = "";
	}

	private void FunctionKeys_Click(object sender, RoutedEventArgs e)
	{
		_readShortcut = new ShortcutBinding
		{
			Ctrl = false,
			Alt = false,
			MainKey = "F1"
		};
		_writeShortcut = new ShortcutBinding
		{
			Ctrl = false,
			Alt = false,
			MainKey = "F2"
		};
		_smartShortcut = new ShortcutBinding
		{
			Ctrl = false,
			Alt = false,
			MainKey = "F3"
		};
		_conversationShortcut = new ShortcutBinding
		{
			Ctrl = false,
			Alt = false,
			MainKey = "F4"
		};
		_loading = true;
		SetCheckboxes(_readShortcut, ReadCtrl, ReadAlt, ReadShift, ReadWin);
		SetCheckboxes(_writeShortcut, WriteCtrl, WriteAlt, WriteShift, WriteWin);
		SetCheckboxes(_smartShortcut, SmartCtrl, SmartAlt, SmartShift, SmartWin);
		SetCheckboxes(_conversationShortcut, ConversationCtrl, ConversationAlt, ConversationShift, ConversationWin);
		CheckBox smartTranslateCheck = SmartTranslateCheck;
		bool? flag = (ConversationEnabledCheck.IsChecked = true);
		bool? isChecked = flag;
		smartTranslateCheck.IsChecked = isChecked;
		_loading = false;
		_captureButton = null;
		RefreshShortcutPreview();
		UpdateSmartFields();
		UpdateExperienceFields();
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
			ErrorText.Text = "Đọc tin đến: " + error;
			return;
		}
		if (!_writeShortcut.TryGetNative(out uint modifiers2, out uint virtualKey2, out string error2))
		{
			SelectTab(shortcuts: true);
			ErrorText.Text = "Soạn tin đi: " + error2;
			return;
		}
		bool valueOrDefault = SmartTranslateCheck.IsChecked == true;
		uint modifiers3 = 0u;
		uint virtualKey3 = 0u;
		if (valueOrDefault && !_smartShortcut.TryGetNative(out modifiers3, out virtualKey3, out string error3))
		{
			SelectTab(shortcuts: true);
			ErrorText.Text = "Smart Translate: " + error3;
			return;
		}
		if (modifiers == modifiers2 && virtualKey == virtualKey2)
		{
			SelectTab(shortcuts: true);
			ErrorText.Text = "Phím Đọc tin và Soạn tin cần khác nhau.";
			return;
		}
		if (valueOrDefault && ((modifiers3 == modifiers && virtualKey3 == virtualKey) || (modifiers3 == modifiers2 && virtualKey3 == virtualKey2)))
		{
			SelectTab(shortcuts: true);
			ErrorText.Text = "Smart Translate cần một tổ hợp phím riêng.";
			return;
		}
		AppSettings appSettings = _current.Clone();
		try
		{
			appSettings.ConversationShortcut = _conversationShortcut.Clone();
			appSettings.ConversationTranslateEnabled = ConversationEnabledCheck.IsChecked == true;
			if (appSettings.ConversationTranslateEnabled)
			{
				if (!_conversationShortcut.TryGetNative(out uint modifiers4, out uint virtualKey4, out string error4))
				{
					ErrorText.Text = "Dịch hội thoại: " + error4;
					return;
				}
				if ((modifiers4 == modifiers && virtualKey4 == virtualKey) || (modifiers4 == modifiers2 && virtualKey4 == virtualKey2) || (valueOrDefault && modifiers4 == modifiers3 && virtualKey4 == virtualKey3))
				{
					ErrorText.Text = "Dịch hội thoại cần phím riêng, khác Smart / Đọc / Soạn.";
					return;
				}
			}
			appSettings.ReadShortcut = _readShortcut.Clone();
			appSettings.WriteShortcut = _writeShortcut.Clone();
			appSettings.SmartShortcut = _smartShortcut.Clone();
			appSettings.SmartTranslateEnabled = valueOrDefault;
			appSettings.FastReplaceOutgoing = FastReplaceCheck.IsChecked == true;
			appSettings.AutoTranslateOnCapture = AutoTranslateCheck.IsChecked == true;
			appSettings.ChatToolbarEnabled = false;
			appSettings.QuickTranslateEnabled = QuickTranslateCheck.IsChecked == true;
			appSettings.SelectionButtonEnabled = SelectionButtonCheck.IsChecked == true;
			appSettings.AutoCopyQuickResult = AutoCopyQuickCheck.IsChecked == true;
			appSettings.ReadTarget = (QuickReadTargetCombo.SelectedItem as Language)?.Code ?? "vi";
			appSettings.WriteTarget = (QuickWriteTargetCombo.SelectedItem as Language)?.Code ?? "en";
			appSettings.CompactMode = CompactModeCheck.IsChecked == true;
			appSettings.ContextEnabled = ContextEnabledCheck.IsChecked == true;
			appSettings.ContextMessageLimit = ((ContextMessageLimitCombo.SelectedItem is int num) ? num : 12);
			appSettings.GlossaryText = GlossaryBox.Text.Trim();
			appSettings.CaptureMode = ((ClipboardCaptureRadio.IsChecked == true) ? "clipboard" : "selection");
			foreach (var optionBox in _optionBoxes)
			{
				var (checkBox, _) = optionBox;
				optionBox.Option.Set(appSettings, checkBox.IsChecked == true);
			}
			appSettings.Normalize();
			string text = ((_activateAll != null) ? _activateAll(appSettings) : _activateShortcuts(appSettings.ReadShortcut, appSettings.WriteShortcut, appSettings.SmartShortcut, appSettings.SmartTranslateEnabled));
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
		appSettings.ConnectionMode = ((GatewayRadio.IsChecked == true) ? "gateway" : "direct");
		appSettings.GatewayUrl = GatewayUrlBox.Text.Trim();
		if (appSettings.ConnectionMode == "gateway" && (!AssistantClient.TryGatewayAddress(appSettings.GatewayUrl, out Uri _) || (string.IsNullOrWhiteSpace(GatewayTokenBox.Password) && string.IsNullOrWhiteSpace(appSettings.GatewayToken))))
		{
			SelectTab(shortcuts: false);
			ErrorText.Text = "Kiểm tra URL HTTPS/localhost và mã truy cập Gateway.";
			return false;
		}
		if (requireKey && appSettings.ConnectionMode == "direct" && string.IsNullOrWhiteSpace(OpenAiKeyBox.Password) && string.IsNullOrWhiteSpace(appSettings.OpenAiKey))
		{
			SelectTab(shortcuts: false);
			ErrorText.Text = "Nhập API key trước khi lưu kết nối.";
			return false;
		}
		try
		{
			string text = OpenAiKeyBox.Password.Trim();
			string text2 = GatewayTokenBox.Password.Trim();
			if (text.Length > 0 && text != appSettings.OpenAiKey)
			{
				appSettings.ProtectedOpenAiKey = TransLinguaWindows.SecretProtector.Protect(text);
			}
			if (text2.Length > 0 && text2 != appSettings.GatewayToken)
			{
				appSettings.ProtectedGatewayToken = TransLinguaWindows.SecretProtector.Protect(text2);
			}
			_persistSettings(appSettings);
			AppSettings appSettings2 = _reloadSettings();
			if (appSettings2.ProtectedOpenAiKey != appSettings.ProtectedOpenAiKey || appSettings2.OpenAiKey != appSettings.OpenAiKey || appSettings2.ProtectedGatewayToken != appSettings.ProtectedGatewayToken || appSettings2.GatewayToken != appSettings.GatewayToken)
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
