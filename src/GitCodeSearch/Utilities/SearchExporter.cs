using GitCodeSearch.Search.Result;
using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading.Tasks;

namespace GitCodeSearch.Utilities;

internal sealed class SearchExporter(IUserMessages messages, IRemoteRepositoryProvider remoteRepositoryProvider, ILogger<SearchExporter> logger)
{
    /// <summary>
    /// Saves the results as text or, by the extension of the file, as Markdown; tells why when the file cannot be written.
    /// </summary>
    internal async Task SaveAsync(string fileName, string search, string author, IEnumerable<ISearchResult> source)
    {
        try
        {
            // a search may go on meanwhile
            List<ISearchResult> results = [.. source];

            if (string.Equals(Path.GetExtension(fileName), ".md", StringComparison.OrdinalIgnoreCase))
            {
                // true also inside: the outer await would capture no context on the thread pool
                string markdown = await MarkdownExporter.ExportAsync(remoteRepositoryProvider, search, author, results)
                    .ConfigureAwait(true);
                await File.WriteAllTextAsync(fileName, markdown)
                    .ConfigureAwait(true);
            }
            else
            {
                await File.WriteAllLinesAsync(fileName, results.Select(r => r.ToString() ?? string.Empty))
                    .ConfigureAwait(true);
            }
        }
        // any other error (e.g. of git, for the remote links) is reported by the command
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            logger.SaveResultsFailed(fileName, e);
            messages.Warn($"The results could not be saved to {fileName}.\n\n{e.Message}");
        }
    }
}
