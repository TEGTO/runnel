using Microsoft.Win32.SafeHandles;
using System.Collections;
using System.ComponentModel;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;

namespace Runnel.Native;

// A console program without a console. System.Diagnostics.Process can only hide the console, and Windows starts
// a second process for a hidden one: about 25 ms more for every Git command.
internal sealed unsafe class ChildProcess : IDisposable
{
    private const uint Forever = uint.MaxValue;

    private readonly HANDLE _process;

    private ChildProcess(HANDLE process, HANDLE input, HANDLE output, HANDLE error)
    {
        _process = process;
        Input = new FileStream(new SafeFileHandle(input, true), FileAccess.Write, bufferSize: 0);
        Output = new FileStream(new SafeFileHandle(output, true), FileAccess.Read, bufferSize: 0);
        Error = new FileStream(new SafeFileHandle(error, true), FileAccess.Read, bufferSize: 0);
    }

    // The program waits for more until this is closed.
    public Stream Input { get; }

    public Stream Output { get; }

    public Stream Error { get; }

    // Throws Win32Exception.
    public static ChildProcess Start(string file, IEnumerable<string> arguments, string folder, string environment)
    {
        var (inputRead, inputWrite) = CreatePipe();
        var (outputRead, outputWrite) = CreatePipe();
        var (errorRead, errorWrite) = CreatePipe();
        try
        {
            return new ChildProcess(Create(file, CommandLine([file, .. arguments]), folder, environment, [inputRead, outputWrite, errorWrite]), inputWrite, outputRead, errorRead);
        }
        catch
        {
            Close(inputWrite, outputRead, errorRead);
            throw;
        }
        finally
        {
            // The program has its own copies; its output would never end while these are open.
            Close(inputRead, outputWrite, errorWrite);
        }
    }

    // The variables of this process with some replaced, in the form Windows wants.
    public static string Environment(params (string Name, string Value)[] replaced)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry variable in System.Environment.GetEnvironmentVariables())
        {
            variables[(string)variable.Key] = (string)variable.Value!;
        }

        foreach (var (name, value) in replaced)
        {
            variables[name] = value;
        }

        return string.Concat(variables.Select(v => $"{v.Key}={v.Value}\0")) + '\0';
    }

    // The way programs split it again: backslashes count only in front of a quote.
    public static string CommandLine(IEnumerable<string> arguments)
    {
        var line = new StringBuilder();
        foreach (var argument in arguments)
        {
            _ = line.Append(line.Length == 0 ? "\"" : " \"");
            var backslashes = 0;
            foreach (var letter in argument)
            {
                if (letter == '"')
                {
                    _ = line.Append('\\', backslashes + 1);
                }

                backslashes = letter == '\\' ? backslashes + 1 : 0;
                _ = line.Append(letter);
            }

            _ = line.Append('\\', backslashes).Append('"');
        }

        return line.ToString();
    }

    public int WaitForExit()
    {
        _ = PInvoke.WaitForSingleObject(_process, Forever);
        uint code;
        _ = PInvoke.GetExitCodeProcess(_process, &code);
        return (int)code;
    }

    // Does nothing once it has ended.
    public void Stop() => PInvoke.TerminateProcess(_process, 1);

    public void Dispose()
    {
        Input.Dispose();
        Output.Dispose();
        Error.Dispose();
        Close(_process);
    }

    private static void Close(params ReadOnlySpan<HANDLE> handles)
    {
        foreach (var handle in handles)
        {
            _ = PInvoke.CloseHandle(handle);
        }
    }

    private static (HANDLE Read, HANDLE Write) CreatePipe()
    {
        HANDLE read, write;
        var inherited = new SECURITY_ATTRIBUTES { nLength = (uint)sizeof(SECURITY_ATTRIBUTES), bInheritHandle = true };
        return PInvoke.CreatePipe(&read, &write, &inherited, 0) ? (read, write) : throw new Win32Exception();
    }

    private static HANDLE Create(string file, string commandLine, string folder, string environment, HANDLE[] standard)
    {
        nuint size = 0;
        _ = PInvoke.InitializeProcThreadAttributeList(default, 1, 0, &size);
        var memory = stackalloc byte[(int)size];
        var attributes = new LPPROC_THREAD_ATTRIBUTE_LIST(memory);
        if (!PInvoke.InitializeProcThreadAttributeList(attributes, 1, 0, &size))
        {
            throw new Win32Exception();
        }

        // Windows may write into the command line.
        var writable = (commandLine + '\0').ToCharArray();
        fixed (HANDLE* inherited = standard)
        fixed (char* program = file, line = writable, start = folder, variables = environment)
        {
            try
            {
                // Only these. A command running at the same time would otherwise get this one's pipe too, and its end would never be seen.
                if (!PInvoke.UpdateProcThreadAttribute(attributes, 0, PInvoke.PROC_THREAD_ATTRIBUTE_HANDLE_LIST, inherited, (nuint)(standard.Length * sizeof(HANDLE)), null, (nuint*)null))
                {
                    throw new Win32Exception();
                }

                var startup = new STARTUPINFOEXW { lpAttributeList = attributes };
                startup.StartupInfo.cb = (uint)sizeof(STARTUPINFOEXW);
                startup.StartupInfo.dwFlags = STARTUPINFOW_FLAGS.STARTF_USESTDHANDLES;
                (startup.StartupInfo.hStdInput, startup.StartupInfo.hStdOutput, startup.StartupInfo.hStdError) = (inherited[0], inherited[1], inherited[2]);
                PROCESS_INFORMATION started;
                var flags = PROCESS_CREATION_FLAGS.DETACHED_PROCESS | PROCESS_CREATION_FLAGS.CREATE_UNICODE_ENVIRONMENT | PROCESS_CREATION_FLAGS.EXTENDED_STARTUPINFO_PRESENT;
                if (!PInvoke.CreateProcess(program, line, null, null, true, flags, variables, start, &startup.StartupInfo, &started))
                {
                    throw new Win32Exception();
                }

                Close(started.hThread);
                return started.hProcess;
            }
            finally
            {
                PInvoke.DeleteProcThreadAttributeList(attributes);
            }
        }
    }
}