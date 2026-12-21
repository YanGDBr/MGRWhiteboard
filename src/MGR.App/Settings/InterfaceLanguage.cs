using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;

namespace MGR.App.Settings;

internal static class InterfaceLanguage
{
    internal static readonly string[] Codes = ["auto", "pt-BR", "en", "es", "zh", "hi", "ar", "fr", "ru", "ja", "de"];
    internal static readonly string[] Names = ["Português (Brasil)", "English", "Español", "简体中文", "हिन्दी", "العربية", "Français", "Русский", "日本語", "Deutsch"];

    internal static string Resolve(string choice, CultureInfo? system = null)
    {
        string code = choice == "auto" ? (system ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName : choice;
        return code == "pt" ? "pt-BR" : Codes.Contains(code) && code != "auto" ? code : "en";
    }

    internal static MathNotation NotationFor(AppSettings settings) => settings.Notation != MathNotation.Automatic
        ? settings.Notation : Resolve(settings.Language) switch
        {
            "pt-BR" => MathNotation.Brazilian,
            "fr" or "es" or "ru" or "de" => MathNotation.DecimalComma,
            _ => MathNotation.International,
        };

    private static IResourceProvider? _current;

    internal static void Apply(Window window, string choice)
    {
        string code = Resolve(choice);
        var dictionaries = Application.Current!.Resources.MergedDictionaries;
        // O português continua na base, inclusive para o designer.
        IResourceProvider? next = code == "pt-BR" ? null :
            (IResourceProvider)AvaloniaXamlLoader.Load(new Uri($"avares://MGRWhiteboard/Assets/Strings.{code}.axaml"));
        if (_current is not null)
        {
            dictionaries.Remove(_current);
        }

        if (next is not null)
        {
            dictionaries.Add(next);
        }

        _current = next;
        window.FlowDirection = code == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        if (OperatingSystem.IsWindows())
        {
            FontFamily? font = code switch
            {
                "zh" => new FontFamily("Microsoft YaHei UI, Segoe UI"),
                "ja" => new FontFamily("Yu Gothic UI, Meiryo, Segoe UI"),
                "hi" => new FontFamily("Nirmala UI, Segoe UI"),
                "ar" => new FontFamily("Segoe UI, Tahoma"),
                _ => null,
            };
            if (font is null)
            {
                window.ClearValue(Window.FontFamilyProperty);
            }
            else
            {
                window.FontFamily = font;
            }
        }
    }
}
