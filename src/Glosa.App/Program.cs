using Avalonia;
using System;
using System.Runtime.InteropServices;
using Glosa.App.Services;

namespace Glosa.App;

sealed class Program
{
    private static readonly object DiagnosticLogLock = new();
    private static string? DiagnosticLogPath;

    [STAThread]
    public static void Main(string[] args)
    {
        WriteEarlyManagedEntryMarker();
        InitializeDiagnosticLog();
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            WriteDiagnosticLog($"AppDomain unhandled exception (terminating={e.IsTerminating})", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
            WriteDiagnosticLog("Unobserved task exception", e.Exception);

        WriteDiagnosticLog("Main entered");
        try
        {
            WriteDiagnosticLog($"Environment: OS={RuntimeInformation.OSDescription}; OSArch={RuntimeInformation.OSArchitecture}; ProcessArch={RuntimeInformation.ProcessArchitecture}; Framework={RuntimeInformation.FrameworkDescription}");
            WriteDiagnosticLog($"Paths: BaseDirectory={AppContext.BaseDirectory}; WorkingDirectory={Environment.CurrentDirectory}");

            // Before anything reads the settings, and before the claim: the folder names the player.
            if (App.ConfigArgument(args) is { } folder)
            {
                try
                {
                    AppSettings.ConfigDirectory = Path.GetFullPath(folder);
                    WriteDiagnosticLog("Custom config directory resolved");
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException
                                              or System.Security.SecurityException)
                {
                    App.ConfigProblem = string.Format(Strings.NoteBadConfig, folder, ex.Message);
                    WriteDiagnosticLog("Custom config directory could not be resolved", ex);
                }
            }

            WriteDiagnosticLog("Before SingleInstance.Claim");
            using SingleInstance? claim = SingleInstance.Claim(AppSettings.ConfigDirectory, args, out bool handedOver);
            WriteDiagnosticLog($"After SingleInstance.Claim; handedOver={handedOver}");
            if (handedOver) return;

            App.Claim = claim;
            WriteDiagnosticLog("Before AppSettings.Load");
            bool hardwareRendering = AppSettings.Load(out _).HardwareRendering;
            WriteDiagnosticLog($"After AppSettings.Load; hardwareRendering={hardwareRendering}");
            WriteDiagnosticLog("Before BuildAvaloniaApp");
            AppBuilder builder = BuildAvaloniaApp(hardwareRendering);
            WriteDiagnosticLog("Before StartWithClassicDesktopLifetime");
            builder.StartWithClassicDesktopLifetime(args);
            WriteDiagnosticLog("StartWithClassicDesktopLifetime returned");
        }
        catch (Exception ex)
        {
            WriteDiagnosticLog("Exception escaped Program.Main", ex);
            throw;
        }
    }

    // This marker runs before diagnostic path discovery, so it distinguishes a managed
    // Main() entry from a failure in InitializeDiagnosticLog or earlier host startup.
    private static void WriteEarlyManagedEntryMarker()
    {
        try
        {
            string temp = Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath();
            string directory = Path.Combine(temp, "Glosa");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "managed-main-entered.txt"),
                $"Managed Main entered: {DateTimeOffset.Now:O}{Environment.NewLine}");
        }
        catch
        {
            // A diagnostic marker must never prevent startup.
        }
    }

    private static void InitializeDiagnosticLog()
    {
        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.GetTempPath()
        ];

        foreach (string root in roots.Where(static value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                string directory = Path.Combine(root, "Glosa", "diagnostics");
                Directory.CreateDirectory(directory);
                DiagnosticLogPath = Path.Combine(directory, "startup.log");
                WriteDiagnosticLog("===== Glosa startup =====");
                WriteDiagnosticLog($"Log file: {DiagnosticLogPath}");
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                          or ArgumentException or NotSupportedException
                                          or System.Security.SecurityException)
            {
                // Try the next writable root; diagnostics must never prevent startup.
            }
        }

        DiagnosticLogPath = null;
    }

    internal static void WriteDiagnosticLog(string message, Exception? exception = null)
    {
        try
        {
            lock (DiagnosticLogLock)
            {
                if (DiagnosticLogPath is null) return;
                string entry = $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}";
                if (exception is not null) entry += exception + Environment.NewLine;
                File.AppendAllText(DiagnosticLogPath, entry);
            }
        }
        catch
        {
            // Diagnostics must never prevent the application from starting.
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(hardwareRendering: true);

    private static AppBuilder BuildAvaloniaApp(bool hardwareRendering)
    {
        AppBuilder builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();

        return hardwareRendering
            ? builder
            : builder
                .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Software] })
                .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
                .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
    }
}
