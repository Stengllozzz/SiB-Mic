using SiBMic.App.Localization;

namespace SiBMic.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Установщик и деинсталлятор управляют автозапуском этой командой.
        if (TryHandleAutostartArgument(args))
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportFatal(e.ExceptionObject as Exception);

        try
        {
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            ReportFatal(ex);
        }
    }

    /// <summary>--enable-autostart / --disable-autostart: тихо меняем запись в HKCU\...\Run и выходим.</summary>
    private static bool TryHandleAutostartArgument(string[] args)
    {
        foreach (string arg in args)
        {
            if (string.Equals(arg, "--enable-autostart", StringComparison.OrdinalIgnoreCase))
            {
                AutoStart.SetEnabled(true);
                return true;
            }

            if (string.Equals(arg, "--disable-autostart", StringComparison.OrdinalIgnoreCase))
            {
                AutoStart.SetEnabled(false);
                return true;
            }
        }

        return false;
    }

    private static void ReportFatal(Exception? exception)
    {
        string message = exception?.ToString() ?? L.Get("Program.UnknownError");
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SiBMic",
                "logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "crash.log"),
                $"[{DateTime.Now:O}] {message}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Нечего больше сделать.
        }

        MessageBox.Show(
            L.Format("Program.ErrorMessage", message),
            L.Get("Program.ErrorTitle"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
