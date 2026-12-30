using System.Text;

namespace SpeedMeter.Core.View;

/// <summary>
/// A small settings file that is read, changed and written whole. "Could not
/// be read" is never taken for "nothing is set": defaults saved back over the
/// file would lose everything in it.
/// </summary>
/// <remarks>
/// Both retry for a moment: another process of the app, a sync client or a
/// virus scanner can hold the file. What the text means, and what a damaged
/// one stands for, is the caller's.
/// </remarks>
public static class SettingsFile
{
    private const int Attempts = 5;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    /// <summary>The file's text; null when there is no such file.</summary>
    /// <exception cref="IOException">It is there and could not be read: change nothing, or its contents are lost.</exception>
    public static string? Read(string path)
    {
        try
        {
            return Patiently(() => File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException($"{path} could not be read: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Writes the whole file through a temporary one beside it, so a reader or
    /// a crash finds the old text or the new, never half of either.
    /// </summary>
    /// <exception cref="IOException">It could not be written; the old file stands.</exception>
    public static void Write(string path, string text)
    {
        // Its own name each time: two processes may save at once.
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            Patiently(() =>
            {
                File.Move(temp, path, overwrite: true);
                return true;
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException($"{path} could not be written: {ex.Message}", ex);
        }
        finally
        {
            // Gone already when it was moved into place.
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static T Patiently<T>(Func<T> act)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return act();
            }
            catch (Exception ex) when (attempt < Attempts
                && ex is (IOException or UnauthorizedAccessException) and not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(Pause);
            }
        }
    }
}
