using System.Reflection;

namespace MGR.Recognition.Tests;

/// <summary>O núcleo não depende de interface.</summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void AssemblyDoesNotReferenceUiLibraries()
    {
        var assembly = Assembly.Load("MGR.Recognition");

        var uiReferences = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.StartsWith("Avalonia", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(uiReferences);
    }
}
