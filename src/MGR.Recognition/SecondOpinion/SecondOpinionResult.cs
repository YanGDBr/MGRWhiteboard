namespace MGR.Recognition.SecondOpinion;

/// <summary>Leitura do modelo, com os tokens gerados e a soma das log-probabilidades, incluindo a do fim quando emitido.</summary>
public sealed record SecondOpinionResult(string Latex, double Score, IReadOnlyList<string> Tokens)
{
    internal static SecondOpinionResult Empty { get; } = new(string.Empty, 0, Array.Empty<string>());
}