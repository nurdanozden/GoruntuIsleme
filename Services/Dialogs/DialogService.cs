using System.Windows;
using GoruntuIsleme.Services.ImageProcessing.Tools;
using GoruntuIsleme.ViewModels;
using GoruntuIsleme.Views;
using Microsoft.Win32;

namespace GoruntuIsleme.Services.Dialogs;

public sealed class DialogService : IDialogService
{
    private static Window? Owner => Application.Current?.MainWindow;

    public string? ShowOpenFileDialog(string title, string filter, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            InitialDirectory = initialDirectory ?? string.Empty,
            CheckFileExists = true,
            Multiselect = false,
        };

        return Show(dialog) ? dialog.FileName : null;
    }

    public string? ShowSaveFileDialog(string title, string filter, string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = suggestedFileName,
            AddExtension = true,
            OverwritePrompt = true,
        };

        return Show(dialog) ? dialog.FileName : null;
    }

    public void ShowError(string title, string message)
    {
        if (Owner is { } owner)
        {
            MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public bool Confirm(string title, string message)
    {
        var result = Owner is { } owner
            ? MessageBox.Show(owner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes)
            : MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
        return result == MessageBoxResult.Yes;
    }

    public Rgb? PickColor(Rgb initial)
    {
        var viewModel = new PaletteViewModel(initial, isPicker: true);
        return new PaletteWindow { DataContext = viewModel, Owner = Owner }.ShowDialog() == true ? viewModel.Color : null;
    }

    public void ShowPalette() =>
        new PaletteWindow { DataContext = new PaletteViewModel(new Rgb(94, 106, 210), isPicker: false), Owner = Owner }.Show();

    private static bool Show(CommonDialog dialog) =>
        (Owner is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true;
}
