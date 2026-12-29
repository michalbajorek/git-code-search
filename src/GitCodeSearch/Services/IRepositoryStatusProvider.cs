using GitCodeSearch.Model;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Services;

internal interface IRepositoryStatusProvider
{
    Task<RepositoryStatus?> GetStatusAsync(Repository repository, CancellationToken token = default);
}
