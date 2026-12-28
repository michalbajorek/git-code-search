using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;
using System;
using System.IO;
using System.Text.Json;

namespace GitCodeSearch.Utilities;

internal sealed class SettingsManager : ISettingsService
{
    public static readonly string SettingsFilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gitcodesearch");

    private readonly string _path;

    public SettingsManager(IUserMessages messages) : this(SettingsFilePath, messages) { }

    internal SettingsManager(string path, IUserMessages messages)
    {
        _path = path;
        Current = Load(path, out string? error);

        if (error != null)
            messages.Error(error);
    }

    /// <summary>
    /// Reads the settings, the defaults when there are none. A file which cannot be read is copied aside first:
    /// the defaults are saved over it when the application closes, and the copy keeps what the user can still repair.
    /// </summary>
    /// <param name="error">The message to show when the file could not be read, otherwise null.</param>
    internal static Settings Load(string path, out string? error)
    {
        error = null;

        if (!File.Exists(path))
            return new Settings();

        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<Settings>(stream) ?? new Settings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            string? backup = TryBackup(path);
            error = backup == null
                ? $"Error loading settings: {ex.Message}\n\nThe default settings are used."
                : $"Error loading settings: {ex.Message}\n\nThe default settings are used, the file was copied to {backup}.";
            return new Settings();
        }
    }

    private static string? TryBackup(string path)
    {
        try
        {
            string backup = $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(path, backup, overwrite: true);
            return backup;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public Settings Current { get; }

    public void Save(IUserMessages messages)
    {
        try
        {
            Save(_path, Current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            messages.Error($"Error saving settings: {ex.Message}");
        }
    }

    /// <summary>
    /// Writes a temporary file and moves it over the settings, so a failed write does not leave them half written.
    /// </summary>
    internal static void Save(string path, Settings settings)
    {
        string tempFilePath = path + ".tmp";

        using (var stream = File.Create(tempFilePath))
        {
            JsonSerializer.Serialize(stream, settings);
        }

        if (new FileInfo(tempFilePath).Length > 0)
            File.Move(tempFilePath, path, overwrite: true);
        else
            File.Delete(tempFilePath);
    }
}
