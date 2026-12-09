using System;
using System.Windows;
using System.Windows.Threading;

namespace BloodborneTrainer;

public partial class App : Application
{
    private Action? _cleanupAction;

    public void RegisterCleanup(Action cleanupAction)
    {
        _cleanupAction = cleanupAction;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Exit += (_, _) => RunCleanup();
        SessionEnding += (_, _) => RunCleanup();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RunCleanup();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => RunCleanup();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        RunCleanup();
    }

    private void RunCleanup()
    {
        try
        {
            _cleanupAction?.Invoke();
        }
        catch
        {
            // Ignore cleanup errors on emergency shutdown
        }
    }
}
