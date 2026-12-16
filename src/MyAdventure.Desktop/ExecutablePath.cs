namespace MyAdventure.Desktop;

internal static class ExecutablePath
{
    public static string? Find(string executable)
    {
        var searchPath = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        return searchPath.Select(dir => Path.Combine(dir, executable)).FirstOrDefault(File.Exists);
    }
}
