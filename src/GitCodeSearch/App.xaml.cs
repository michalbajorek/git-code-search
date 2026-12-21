using GitCodeSearch.Model;
using GitCodeSearch.Services;
using GitCodeSearch.Utilities;
using GitCodeSearch.ViewModels;
using GitCodeSearch.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace GitCodeSearch;

/// <summary>
/// Interaction logic for App.xaml.
/// </summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "The application object lives as long as the process; its Exit handler disposes the fields.")]
internal partial class App : Application
{
    private readonly IHost host;
    private SingleInstance? singleInstance;

    /// <summary>
    /// Only the first instance loads and saves the settings; a second one would save the defaults over them.
    /// </summary>
    private bool IsFirstInstance => singleInstance?.IsFirst == true;

    public App()
    {
        host = CreateHost();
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

        singleInstance = new SingleInstance();
        if (!singleInstance.IsFirst)
        {
            SingleInstance.BringUpFirst();
            Shutdown();
            return;
        }

        Log.Start();
        SettingsManager.LoadSettings();
        ThemeManager.Initialize();

        // the main window must be created on the UI thread
        await host.StartAsync()
            .ConfigureAwait(true);

        ShowMainWindow(background: e.Args.Contains(StartupRegistration.BackgroundArgument) && Settings.Current.RunInBackground);
    }

    protected override void OnExit(ExitEventArgs e)
    { 
        // Task.Run chroni przed zakleszczeniem na wątku UI
        Task.Run(() => host.StopAsync(TimeSpan.FromSeconds(5)))
            .GetAwaiter()
            .GetResult();

        host.Dispose();

        base.OnExit(e);

        if (IsFirstInstance)
        {
            SettingsManager.SaveSettings();
        }

        singleInstance?.Dispose();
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
        var window = host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;

        if (background)
            window.StartInBackground();
        else
            window.Show();

        singleInstance!.RegisterMainWindowBringUp(window);
    }
}
