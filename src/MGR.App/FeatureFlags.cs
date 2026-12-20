namespace MGR.App;

/// <summary>
/// Recursos desligados da interface sem apagar o código, para poder voltar com eles no futuro.
/// O conteúdo já inserido em lousas antigas continua abrindo normalmente (são formas e textos comuns).
/// </summary>
internal static class FeatureFlags
{
    /// <summary>Desenhos prontos e fichas de consulta (desligados em 20/12/2026: pouco úteis do jeito que estão).</summary>
    public static bool Diagrams => false;

    /// <summary>Modelos de página: folha de exercícios, Cornell e resumo de fórmulas (desligados em 20/12/2026).</summary>
    public static bool PageTemplates => false;
}
