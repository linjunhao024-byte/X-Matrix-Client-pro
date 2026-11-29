using Avalonia;
using XMatrix.Desktop.Services;

namespace XMatrix.Desktop;

internal static class Program
{
    /// <summary>
    /// The single-instance guard, alive for the whole process lifetime. Ownership of
    /// the named mutex is what decides whether this copy gets to create a window.
    /// </summary>
    internal static SingleInstance? Instance { get; private set; }

    // Avalonia requires an STA thread before any control is created.
    [STAThread]
    public static void Main(string[] args)
    {
        if (!SingleInstance.TryAcquire(out SingleInstance? instance))
        {
            // Another copy already owns the mutex. Wake it, then leave without
            // building any UI — a second window must never appear.
            SingleInstance.SignalExisting();
            return;
        }

        Instance = instance;
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            Instance?.Dispose();
            Instance = null;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}