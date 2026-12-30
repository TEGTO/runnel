using System.IO.Pipes;
using System.Text;

namespace Runnel.App;

// Git and SSH can only ask through a program. They start Runnel with the question, and that copy passes it on to the window that started Git.
internal static class Questions
{
    // Has the name of the pipe.
    public const string Variable = "RUNNEL_QUESTIONS";
    private const int MaxAtOnce = 8;
    private static readonly TimeSpan ConnectTime = TimeSpan.FromSeconds(3);

    // For the copy that Git has started: the answer goes to its output. Returns its exit code; anything but 0 means that there is no answer.
    public static int Pass(string address, string question)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", address, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(ConnectTime);
            using var writer = new BinaryWriter(pipe, Encoding.UTF8, leaveOpen: true);
            writer.Write(question);
            writer.Flush();
            using var reader = new BinaryReader(pipe, Encoding.UTF8, leaveOpen: true);
            if (!reader.ReadBoolean())
            {
                return 1;
            }

            using var output = Console.OpenStandardOutput();
            output.Write(Encoding.UTF8.GetBytes(reader.ReadString() + '\n'));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    // For the window, until it is cancelled. Null as an answer refuses it.
    public static async Task ListenAsync(string address, Func<string, Task<string?>> ask, CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(address, PipeDirection.InOut, MaxAtOnce, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(cancel);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException)
            {
                await pipe.DisposeAsync();
                continue;
            }

            _ = AnswerAsync(pipe, ask);
        }
    }

    private static async Task AnswerAsync(NamedPipeServerStream pipe, Func<string, Task<string?>> ask)
    {
        await using (pipe)
        {
            try
            {
                using var reader = new BinaryReader(pipe, Encoding.UTF8, leaveOpen: true);
                var answer = await ask(await Task.Run(reader.ReadString));
                await using var writer = new BinaryWriter(pipe, Encoding.UTF8, leaveOpen: true);
                writer.Write(answer != null);
                writer.Write(answer ?? string.Empty);
                writer.Flush();
                pipe.WaitForPipeDrain();
            }
            catch (IOException)
            {
                // Git was stopped in the meantime.
            }
        }
    }
}