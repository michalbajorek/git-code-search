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
        return new SearchViewModelFactory(() => host, settings, messages, repositoryHelper, TestData.Git,
            new ResultActions(settings, messages, launcher, repositoryHelper),
            new SearchExporter(messages, NullLogger<SearchExporter>.Instance));
    }
}
