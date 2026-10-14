using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace TransLinguaWindows;

public partial class ConversationWindow : Window
{
	private readonly AppSettings _settings;

	private readonly Func<ConversationWindow, string, CancellationToken, Task<ConversationSnapshot?>> _capture;

	private readonly Func<AppSettings, IReadOnlyList<string>, string, CancellationToken, Task<IReadOnlyList<string>>> _translate;

	private readonly Action<string> _copyText;

	private CancellationTokenSource? _cancellation;

	private bool _loading;

	private bool _closed;

	public bool Busy { get; private set; }

	public ConversationWindow(AppSettings settings, Func<ConversationWindow, string, CancellationToken, Task<ConversationSnapshot?>> capture, Func<AppSettings, IReadOnlyList<string>, string, CancellationToken, Task<IReadOnlyList<string>>>? translate = null, Action<string>? copyText = null)
	{
		InitializeComponent();
		_settings = settings.Clone();
		_capture = capture;
		_translate = translate ?? new Func<AppSettings, IReadOnlyList<string>, string, CancellationToken, Task<IReadOnlyList<string>>>(AssistantClient.SendConversationAsync);
		_copyText = copyText ?? new Action<string>(Clipboard.SetText);
		_loading = true;
		OcrCombo.ItemsSource = VisibleConversationCapture.OcrLanguages.Select(((string Code, string Name) x) => new OcrChoice(x.Code, x.Name));
		ComboBox ocrCombo = OcrCombo;
		ocrCombo.SelectedValue = settings.ReadSourceLanguage switch
		{
			"ru" => "eng+rus", 
			"lt" => "eng+lit", 
			"ja" => "eng+jpn", 
			"ko" => "eng+kor", 
			"th" => "eng+tha", 
			_ => "eng+vie+chi_sim+chi_tra", 
		};
		_loading = false;
		base.SourceInitialized += delegate
		{
			ChatWindows.DarkTitleBar(this);
		};
		base.Loaded += delegate
		{
			ChatWindows.FitWindow(this, 540.0, 450.0);
		};
	}

	public async Task CaptureAndTranslateAsync()
	{
		if (Busy || _closed)
		{
			return;
		}
		ClearResult();
		OriginalBox.Clear();
		OriginalReview.IsExpanded = false;
		_cancellation = new CancellationTokenSource();
		CancellationToken token = _cancellation.Token;
		SetBusy(busy: true);
		StatusText.Text = "Chọn vùng chat. Nhấn Esc để huỷ.";
		bool captured = false;
		try
		{
			ConversationSnapshot conversationSnapshot = await _capture(this, (OcrCombo.SelectedItem as OcrChoice)?.Code ?? VisibleConversationCapture.OcrLanguages[0].Code, token);
			token.ThrowIfCancellationRequested();
			if ((object)conversationSnapshot == null)
			{
				StatusText.Text = "Đã huỷ chọn vùng; chưa gửi yêu cầu API.";
				return;
			}
			ConversationPolicy.Validate(conversationSnapshot.Lines);
			_loading = true;
			OriginalBox.Text = string.Join(Environment.NewLine, conversationSnapshot.Lines);
			_loading = false;
			captured = true;
			CaptureInfo.Text = "Chỉ dịch nội dung trong vùng chat bạn chọn.";
			if (!conversationSnapshot.Source.Contains("OCR") || !(conversationSnapshot.Confidence < 75f))
			{
				await TranslateCoreAsync(token);
				return;
			}
			OriginalReview.IsExpanded = true;
			StatusText.Text = "Chữ chưa đủ rõ. Xem và sửa bản gốc, rồi bấm Dịch hội thoại; chưa gọi API.";
		}
		catch (OperationCanceledException)
		{
			if (!_closed)
			{
				StatusText.Text = "Đã huỷ. Không sao chép hoặc gửi tin nhắn.";
			}
		}
		catch (Exception ex2)
		{
			if (!_closed)
			{
				StatusText.Text = (captured ? FriendlyError(ex2) : CaptureError(ex2));
			}
			DiagnosticLog.Error(captured ? "conversation.translate.failed" : "conversation.capture.failed", ex2);
		}
		finally
		{
			_loading = false;
			EndWork();
		}
	}

