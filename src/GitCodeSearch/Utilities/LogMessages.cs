using Microsoft.Extensions.Logging;
using System;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Everything the application logs.
/// </summary>
internal static partial class LogMessages
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Git Code Search {Version} started on {OperatingSystem}, {Framework}")]
    public static partial void Started(this ILogger logger, string version, string operatingSystem, string framework);

    [LoggerMessage(Level = LogLevel.Critical, Message = "The application ends with an error")]
    public static partial void ApplicationCrashed(this ILogger logger, Exception? exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unobserved error of a task")]
    public static partial void UnobservedTaskError(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled error")]
    public static partial void UnhandledError(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to open {FolderPath} in Explorer: 0x{Result:X8}")]
    public static partial void OpenInExplorerFailed(this ILogger logger, string folderPath, int result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to open {Target}")]
    public static partial void OpenFailed(this ILogger logger, string target, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to open {FolderPath} in {Program}")]
    public static partial void OpenInProgramFailed(this ILogger logger, string folderPath, string program, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to put git into a job: {ErrorCode}")]
    public static partial void GitJobFailed(this ILogger logger, int errorCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to read the blame")]
    public static partial void ReadBlameFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to get status of {RepositoryPath}")]
    public static partial void GetStatusFailed(this ILogger logger, string repositoryPath, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto fetch failed")]
    public static partial void AutoFetchFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to load the preview")]
    public static partial void LoadPreviewFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to save the results to {FileName}")]
    public static partial void SaveResultsFailed(this ILogger logger, string fileName, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to copy the path")]
    public static partial void CopyPathFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to copy the message")]
    public static partial void CopyMessageFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to read the branches")]
    public static partial void ReadBranchesFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The preview cannot start")]
    public static partial void PreviewStartFailed(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invalid regex pattern: {Pattern}")]
    public static partial void InvalidRegexPattern(this ILogger logger, Exception exception,string pattern);
}
