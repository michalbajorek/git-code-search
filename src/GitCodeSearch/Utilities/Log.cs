using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace GitCodeSearch.Utilities;

/// <summary>
/// The log of the errors the user is not shown in full. Nothing is written to a file before <see cref="Start"/>,
/// so the tests do not write into the log of the user.
/// </summary>
internal static class Log
{
    private const long MaxLength = 1024 * 1024;

    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitCodeSearch", "log.txt");

    private static volatile LogFile? file_;

    public static void Start()
    {
        file_ = new LogFile(FilePath, MaxLength);
        Write($"Git Code Search {AppVersion.Current} started on {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");
    }

    public static void Write(string message, Exception? exception = null)
    {
        string text = exception == null ? message : $"{message}{Environment.NewLine}{exception}";
        Debug.WriteLine(text);
        file_?.Write(text);
    }
}

/// <summary>
/// A text file which never fails its caller: an entry which cannot be written is lost.
/// At <paramref name="maxLength"/> it becomes "name.old.ext", replacing the one before, and a new file begins.
/// </summary>
internal sealed class LogFile(string path, long maxLength)
{
    private readonly object lock_ = new();
    private string? lastText_;
    private int repeats_;

    public string OldPath { get; } = Path.ChangeExtension(path, ".old" + Path.GetExtension(path));

    public void Write(string text)
    {
        lock (lock_)
        {
            // an error repeated by every layout pass would push everything else out of the file
            if (text == lastText_)
            {
                repeats_++;
                return;
            }

            string repeated = repeats_ > 0 ? $"(repeated {repeats_} more times){Environment.NewLine}" : string.Empty;
            lastText_ = text;
            repeats_ = 0;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);

                if (File.Exists(path) && new FileInfo(path).Length >= maxLength)
                    File.Move(path, OldPath, overwrite: true);

                File.AppendAllText(path, $"{repeated}{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {text}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine(e);
            }
        }
    }
}
