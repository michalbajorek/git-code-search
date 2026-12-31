using GitCodeSearch.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace GitCodeSearch.Factories.Implementations;

internal sealed class SettingsViewModelFactory(IServiceProvider serviceProvider) : ISettingsViewModelFactory
{
    public SettingsViewModel Create()
    {
        // not registered as a service: the container would keep each disposable view model until the application ends
        return ActivatorUtilities.CreateInstance<SettingsViewModel>(serviceProvider);
    }
}
