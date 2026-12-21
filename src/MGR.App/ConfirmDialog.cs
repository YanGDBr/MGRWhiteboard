using Avalonia.Controls;

namespace MGR.App;

/// <summary>O fechamento sem escolha, inclusive por Alt+F4, equivale a cancelar.</summary>
public enum UnsavedChoice
{
    Cancel,
    Save,
    Discard,
}

public sealed partial class ConfirmDialog : Window
{
    public ConfirmDialog()
    {
        InitializeComponent();
        SaveButton.Click += (_, _) => Close(UnsavedChoice.Save);
        DiscardButton.Click += (_, _) => Close(UnsavedChoice.Discard);
        CancelButton.Click += (_, _) => Close(UnsavedChoice.Cancel);
        CloseButton.Click += (_, _) => Close(UnsavedChoice.Cancel);
    }
}
