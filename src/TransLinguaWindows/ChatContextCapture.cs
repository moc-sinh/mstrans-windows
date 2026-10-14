using System;
using System.Threading;
using System.Threading.Tasks;

namespace TransLinguaWindows;

public static class ChatContextCapture
{
	private const int CaptureTimeoutMs = 650;

	private static readonly SemaphoreSlim CaptureGate = new SemaphoreSlim(1, 1);

	public static async Task<ChatContextSnapshot> CaptureAsync(ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds, (int X, int Y) cursor, AppSettings settings, CancellationToken cancellationToken, string direction = "unknown")
	{
		if (!settings.ContextEnabled || settings.ContextMessageLimit <= 0 || string.IsNullOrWhiteSpace(selectedText) || !ChatWindows.IsCurrent(chat) || ChatWindows.GetForegroundWindow() != chat.Handle)
		{
			return ChatContextSnapshot.Empty;
		}
		if (!(await CaptureGate.WaitAsync(0, cancellationToken)))
		{
			return new ChatContextSnapshot(Array.Empty<ChatContextMessage>(), "selection_only", "low", SpeakerReliable: false);
		}
		bool releaseByContinuation = false;
		try
		{
			Task<ChatContextSnapshot> task = Task.Run(() => Capture(chat, selectedText, selectedBounds, cursor, settings.ContextMessageLimit, direction), CancellationToken.None);
			Task task2 = Task.Delay(650, cancellationToken);
			if (await Task.WhenAny(task, task2) != task)
			{
				releaseByContinuation = true;
				DiagnosticLog.Warn("uia.context.timeout", "app=" + chat.AppId + " direction=" + direction);
				task.ContinueWith(delegate(Task<ChatContextSnapshot> t)
				{
					_ = t.Exception;
					CaptureGate.Release();
				}, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
				cancellationToken.ThrowIfCancellationRequested();
				return new ChatContextSnapshot(Array.Empty<ChatContextMessage>(), "selection_only", "low", SpeakerReliable: false);
			}
			return ChatContextPolicy.Normalize(await task, settings.ContextMessageLimit, ChatContextPolicy.EffectiveMaxCharacters(settings));
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("uia.context.failed", error, "app=" + chat.AppId + " direction=" + direction);
			return new ChatContextSnapshot(Array.Empty<ChatContextMessage>(), "selection_only", "low", SpeakerReliable: false);
		}
		finally
		{
			if (!releaseByContinuation)
			{
				CaptureGate.Release();
			}
		}
	}

	public static ChatContextSnapshot Capture(ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds, (int X, int Y) cursor, int messageLimit, string direction = "unknown")
	{
		if (!ChatWindows.IsCurrent(chat) || ChatWindows.GetForegroundWindow() != chat.Handle || string.IsNullOrWhiteSpace(selectedText))
		{
			return ChatContextSnapshot.Empty;
		}
		try
		{
			TransLinguaWindows.ChatContextAdapter chatContextAdapter = TransLinguaWindows.ChatContextAdapter.For(chat.AppId);
			ChatContextSnapshot chatContextSnapshot = chatContextAdapter.TryCaptureMessages(chat, selectedText, selectedBounds, cursor, messageLimit);
			if (chatContextSnapshot.HasUsableContext)
			{
				return chatContextSnapshot;
			}
			if (direction == "outgoing")
			{
				ChatContextSnapshot chatContextSnapshot2 = chatContextAdapter.TryCaptureNearbyTranscript(chat, selectedText, selectedBounds, cursor, messageLimit);
				if (chatContextSnapshot2.HasUsableContext)
				{
					return chatContextSnapshot2;
				}
			}
			ChatContextSnapshot chatContextSnapshot3 = chatContextAdapter.TryCaptureVisibleText(chat, selectedText, selectedBounds, cursor, messageLimit);
			if (chatContextSnapshot3.HasUsableContext)
			{
				return chatContextSnapshot3;
			}
			return new ChatContextSnapshot(Array.Empty<ChatContextMessage>(), "selection_only", "low", SpeakerReliable: false);
		}
		catch
		{
			return new ChatContextSnapshot(Array.Empty<ChatContextMessage>(), "selection_only", "low", SpeakerReliable: false);
		}
	}
}
