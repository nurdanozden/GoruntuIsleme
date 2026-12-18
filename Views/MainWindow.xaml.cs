using System.Windows;
using GoruntuIsleme.ViewModels;

namespace GoruntuIsleme.Views;

public partial class MainWindow : Window
{
    private GridLength _histogramHeight = new(216);

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (ViewModel is { } viewModel)
            {
                viewModel.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(MainViewModel.IsHistogramVisible))
                    {
                        ShowHistogram(viewModel.IsHistogramVisible);
                    }
                };
            }
        };
    }

    private void ShowHistogram(bool visible)
    {
        if (!visible)
        {
            _histogramHeight = HistogramRow.Height;
        }
        HistogramRow.MinHeight = visible ? 140 : 0;
        HistogramRow.Height = visible ? _histogramHeight : new GridLength(0);
        HistogramPanel.Visibility = HistogramSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSampleChosen(object sender, RoutedEventArgs e) => SamplesPopup.IsOpen = false;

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
