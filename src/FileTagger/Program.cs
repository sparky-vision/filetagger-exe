namespace FileTagger;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length > 0)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "--register":
                    return ShellRegistration.RegisterInteractive(owner: null) ? 0 : 1;
                case "--unregister":
                    return ShellRegistration.UnregisterInteractive(owner: null) ? 0 : 1;
            }
        }

        var paths = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();

        // Explorer starts one process per selected file. The first becomes the window;
        // the rest hand their paths to it over a named pipe and exit.
        using var mutex = new Mutex(initiallyOwned: true, SingleInstance.MutexName, out bool isFirst);
        if (!isFirst && SingleInstance.TrySend(paths))
            return 0;

        Application.Run(new MainForm(AppSettings.Load(), paths));
        return 0;
    }
}
