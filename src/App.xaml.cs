using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using LiveRomaji.Models;

namespace LiveRomaji;

public partial class App : Application
{
    private static Mutex? _mutex;
    private bool _errorShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, @"Local\LiveRomaji.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("LiveRomaji is already running.", "LiveRomaji", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        AppSettings.Load();
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            File.AppendAllText(Path.Combine(AppSettings.DataDir, "error.log"), $"[{DateTime.Now:u}]\n{e.Exception}\n\n");
        }
        catch { }
        if (!_errorShown)
        {
            _errorShown = true;
            MessageBox.Show($"{e.Exception.GetType().Name}: {e.Exception.Message}\n\nApp kept running. Details: %APPDATA%\\LiveRomaji\\error.log",
                "LiveRomaji", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppSettings.Save();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}