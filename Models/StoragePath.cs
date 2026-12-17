namespace CaritNetworkMonitor.Models;

public sealed class StoragePaths
{
    public bool IsWindowsService { get; }

    public string ConfigurationDirectory { get; }

    public string DataDirectory { get; }

    public string LogDirectory { get; }

    public StoragePaths(bool isWindowsService)
    {
        IsWindowsService = isWindowsService;

        if (isWindowsService)
        {
            var root = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.CommonApplicationData),
                "Carit",
                "NetworkMonitor"
            );

            ConfigurationDirectory = root;

            DataDirectory = Path.Combine(root, "Data");

            LogDirectory = Path.Combine(root, "Logs");
        }
        else
        {
            ConfigurationDirectory =
                Directory.GetCurrentDirectory();

            DataDirectory = Path.Combine(
                AppContext.BaseDirectory, "Data");

            LogDirectory = Path.Combine(
                AppContext.BaseDirectory, "Logs");
        }
    }
}