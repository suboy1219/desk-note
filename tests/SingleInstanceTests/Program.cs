using System.Diagnostics;
using DeskNote;

if (args.Length > 0)
{
    using var child = new SingleInstance(args[1]);
    switch (args[0])
    {
        case "secondary":
            if (child.IsFirstInstance) return 1;
            child.RequestActivation();
            return 0;
        case "primary":
            return child.IsFirstInstance ? 0 : 1;
        case "crash":
            if (!child.IsFirstInstance) return 1;
            Console.WriteLine("ready");
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
            return 1;
    }

    return 1;
}

var name = @"Local\DeskNote.SingleInstanceTests." + Guid.NewGuid().ToString("N");
using (var first = new SingleInstance(name))
{
    Check(first.IsFirstInstance, "first process acquires the instance lock");
    RunChild("secondary", name);
    using var activated = new ManualResetEventSlim();
    first.ListenForActivation(new SynchronizationContext(), activated.Set);
    Check(activated.Wait(TimeSpan.FromSeconds(5)), "launch during startup is retained until the listener is ready");
    activated.Reset();
    RunChild("secondary", name);
    Check(activated.Wait(TimeSpan.FromSeconds(5)), "a second process exits and signals the existing instance");
}
RunChild("primary", name);
Console.WriteLine("PASS: the app can restart after a normal exit");

// Keep another handle alive while killing the owner to exercise abandoned-mutex recovery.
using (var crashed = StartChild("crash", name))
{
    var ready = crashed.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
    Check(ready == "ready", "crash test owns the instance lock");
    using var retained = Mutex.OpenExisting(name);
    crashed.Kill();
    Check(crashed.WaitForExit(5000), "crashed process terminates");
    using var recovered = new SingleInstance(name);
    Check(recovered.IsFirstInstance, "the app can restart after a crash with an abandoned mutex");
}

Console.WriteLine("Single-instance process checks passed.");
return 0;

static Process StartChild(string mode, string name)
{
    var start = new ProcessStartInfo(Environment.ProcessPath!)
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        CreateNoWindow = true,
    };
    start.ArgumentList.Add(mode);
    start.ArgumentList.Add(name);
    return Process.Start(start)!;
}

static void RunChild(string mode, string name)
{
    using var process = StartChild(mode, name);
    if (!process.WaitForExit(5000))
    {
        process.Kill();
        throw new Exception("Child process timed out: " + mode);
    }

    Check(process.ExitCode == 0, "child process: " + mode);
}

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS: " + message);
}
