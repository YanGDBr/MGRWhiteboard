using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace MGR.App;

/// <summary>Resposta à pergunta sobre alterações não salvas.</summary>
public enum UnsavedChoice
{
    Save,
    Discard,
    Cancel,
}

/// <summary>Diálogo "Salvar as alterações?" com Salvar, Não salvar e Cancelar.</summary>
public sealed class ConfirmDialog : Window
{
    public ConfirmDialog(string message, string save, string discard, string cancel)
    {
        Title = "MGRWhiteboard";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var saveButton = new Button { Content = save, Classes = { "accent" } };
        var discardButton = new Button { Content = discard };
        var cancelButton = new Button { Content = cancel, IsCancel = true };
        saveButton.Click += (_, _) => Close(UnsavedChoice.Save);
        discardButton.Click += (_, _) => Close(UnsavedChoice.Discard);
        cancelButton.Click += (_, _) => Close(UnsavedChoice.Cancel);

        // Mesmo visual das outras janelas do redesign: fundo da página e a mensagem em destaque.
        Bind(BackgroundProperty, this.GetResourceObservable("Page.Background"));
        Content = new StackPanel
        {
            Margin = new Thickness(22, 20),
            Spacing = 18,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 14 },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { saveButton, discardButton, cancelButton },
                },
            },
        };
    }
}
