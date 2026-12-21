using System.IO.Pipes;
using System.Text;

using Avalonia.Threading;

using MGR.Core.Persistence;

namespace MGR.App;

/// <summary>Uma janela por usuário. O Explorer entrega o caminho à janela que já tem a biblioteca aberta.</summary>
internal sealed class DesktopInstance : IDisposable
{
    private const int MaxBytes = 131072;
    private readonly string _name = $"MGRWhiteboard-{Environment.UserName}";
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _stop = new();

    public DesktopInstance()
    {
        _mutex = new Mutex(false, _name, out bool created);
        IsPrimary = created;
    }

    public bool IsPrimary { get; }

    internal static string? BoardPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(BoardFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public void Forward(string? argument)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(10000);
            byte[] bytes = Encoding.UTF8.GetBytes(BoardPath(argument) ?? string.Empty);
            pipe.Write(BitConverter.GetBytes(bytes.Length));
            pipe.Write(bytes);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // Não iniciar outra janela que possa escrever sobre a recuperação da primeira.
            CrashReport.Log(ex);
        }
    }

    public void Listen(MainWindow window)
    {
        var token = _stop.Token;
        _ = Task.Run(() => ReceiveAsync(window, token), token);
    }

    private async Task ReceiveAsync(MainWindow window, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(_name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
                deadline.CancelAfter(TimeSpan.FromSeconds(3));
                byte[] header = new byte[sizeof(int)];
                await pipe.ReadExactlyAsync(header, deadline.Token);
                int length = BitConverter.ToInt32(header);
                if (length is < 0 or > MaxBytes)
                {
                    continue;
                }

                byte[] bytes = new byte[length];
                await pipe.ReadExactlyAsync(bytes, deadline.Token);
                string? path = BoardPath(Encoding.UTF8.GetString(bytes));
                Dispatcher.UIThread.Post(() => window.ReceiveBoard(path));
            }
            catch (OperationCanceledException)
            {
                // Encerramento ou cliente interrompido no meio de um pedido.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                CrashReport.Log(ex);
                if (!stop.IsCancellationRequested)
                {
                    await Task.Delay(500, CancellationToken.None);
                }
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
        _mutex.Dispose();
    }
}
