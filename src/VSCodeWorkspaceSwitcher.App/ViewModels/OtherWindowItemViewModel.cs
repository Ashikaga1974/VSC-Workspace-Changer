using System.Windows.Input;
using VSCodeWorkspaceSwitcher.App.Mvvm;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>
/// An open VSCode window that belongs to no listed workspace (loose folder/unknown project). Shows the
/// project/folder name and activates the associated window on click.
/// </summary>
public sealed class OtherWindowItemViewModel : ObservableObject
{
    private bool _isForeground;

    /// <summary>Creates the item from folder name and window handle; the click calls <paramref name="activate"/>.</summary>
    public OtherWindowItemViewModel(string title, IntPtr handle, Action<IntPtr> activate)
    {
        Title = title;
        Handle = handle;
        ActivateCommand = new RelayCommand(() => activate(handle));
    }

    /// <summary>Project/folder name (rootName) of the instance.</summary>
    public string Title { get; }

    /// <summary>Window handle (HWND) of the instance; used for matching when updating the active state.</summary>
    public IntPtr Handle { get; }

    /// <summary>Whether this foreign window is currently the Windows foreground window (blue highlight).</summary>
    public bool IsForeground
    {
        get => _isForeground;
        set => SetProperty(ref _isForeground, value);
    }

    /// <summary>Brings the associated window to the foreground.</summary>
    public ICommand ActivateCommand { get; }
}
