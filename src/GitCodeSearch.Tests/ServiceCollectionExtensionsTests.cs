using GitCodeSearch.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GitCodeSearch.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    /// <summary>
    /// A constructor parameter nobody registered would otherwise be found only at the start of the application.
    /// </summary>
    [Fact]
    public void EveryServiceHasItsDependenciesRegistered()
    {
        using var services = new ServiceCollection().AddLogging().AddGitCodeSearchServices()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(services);
    }
}
