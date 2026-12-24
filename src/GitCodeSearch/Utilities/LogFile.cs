using System;
using System.Diagnostics;
using System.IO;

namespace GitCodeSearch.Utilities;

/// <summary>
/// A text file which never fails its caller: an entry which cannot be written is lost.
/// At <paramref name="maxLength"/> it becomes "name.old.ext", replacing the one before, and a new file begins.
/// </summary>
internal sealed class LogFile(string path, long maxLength)
{
    private readonly object _lock = new();
    private string? _lastText;
    private int _repeats;

    public string OldPath { get; } = Path.ChangeExtension(path, ".old" + Path.GetExtension(path));

    public void Write(string text)
    {
        lock (_lock)
        {
            // an error repeated by every layout pass would push everything else out of the file
            if (text == _lastText)
            {
                _repeats++;
                return;
            }

            string repeated = _repeats > 0 ? $"(repeated {_repeats} more times){Environment.NewLine}" : string.Empty;
            _lastText = text;
            _repeats = 0;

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
