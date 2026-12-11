using Avalonia.Controls;

namespace MGR.App;

/// <summary>
/// "Marcar assunto": marca a seleção (ou o que está na tela) como um lugar com o nome de um assunto de exatas do
/// ensino médio. Os assuntos marcados aparecem em "Lugares" e na paleta (Ctrl+K), que serve de busca por assunto.
/// </summary>
public partial class MainWindow
{
    /// <summary>Assuntos por matéria (chaves dos textos).</summary>
    private static readonly (string Area, string[] Subjects)[] SubjectCatalog =
    [
        ("Mathematics", ["Numbers", "Algebra", "Functions", "Trigonometry", "PlaneGeometry", "SolidGeometry", "AnalyticGeometry", "Matrices", "Counting", "Statistics", "Finance", "Complex"]),
        ("Physics", ["Kinematics", "Dynamics", "Energy", "Gravitation", "Fluids", "Heat", "Thermodynamics", "Waves", "Optics", "Electrostatics", "Circuits", "Magnetism", "ModernPhysics"]),
        ("Chemistry", ["Matter", "Atoms", "PeriodicTable", "Bonds", "Inorganic", "Stoichiometry", "Solutions", "Thermochemistry", "Kinetics", "Equilibrium", "Electrochemistry", "Radioactivity", "Organic"]),
    ];

    private void SetUpSubjects() => SubjectMenuItem.ItemsSource = SubjectMenus();

    private List<MenuItem> SubjectMenus() =>
        SubjectCatalog
            .Select(area => new MenuItem
            {
                Header = Text($"Diagram.Subject.{area.Area}"),
                ItemsSource = area.Subjects.Select(subject => Item(Text($"Subject.{subject}"), () => MarkSubject(subject))).ToList(),
            })
            .ToList();

    internal MGR.Core.Documents.BoardPlace MarkSubject(string subject) => MarkPlace(Format("Subject.Place", Text($"Subject.{subject}")));
}
