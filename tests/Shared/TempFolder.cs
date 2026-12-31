namespace Runnel.Tests.Shared;

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("runnel-tests-").FullName;

    public string Write(string name, byte[] content)
    {
        var path = System.IO.Path.Combine(Path, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    // A Git that was just stopped may still be in it for a moment.
    public void Dispose()
    {
        if (!SpinWait.SpinUntil(IsDeleted, TimeSpan.FromSeconds(5)))
        {
            Directory.Delete(Path, recursive: true);
        }
    }

    private bool IsDeleted()
    {
        try
        {
            // Git protects what it has stored.
            foreach (var file in new DirectoryInfo(Path).EnumerateFiles("*", SearchOption.AllDirectories))
            {
                file.IsReadOnly = false;
            }

            Directory.Delete(Path, recursive: true);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }
}