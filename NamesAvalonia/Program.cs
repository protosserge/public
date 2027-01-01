using Avalonia;

namespace Names
{
    internal static class Program
    {
        // Avalonia must not be used before Main runs, so keep this method minimal.
        [STAThread]
        public static void Main(string[] args)
        {
            // Each window saves its whole list, so a second instance would overwrite the names of the first.
            using var instance = new Mutex(false, "SimpleNames.SingleInstance", out bool isFirst);
            if (!isFirst) return;

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        // Also used by the visual designer.
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
    }
}
