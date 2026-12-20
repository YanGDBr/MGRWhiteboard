using Avalonia.Controls;

using MGR.Core.Expressions;

namespace MGR.App;

/// <summary>
/// Modo de contexto: o botão no começo da barra de baixo mostra a matéria ativa e troca entre Geral, Matemática, Física e Química. A escolha
/// fica nas preferências e vale para tudo o que for escrito, em qualquer lousa.
/// </summary>
public partial class MainWindow
{
    private MenuFlyout SubjectFlyout => (MenuFlyout)ContextButton.Flyout!;

    private void SetUpContextMode()
    {
        foreach (Subject subject in Enum.GetValues<Subject>())
        {
            var item = new MenuItem { Header = Text($"ContextMode.{subject}"), ToggleType = MenuItemToggleType.Radio, GroupName = "ContextMode", Tag = subject };
            item.Click += (_, _) => ChooseSubject(subject);
            SubjectFlyout.Items.Add(item);
        }

        UpdateContextButton();
    }

    /// <summary>Troca a matéria. O que já foi convertido não muda; o que está sendo lido é lido de novo.</summary>
    internal void ChooseSubject(Subject subject)
    {
        if (_settings.Subject == subject)
        {
            return;
        }

        UpdateSettings(_settings with { Subject = subject });
        StatusText.Text = Format("ContextMode.Changed", Text($"ContextMode.{subject}"));
    }

    private void UpdateContextButton()
    {
        if (ContextText is null)
        {
            return;
        }

        ContextText.Text = Text($"ContextMode.{_settings.Subject}");
        foreach (MenuItem item in SubjectFlyout.Items.OfType<MenuItem>())
        {
            item.IsChecked = item.Tag is Subject s && s == _settings.Subject;
        }
    }
}
