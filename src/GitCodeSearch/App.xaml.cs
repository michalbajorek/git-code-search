using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace GitCodeSearch;

/// <summary>
/// Interaction logic for App.xaml.
/// </summary>
internal partial class App : Application, IDisposable
{
    private readonly IHost _host;
    private SingleInstance? _singleInstance;

    /// <summary>
    /// Only the first instance loads and saves the settings; a second one would save the defaults over them.
    /// </summary>
    private bool IsFirstInstance => _singleInstance?.IsFirst == true;

    public App()
    {
        _host = CreateHost();
        SetupExceptionHandling();
    }

    private static IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddGitCodeSearchServices();
        return builder.Build();
    }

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

        Log.Start();
        SettingsManager.LoadSettings();
        ThemeManager.Initialize();

        // the main window must be created on the UI thread
        await _host.StartAsync()
            .ConfigureAwait(true);

        ShowMainWindow(background: e.Args.Contains(StartupRegistration.BackgroundArgument) && Settings.Current.RunInBackground);
    }

    protected override void OnExit(ExitEventArgs e)
    { 
        // Task.Run chroni przed zakleszczeniem na wątku UI
        Task.Run(() => _host.StopAsync(TimeSpan.FromSeconds(5)))
            .GetAwaiter()
            .GetResult();

        _host.Dispose();

        base.OnExit(e);

        if (IsFirstInstance)
        {
            SettingsManager.SaveSettings();
        }

        _singleInstance?.Dispose();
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
            Log.Write("Unobserved error of a task", e.Exception);
            e.SetObserved();
        };

        // an error on another thread ends the application, the settings changed since the start are kept at least
        AppDomain.CurrentDomain.UnhandledException += (o, e) =>
        {
            Log.Write("The application ends with an error", e.ExceptionObject as Exception);

            if (IsFirstInstance)
                SettingsManager.SaveSettings();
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
        _host.Dispose();
    }
}
