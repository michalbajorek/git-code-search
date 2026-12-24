using GitCodeSearch.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GitCodeSearch.Services;

internal static class LoggingBuilderExtensions
{
    private const long MaxLogLength = 1024 * 1024;

    extension(ILoggingBuilder logging)
    {
        /// <summary>
        /// Logs into the file and the debugger only. The default providers of the host would also write
        /// into the Windows event log, and the log can hold paths of repositories and searched text.
        /// </summary>
        public ILoggingBuilder AddGitCodeSearchLogging()
        {
            logging.ClearProviders();
            logging.AddDebug();
            logging.Services.AddSingleton<ILoggerProvider>(_ => new FileLoggerProvider(new LogFile(AppLog.FilePath, MaxLogLength)));

            // the host reports its own start and stop
            logging.AddFilter("Microsoft", LogLevel.Warning);
            return logging;
        }
    }
}
