using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Tests;

internal sealed class TestSettingsService(Settings? settings = null) : ISettingsService
{
    public Settings Current { get; } = settings ?? new Settings();
    public int Saves { get; private set; }

    public void Save(IUserMessages messages) => Saves++;
}
