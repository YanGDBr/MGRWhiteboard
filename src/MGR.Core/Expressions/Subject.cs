namespace MGR.Core.Expressions;

/// <summary>
/// Matéria do modo de contexto: enquanto estiver ativada, a leitura da escrita pende para os símbolos dela, sem
/// impedir de escrever outra coisa. Geral é o comportamento de sempre.
/// </summary>
public enum Subject
{
    General,
    Mathematics,
    Physics,
    Chemistry,
}
