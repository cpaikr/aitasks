using System.Text;
using Aitasks.Core;

const string Usage = """
    Usage: aitasks --json

    Prints what the aitasks tray panel shows, as JSON: the memory, CPU and unused
    time of the applications chosen there. The tray app must be running.
    """;

if (args is ["--help" or "-h"])
{
    Console.WriteLine(Usage);
    return 0;
}
if (args is not ["--json"])
{
    Console.Error.WriteLine(Usage);
    return 2;
}

try
{
    if (!EventWaitHandle.TryOpenExisting(AgentPipe.InstanceName, out var instance))
        return Fail("The aitasks tray app is not running. Start it to collect figures.");
    instance.Dispose();

    if (await AgentPipe.ReadAsync(AgentPipe.Name) is not { } json)
        return Fail("The aitasks tray app cannot read figures from Windows at the moment.");

    if (Console.IsOutputRedirected)
    {
        // Programs expect UTF-8, whatever the console is set to.
        await using var output = Console.OpenStandardOutput();
        await output.WriteAsync(json);
    }
    else
    {
        Console.WriteLine(Encoding.UTF8.GetString(json));
    }
    return 0;
}
catch (TimeoutException)
{
    return Fail("The aitasks tray app did not answer. If it was updated, exit it and start it again.");
}
catch (UnauthorizedAccessException)
{
    return Fail("The aitasks tray app runs as another user or with administrator rights that this command lacks, or the reverse.");
}
catch (IOException e)
{
    return Fail($"The connection to the aitasks tray app failed: {e.Message}");
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}
