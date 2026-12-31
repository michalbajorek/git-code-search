using GitCodeSearch.Factories.Implementations;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace GitCodeSearch.Tests;

internal static class TestSearchFactory
{
    private sealed class PreviewHost : IPreviewHost
    {
        public PreviewViewModel? FilePreview => null;
        public bool IsPreviewVisible => false;
        public void ShowPreview(PreviewViewModelBase? preview, bool reveal) { }
    }

    public static SearchViewModelFactory Create(TestSettingsService? settings = null, RecordedMessages? messages = null,
        RecordedLauncher? launcher = null, IPreviewHost? host = null)
    {
        host ??= new PreviewHost();
        messages ??= new RecordedMessages();
        launcher ??= new RecordedLauncher();
        settings ??= new TestSettingsService();
        var repositoryHelper = new RepositoryHelper(launcher, messages);
        return new SearchViewModelFactory(() => host, NullLogger<PreviewViewModel>.Instance, settings, messages, repositoryHelper,
            TestData.RemoteRepositoryProvider, TestData.FileContentProvider, TestData.BlameProvider, TestData.Git,
            new ResultActions(NullLogger<ResultActions>.Instance, settings, messages, launcher, repositoryHelper, TestData.RemoteRepositoryProvider),
            new SearchExporter(messages, TestData.RemoteRepositoryProvider, NullLogger<SearchExporter>.Instance));
    }
}