	public async Task TranslateAsync()
	{
		if (Busy || _closed)
		{
			return;
		}
		_cancellation = new CancellationTokenSource();
		CancellationToken token = _cancellation.Token;
		SetBusy(busy: true);
		ClearResult();
		try
		{
			await TranslateCoreAsync(token);
		}
		catch (OperationCanceledException)
		{
			if (!_closed)
			{
				StatusText.Text = "Đã huỷ; bản gốc được giữ để dịch lại.";
			}
		}
		catch (Exception ex2)
		{
			if (!_closed)
			{
				StatusText.Text = FriendlyError(ex2);
			}
			DiagnosticLog.Error("conversation.translate.failed", ex2);
		}
		finally
		{
			EndWork();
		}
	}

	private async Task TranslateCoreAsync(CancellationToken token)
	{
		string[] originals = (from x in OriginalBox.Text.Split(new string[3] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
			select x.Trim() into x
			where x.Length > 0
			select x).ToArray();
		ConversationPolicy.Validate(originals);
		StatusText.Text = "AI đang nhận diện ngôn ngữ và dịch về tiếng Việt…";
		IReadOnlyList<string> readOnlyList = await _translate(_settings.Clone(), originals, "vi", token);
		token.ThrowIfCancellationRequested();
		if (!_closed)
		{
			if (readOnlyList.Count != originals.Length || readOnlyList.Any(string.IsNullOrWhiteSpace))
			{
				throw new InvalidOperationException("Số đoạn dịch không khớp bản gốc. Hãy thử lại.");
			}
			ResultBox.Text = string.Join(Environment.NewLine, readOnlyList);
			ResultBox.ScrollToHome();
			OriginalReview.IsExpanded = false;
			CopyAllButton.IsEnabled = true;
			StatusText.Text = "Đã dịch sang tiếng Việt. Bấm Sao chép bản dịch khi cần.";
		}
	}

	private static string FriendlyError(Exception e)
	{
		if (!(e is InvalidOperationException))
		{
			return "Chưa xử lý được. Kiểm tra mạng hoặc chọn vùng nhỏ hơn rồi thử lại.";
		}
		return e.Message;
	}

	private static string CaptureError(Exception e)
	{
		if (!(e is InvalidOperationException))
		{
			return "Không đọc được vùng chat trên máy. Lỗi này ở bước quét/OCR; chưa có bản gốc để gửi dịch. Thử chọn vùng lại hoặc kiểm tra OCR.";
		}
		return e.Message;
	}

	private void Copy(string text)
	{
		try
		{
			_copyText(text);
			StatusText.Text = "Đã sao chép. Bạn chọn ô chat rồi Ctrl + V; MSTrans không tự gửi.";
		}
		catch
		{
			StatusText.Text = "Clipboard đang bận. Bấm Sao chép lại.";
		}
	}

	private void ClearResult()
	{
		CopyAllButton.IsEnabled = false;
		ResultBox.Clear();
	}

	private void SetBusy(bool busy)
	{
		Busy = busy;
		TranslateButton.IsEnabled = !busy;
		OriginalBox.IsReadOnly = busy;
		OcrCombo.IsEnabled = !busy;
		ProgressBar progress = Progress;
		Visibility visibility = (CancelButton.Visibility = ((!busy) ? Visibility.Collapsed : Visibility.Visible));
		Visibility visibility3 = visibility;
		progress.Visibility = visibility3;
	}

	private void EndWork()
	{
		_cancellation?.Dispose();
		_cancellation = null;
		if (!_closed)
		{
			SetBusy(busy: false);
		}
	}

	private void Original_Changed(object sender, TextChangedEventArgs e)
	{
		if (!_loading && ResultBox != null && CopyAllButton != null)
		{
			ClearResult();
			StatusText.Text = "Bản gốc đã đổi. Bấm Dịch hội thoại để cập nhật kết quả.";
		}
	}

	private async void Capture_Click(object sender, RoutedEventArgs e)
	{
		await CaptureAndTranslateAsync();
	}

	private async void Translate_Click(object sender, RoutedEventArgs e)
	{
		await TranslateAsync();
	}

	private void CopyAll_Click(object sender, RoutedEventArgs e)
	{
		if (!string.IsNullOrWhiteSpace(ResultBox.Text))
		{
			Copy(ResultBox.Text);
		}
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		_cancellation?.Cancel();
	}

	private void Window_Closing(object? sender, CancelEventArgs e)
	{
		_closed = true;
		_cancellation?.Cancel();
		OriginalBox.Clear();
		ResultBox.Clear();
	}

	private void Window_KeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			if (Busy)
			{
				_cancellation?.Cancel();
			}
			else
			{
				Close();
			}
			e.Handled = true;
		}
		if (e.Key == Key.Return && Keyboard.Modifiers == ModifierKeys.Control)
		{
			TranslateAsync();
			e.Handled = true;
		}
	}

}
