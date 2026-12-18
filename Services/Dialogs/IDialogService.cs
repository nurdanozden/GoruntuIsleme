using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.Dialogs;

public interface IDialogService
{
    string? ShowOpenFileDialog(string title, string filter, string? initialDirectory = null);

    string? ShowSaveFileDialog(string title, string filter, string suggestedFileName);

    void ShowError(string title, string message);

    bool Confirm(string title, string message);

    Rgb? PickColor(Rgb initial);

    void ShowPalette();
}
