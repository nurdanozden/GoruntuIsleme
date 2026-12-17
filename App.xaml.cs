using System.Windows;
using System.Windows.Threading;
using GoruntuIsleme.Services.Dialogs;
using GoruntuIsleme.Services.ImageProcessing;
using GoruntuIsleme.Services.IO;
using GoruntuIsleme.ViewModels;
using GoruntuIsleme.Views;

namespace GoruntuIsleme;

/// <summary>
/// Uygulama giriş noktası ve bağımlılıkların bir araya getirildiği yer (composition root).
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var viewModel = new MainViewModel(
            new ImageProcessorService(),
            new ImageFileService(),
            new DialogService());

        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Show();

        // "Birlikte aç" veya exe üzerine dosya sürükleme desteği
        if (e.Args.Length > 0 && viewModel.CanOpenFile(e.Args[0]))
        {
            _ = viewModel.LoadImageFromPathAsync(e.Args[0]);
        }
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Beklenmeyen bir hata oluştu:\n\n{e.Exception.Message}",
            "Görüntü İşleme",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
