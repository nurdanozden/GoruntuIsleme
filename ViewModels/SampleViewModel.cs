using System.Windows.Input;

namespace GoruntuIsleme.ViewModels;

/// <summary>"Örnekler" menüsündeki bir görüntü.</summary>
public sealed record SampleViewModel(string Name, ICommand Command);
