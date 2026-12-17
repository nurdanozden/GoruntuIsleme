using System.Windows;
using GoruntuIsleme.ViewModels;

namespace GoruntuIsleme.Views;

/// <summary>
/// Code-behind yalnızca saf görünüm olaylarını (sürükle-bırak) ViewModel'e iletir; iş mantığı içermez.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = TryGetDroppedImagePath(e, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (ViewModel is { } viewModel && TryGetDroppedImagePath(e, out var path))
        {
            e.Handled = true;
            await viewModel.LoadImageFromPathAsync(path);
        }
    }

    private bool TryGetDroppedImagePath(DragEventArgs e, out string path)
    {
        path = string.Empty;
        if (ViewModel is not { IsBusy: false } viewModel ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files)
        {
            return false;
        }

        path = files[0];
        return viewModel.CanOpenFile(path);
    }
}
