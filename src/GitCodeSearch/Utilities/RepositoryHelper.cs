using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.ViewModels;

namespace GitCodeSearch.Utilities;

internal interface IRepositoryHelper
{
    /// <summary>
    /// Opens the page in the browser, or tells why there is none.
    /// </summary>
    void OpenRemoteUrl(string? url, Repository repository);
}

internal class RepositoryHelper(IShellLauncher shellLauncher, IUserMessages messages) : IRepositoryHelper
{
    public void OpenRemoteUrl(string? url, Repository repository)
    {
        if (url == null)
        {
            messages.Inform($"The remote of {repository.Name} has no web page: it is missing or it is a local path.");
            return;
        }
        shellLauncher.OpenUrlInDefaultBrowser(url);
    }
}
