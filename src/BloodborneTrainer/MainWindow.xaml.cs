using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using BloodborneTrainer.ViewModels;

namespace BloodborneTrainer;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        (Application.Current as App)?.RegisterCleanup(EnsureCleanedUp);

        SourceInitialized += MainWindow_SourceInitialized;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _vm.RegisterHotkeys(hwnd);
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        EnsureCleanedUp();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        EnsureCleanedUp();
    }

    public void EnsureCleanedUp()
    {
        _vm.Dispose();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
