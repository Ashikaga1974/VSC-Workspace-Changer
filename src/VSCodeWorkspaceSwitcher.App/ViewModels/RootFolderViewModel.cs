using System.IO;
using System.Windows.Input;
using VSCodeWorkspaceSwitcher.App.Mvvm;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>
/// A single scan root directory in the settings dialog, including existence check and remove command.
/// </summary>
public sealed class RootFolderViewModel : ObservableObject
{
    /// <summary>Creates the entry for the given path.</summary>
    public RootFolderViewModel(string path, Action<RootFolderViewModel> onRemove)
    {
        Path = path;
        RemoveCommand = new RelayCommand(() => onRemove(this));
    }

    /// <summary>Path of the root directory.</summary>
    public string Path { get; }

    /// <summary>Whether the folder exists (for the hint in the dialog).</summary>
    public bool Exists => Directory.Exists(Path);

    /// <summary>Removes this entry from the list.</summary>
    public ICommand RemoveCommand { get; }
}
