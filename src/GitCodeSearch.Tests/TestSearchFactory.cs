using GitCodeSearch.Factories.Implementations;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;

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
        return new SearchViewModelFactory(() => host, settings ?? new TestSettingsService(), messages, launcher,
            new RepositoryHelper(launcher, messages), TestData.Git);
    }
}
