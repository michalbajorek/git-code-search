using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Text;

namespace GitCodeSearch.Services
{
    internal static class ServiceCollectionExtensions
    {
        extension(IServiceCollection services)
        {
            public IServiceCollection AddGitCodeSearchServices()
            {
                services.AddSingleton<MainWindow>();
                services.AddSingleton<MainViewModel>();
                services.AddTransient<IUserMessages, MessageBoxes>();
                return services;
            }
        }
    }
}
