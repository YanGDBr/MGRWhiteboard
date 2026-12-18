using MGR.App.Settings;
using MGR.Core.Expressions;

namespace MGR.App.Tests;

/// <summary>Modo de contexto na janela: a matéria escolhida vai para o reconhecimento e fica salva.</summary>
public sealed class ContextModeTests
{
    [Fact]
    public Task ChoosingASubjectReachesTheRecognizerAndIsSaved() =>
        BoardDriver.RunAsync(async board =>
        {
            Assert.Equal(Subject.General, board.Window.Settings.RecognitionOptions.Subject);

            board.Window.ChooseSubject(Subject.Chemistry);

            Assert.Equal(Subject.Chemistry, board.Window.Settings.Subject);
            Assert.Equal(Subject.Chemistry, board.Window.Recognition.Recognizer.Options.Subject);
            await Task.CompletedTask;
        });

    [Fact]
    public void UnknownSubjectInTheFileFallsBackToGeneral()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{ "subject": 42 }""");
            Assert.Equal(Subject.General, AppSettingsStore.Load(path).Subject);
            AppSettingsStore.Save(AppSettings.Default with { Subject = Subject.Physics }, path);
            Assert.Equal(Subject.Physics, AppSettingsStore.Load(path).Subject);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
