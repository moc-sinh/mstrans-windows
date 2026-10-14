using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TransLinguaWindows;

public partial class App : Application
{
	internal static readonly uint ShowAppMessage = RegisterWindowMessage("MSTrans.Personal.ShowWindow.v1");

	private Mutex? _singleInstance;

	private bool _ownsMutex;

	private bool _handlersAttached;

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern nint FindWindow(string? className, string windowName);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	internal static extern uint RegisterWindowMessage(string message);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SendMessageTimeout(nint window, uint message, nint wParam, nint lParam, uint flags, uint timeout, out nint result);

	protected override async void OnStartup(StartupEventArgs e)
	{
		DiagnosticLog.Initialize();
		AttachReliabilityHandlers();
		if (AppDataPaths.IsTestMode && e.Args.Contains<string>("--self-check", StringComparer.OrdinalIgnoreCase))
		{
			base.OnStartup(e);
			base.ShutdownMode = ShutdownMode.OnExplicitShutdown;
			Shutdown((!(await RuntimeSelfCheck.RunAsync())) ? 1 : 0);
			return;
		}
		bool flag = e.Args.Any((string x) => string.Equals(x, "--safe-mode", StringComparison.OrdinalIgnoreCase));
		DiagnosticLog.Info("app.start", $"version={DiagnosticLog.VersionLabel()} os={Environment.OSVersion.Version} safe_mode={flag.ToString().ToLowerInvariant()}");
		_singleInstance = new Mutex(initiallyOwned: true, "Local\\MSTransWindowsPersonal", out _ownsMutex);
		if (!_ownsMutex)
		{
			DiagnosticLog.Info("app.second_instance");
			nint num = FindWindow(null, "MSTrans");
			if (num != IntPtr.Zero)
			{
				SendMessageTimeout(num, ShowAppMessage, IntPtr.Zero, IntPtr.Zero, 2u, 1000u, out var _);
			}
			Shutdown();
			return;
		}
		base.OnStartup(e);
		base.ShutdownMode = ShutdownMode.OnExplicitShutdown;
		AppSettings appSettings = SettingsStore.Load();
		Window window = (base.MainWindow = new MainWindow(appSettings, SettingsStore.Save, AssistantClient.SendAsync, createTray: true, null, null, null, flag, AssistantClient.SendStreamingAsync));
		MainWindow mainWindow = (MainWindow)window;
		if (!flag && appSettings.IsConfigured)
		{
			new WindowInteropHelper(mainWindow).EnsureHandle();
		}
		else
		{
			mainWindow.Show();
		}
	}

	private void AttachReliabilityHandlers()
	{
		if (!_handlersAttached)
		{
			_handlersAttached = true;
			base.DispatcherUnhandledException += OnDispatcherUnhandledException;
			TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
			AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
		}
	}

	private void DetachReliabilityHandlers()
	{
		if (_handlersAttached)
		{
			_handlersAttached = false;
			base.DispatcherUnhandledException -= OnDispatcherUnhandledException;
			TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
			AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;
		}
	}

	private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
	{
		DiagnosticLog.Error("crash.dispatcher", e.Exception);
		e.Handled = true;
		try
		{
			MessageBox.Show("MSTrans gặp lỗi bất ngờ và sẽ đóng để tránh thao tác nhầm vào cửa sổ chat. Bạn có thể mở lại ứng dụng; nhật ký chẩn đoán không chứa nội dung tin nhắn hoặc API key.", "MSTrans", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
		catch
		{
		}
		try
		{
			Shutdown(-1);
		}
		catch
		{
		}
	}

	private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
	{
		DiagnosticLog.Error("task.unobserved", e.Exception);
		e.SetObserved();
	}

	private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
	{
		DiagnosticLog.Error("crash.domain", e.ExceptionObject as Exception, e.IsTerminating ? "terminating=true" : "terminating=false");
	}

	protected override void OnExit(ExitEventArgs e)
	{
		DiagnosticLog.Info("app.exit", $"code={e.ApplicationExitCode}");
		DetachReliabilityHandlers();
		if (_ownsMutex)
		{
			try
			{
				_singleInstance?.ReleaseMutex();
			}
			catch (ApplicationException)
			{
			}
		}
		_singleInstance?.Dispose();
		base.OnExit(e);
	}

}
