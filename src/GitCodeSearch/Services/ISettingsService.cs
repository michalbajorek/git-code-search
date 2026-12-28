using GitCodeSearch.Model;
using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Services;

/// <summary>
/// One settings instance per application. On exit the window is gone, so the caller
/// supplies the message destination for a failed save.
/// </summary>
internal interface ISettingsService
{
    Settings Current { get; }
    void Save(IUserMessages messages);
}
