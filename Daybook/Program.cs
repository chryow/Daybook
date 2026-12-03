using Daybook.Core.Services;
using Daybook.Native;

namespace Daybook;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\Daybook_SingleInstance_chryow";
    private const string SingleInstanceMessageName = "DAYBOOK_SHOW_RUNNING_INSTANCE_CHRYOW";

    [STAThread]
    private static void Main()
    {
        uint showInstanceMsg = Win32.RegisterWindowMessage(SingleInstanceMessageName);

        using var singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            // Focus the already-running Daybook instance instead of spawning a duplicate.
            if (showInstanceMsg != 0)
            {
                _ = Win32.PostMessage(Win32.HWND_BROADCAST, showInstanceMsg, IntPtr.Zero, IntPtr.Zero);
            }
            return;
        }

        var settingsManager = new SettingsManager(secretProtector: new DpapiSecretProtector());
        var logger = new RollingLogger(settingsManager.LogsDirectory);

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        Application.ThreadException += (_, e) =>
        {
            logger.Crash("UI ThreadException", e.Exception);
            StayAwakeManager.ResetSystemExecutionState();
            MessageBox.Show(
                $"An unexpected error occurred and was logged to:\n{logger.CrashLogFilePath}\n\n{e.Exception.Message}",
                "Daybook Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                logger.Crash("AppDomain UnhandledException", ex);
            }
            StayAwakeManager.ResetSystemExecutionState();
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            StayAwakeManager.ResetSystemExecutionState();
        };

        logger.Info("Daybook starting up.");
        try
        {
            using var mainForm = new MainForm(settingsManager, logger, showInstanceMsg);
            Application.Run(mainForm);
        }
        finally
        {
            StayAwakeManager.ResetSystemExecutionState();
            logger.Info("Daybook shut down cleanly.");
        }
    }
}
