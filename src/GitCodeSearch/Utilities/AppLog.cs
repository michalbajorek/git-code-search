using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.IO;

namespace GitCodeSearch.Utilities;

/// <summary>
/// The loggers of the static classes and of the objects which the host does not create. Nothing is logged
/// before <see cref="Use"/>, so the tests do not write into the log of the user.
/// </summary>
internal static class AppLog
{
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitCodeSearch", "log.txt");

    private static volatile ILoggerFactory _factory = NullLoggerFactory.Instance;

    public static void Use(ILoggerFactory factory) => _factory = factory;

    /// <summary>
    /// To be called before the host is disposed: its factory creates no loggers after that.
    /// </summary>
    public static void Stop() => _factory = NullLoggerFactory.Instance;

    public static ILogger For<T>() => For(typeof(T));

    public static ILogger For(Type type) => _factory.CreateLogger(type);
}
