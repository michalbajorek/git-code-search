using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

namespace GitCodeSearch;

/// <summary>
/// Interaction logic for App.xaml.
/// </summary>
internal partial class App : Application, IDisposable
{
    private readonly IHost _host;
    private readonly ILogger _logger;
    private ISettingsService? _settings;
    private SingleInstance? _singleInstance;

    /// <summary>
    /// Only the first instance loads and saves the settings; a second one would save the defaults over them.
    /// </summary>
    private bool IsFirstInstance => _singleInstance?.IsFirst == true;

    public App()
    {
        _host = CreateHost();
        _logger = _host.Services.GetRequiredService<ILogger<App>>();
        AppLog.Use(_host.Services.GetRequiredService<ILoggerFactory>());
        SetupExceptionHandling();
    }

    internal static IServiceProvider Services
        => Current is App app ? app._host.Services : throw new InvalidOperationException("The application is not running.");

    override protected async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new SingleInstance();
        if (!_singleInstance.IsFirst)
        {
            SingleInstance.BringUpFirst();
            Shutdown();
            return;
        }

        _logger.Started(AppVersion.Current, RuntimeInformation.OSDescription, RuntimeInformation.FrameworkDescription);
        // an error waits in the message bar until the window is shown
        _settings = _host.Services.GetRequiredService<ISettingsService>();
        ThemeManager.Initialize(_settings.Current);

        // the main window must be created on the UI thread
        await _host.StartAsync()
            .ConfigureAwait(true);

        ShowMainWindow(background: e.Args.Contains(StartupRegistration.BackgroundArgument) && _settings.Current.RunInBackground);
    }

    protected override void OnExit(ExitEventArgs e)
    { 
        // Task.Run chroni przed zakleszczeniem na wątku UI
        Task.Run(() => _host.StopAsync(TimeSpan.FromSeconds(5)))
            .GetAwaiter()
            .GetResult();

        AppLog.Stop();
        _host.Dispose();

        base.OnExit(e);

        if (IsFirstInstance)
        {
            // the window with the message bar is closed
            _settings?.Save(new MessageBoxes());
        }

        _singleInstance?.Dispose();
    }

    private static IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.AddGitCodeSearchLogging();
        builder.Services.AddGitCodeSearchServices();
        return builder.Build();
    }

    private void SetupExceptionHandling()
    {
        DispatcherUnhandledException += (o, e) =>
        {
            ErrorReporter.Report(e.Exception);
            e.Handled = true;
        };

        // found late by the garbage collector, long after the action failed, so only logged; Forget reports the tasks started without waiting
        TaskScheduler.UnobservedTaskException += (o, e) =>
        {
            _logger.UnobservedTaskError(e.Exception);
            e.SetObserved();
        };

        // an error on another thread ends the application, the settings changed since the start are kept at least
        AppDomain.CurrentDomain.UnhandledException += (o, e) =>
        {
            _logger.ApplicationCrashed(e.ExceptionObject as Exception);

            if (IsFirstInstance)
                _settings?.Save(new MessageBoxes());
        };
    }

    private void ShowMainWindow(bool background)
    {
        var window = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;

        if (background)
            window.StartInBackground();
        else
            window.Show();

        _singleInstance!.RegisterMainWindowBringUp(window);
    }

    public void Dispose()
    {
        _singleInstance?.Dispose();
        AppLog.Stop();
        _host.Dispose();
    }
}
