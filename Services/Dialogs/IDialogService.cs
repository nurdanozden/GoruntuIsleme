namespace GoruntuIsleme.Services.Dialogs;

/// <summary>
/// ViewModel'in doğrudan pencere/iletişim kutusu sınıflarına bağımlı olmaması için soyutlama.
/// </summary>
public interface IDialogService
{
    string? ShowOpenFileDialog(string title, string filter);

    string? ShowSaveFileDialog(string title, string filter, string suggestedFileName);

    void ShowError(string title, string message);

    /// <summary>Evet / Hayır sorusu sorar; Evet seçilirse true.</summary>
    bool Confirm(string title, string message);
}
