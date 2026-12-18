using System.Windows.Input;

namespace GoruntuIsleme.ViewModels;

public sealed record SampleViewModel(string Name, ICommand Command);
