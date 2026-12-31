using GitCodeSearch.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace GitCodeSearch.Factories.Implementations;

internal sealed class SettingsViewModelFactory(IServiceProvider serviceProvider) : ISettingsViewModelFactory
{
    public SettingsViewModel Create()
    {
        return serviceProvider.GetRequiredService<SettingsViewModel>();
    }
}
