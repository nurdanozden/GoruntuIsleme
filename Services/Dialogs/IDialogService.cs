using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.Dialogs;

/// <summary>
/// ViewModel'in doğrudan pencere/iletişim kutusu sınıflarına bağımlı olmaması için soyutlama.
/// </summary>
public interface IDialogService
{
    /// <param name="initialDirectory">Açılışta gösterilecek klasör; null ise Windows son kullanılanı açar.</param>
    string? ShowOpenFileDialog(string title, string filter, string? initialDirectory = null);

    string? ShowSaveFileDialog(string title, string filter, string suggestedFileName);

    void ShowError(string title, string message);

    /// <summary>Evet / Hayır sorusu sorar; Evet seçilirse true.</summary>
    bool Confirm(string title, string message);

    /// <summary>Renk paletini seçim için açar; vazgeçilirse null.</summary>
    Rgb? PickColor(Rgb initial);

    /// <summary>Renk paletini bağımsız bir araç olarak açar.</summary>
    void ShowPalette();
}
