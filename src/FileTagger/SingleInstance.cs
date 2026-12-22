using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace FileTagger;

/// <summary>
/// Gathers the files from Explorer's one-process-per-file launches into one window.
/// The pipe is restricted to the current user and named per logon session.
/// </summary>
internal static class SingleInstance
{
    private static readonly string Id =
        $"FileTagger-{WindowsIdentity.GetCurrent().User?.Value}-{Process.GetCurrentProcess().SessionId}";

    public static string MutexName => @"Local\" + Id;

    public static bool TrySend(IReadOnlyList<string> paths)
    {
        try
        {
            // Let the running window come to the front when it receives our files.
            NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
            using var client = new NamedPipeClientStream(".", Id, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(10_000);
            using var writer = new StreamWriter(client, new UTF8Encoding(false));
            foreach (var p in paths)
                writer.WriteLine(p);
            return true;
        }
        catch (Exception)
        {
            return false; // Caller opens its own window instead.
        }
    }

    /// <summary>Starts a background listener. <paramref name="onPaths"/> runs on a worker thread.</summary>
    public static void Listen(Action<IReadOnlyList<string>> onPaths)
    {
        var thread = new Thread(() =>
        {
            while (true)
            {
                NamedPipeServerStream server;
                try
                {
                    server = new NamedPipeServerStream(Id, PipeDirection.In,
                        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                        PipeOptions.CurrentUserOnly);
                    server.WaitForConnection();
                }
                catch (Exception)
                {
                    Thread.Sleep(250);
                    continue;
                }

                _ = Task.Run(() =>
                {
                    using (server)
                    {
                        try
                        {
                            using var reader = new StreamReader(server, Encoding.UTF8);
                            var list = new List<string>();
                            while (reader.ReadLine() is { } line)
                                if (line.Length > 0)
                                    list.Add(line);
                            onPaths(list);
                        }
                        catch (Exception)
                        {
                            // A client that died mid-send; ignore.
                        }
                    }
                });
            }
        })
        { IsBackground = true, Name = "FileTagger pipe listener" };
        thread.Start();
    }
}
