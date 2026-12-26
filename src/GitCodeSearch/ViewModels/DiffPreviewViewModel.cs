using GitCodeSearch.Converters;
using GitCodeSearch.Search.Result;

namespace GitCodeSearch.ViewModels;

internal class DiffPreviewViewModel(CodeHistorySearchResult searchResult, string original, string modified) : PreviewViewModelBase
{
    public CodeHistorySearchResult SearchResult { get; } = searchResult;
    public string Original { get; } = original;
    public string Modified { get; } = modified;

    public override string FileName => SearchResult.ShortPath;
    public override string Details => $"{SearchResult.Hash}  {SearchResult.Message}  {DirectoryNameConverter.GetDirectory(SearchResult.Path)}";
    public override string Title => $"{SearchResult.Hash}  {SearchResult.Path}  {SearchResult.Message}";
}
