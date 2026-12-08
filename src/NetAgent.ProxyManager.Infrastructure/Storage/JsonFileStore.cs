using System.Text.Json;

namespace NetAgent.ProxyManager.Infrastructure.Storage;

// Local JSON files must survive a power cut or a hard kill. Writing in place leaves a truncated or
// zero-filled file behind, which then crashes every later start. So writes go to a temp file that is
// flushed to disk and renamed over the target, and a file that cannot be parsed is set aside and
// treated as missing instead of taking the app down.
internal static class JsonFileStore
{
    public static async Task<T?> ReadAsync<T>(
        string filePath,
        JsonSerializerOptions options,
        CancellationToken cancellationToken)
        where T : class
    {
        if (!File.Exists(filePath))
        {
            return null;
        }

        try
        {
            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return await JsonSerializer.DeserializeAsync<T>(stream, options, cancellationToken);
        }
        catch (JsonException)
        {
            // Handled below, once the stream is closed.
        }

        SetAsideCorruptFile(filePath);
        return null;
    }

    public static async Task WriteAsync<T>(
        string filePath,
        T value,
        JsonSerializerOptions options,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, value, options, cancellationToken);
                // Without this the rename can reach the disk before the data does.
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static void SetAsideCorruptFile(string filePath)
    {
        try
        {
            File.Move(filePath, $"{filePath}.corrupt-{DateTime.Now:yyyyMMddHHmmss}", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next save replaces the file anyway.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
