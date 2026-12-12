using Sensei.LocalAgent.Cli;
using Sensei.LocalAgent.Core;
using Sensei.LocalAgent.Windows;
using Sensei.LocalAgent.Sync;
using System.Text;

namespace Sensei.LocalAgent.Cli;

internal static class AgentEntryPoint
{
    public static async Task<int> Main(string[] args)
    {
if (args.Length == 0 || args.Contains("--help") || args[0] == "help")
{
    Console.WriteLine(CliApp.Help);
    return 0;
}
if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
{
    Console.Error.WriteLine("unsupported_storage_platform");
    return 2;
}
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
try
{
    var actual = args.ToList();
    var stateRoot = OperatingSystem.IsLinux()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "sensei-agent")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sensei++", "LocalAgent");
    var index = actual.IndexOf("--state-dir");
    if (index >= 0)
    {
        if (index + 1 >= actual.Count) throw new AgentException("state_directory_required");
        stateRoot = Path.GetFullPath(actual[index + 1]);
        actual.RemoveRange(index, 2);
    }
    // Protected state must never be inside a Git repository.
    var ancestor = new DirectoryInfo(stateRoot);
    while (ancestor is not null)
    {
        if (File.Exists(Path.Combine(ancestor.FullName, ".git")) || Directory.Exists(Path.Combine(ancestor.FullName, ".git")))
            throw new AgentException("state_directory_inside_repository");
        ancestor = ancestor.Parent;
    }
    var initialize = actual is ["linux-init"];
    using var linux = OperatingSystem.IsLinux() ? LinuxContentProtector.Open(stateRoot, initialize) : null;
    if (initialize)
    {
        if (linux is null) throw new AgentException("linux_required");
        Console.WriteLine("Linux local storage initialized.");
        return 0;
    }
    var store = new FileAgentStore(stateRoot, linux is null ? new WindowsContentProtector() : linux);
    var submissions = new SubmissionService( new SyncStore(store, stateRoot), new AgentConnection());
    var workSession = new SubmissionService(new SyncStore(store, stateRoot, work: true), new AgentConnection(work: true));
    if (actual.FirstOrDefault() is "work-auth" or "work-model")
    {
        var work = new SubmissionService(new SyncStore(store, stateRoot, work: true), new AgentConnection(work: true));
        if (actual[0] == "work-auth") await new SyncCommands(work, Console.Out).Run(new[] { "auth" }.Concat(actual.Skip(1)).ToArray(), cancel.Token);
        else await WorkModelCommands.Run(actual.ToArray(), store, work, Console.Out, cancel.Token);
        return 0;
    }
    if (actual.FirstOrDefault() == "work-knowledge")
    {
        await WorkKnowledgeCommands.Run(actual.ToArray(), store, submissions, Console.Out, cancel.Token);
        return 0;
    }
    if (actual.FirstOrDefault() == "review-rules-demo")
    {
        await ReviewRulesDemo.Run(actual.ToArray(), store, Console.Out, cancel.Token);
        return 0;
    }
    if (actual.FirstOrDefault() == "review-rules-demo-provide")
    {
        await ReviewRulesDemo.Provide(actual.ToArray(), store, Console.Out, cancel.Token);
        return 0;
    }
    if (actual.Count == 3 && actual[0] == "retire-learning-history")
    {
        // One-time data cleanup. Do not expose quiz contents, settings or credentials.
        using var manifest = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(actual[1], cancel.Token));
        var retired = manifest.RootElement.GetProperty("retiredConceptIds").EnumerateArray().Select(x => x.GetGuid()).ToArray();
        var removed = new CodeQuizService(store, submissions).RetireConcepts(retired, actual[2]);
        Console.WriteLine($"Removed {removed} retired local code-check sessions.");
        return 0;
    }
    if (actual.FirstOrDefault() == "ui")
    {
        await LocalAgentWebHost.RunCommand(actual.Skip(1).ToArray(), store, submissions, cancel.Token, workSession);
        return 0;
    }
    if (actual.Count == 1 && actual[0] == "bridge")
    {
        // Console.In is a synchronized TextReader on Windows; chunked ReadAsync can
        // block on a partial final buffer. The wire is UTF-8, independent of the OEM
        // console code page, and must acknowledge requests without waiting for EOF.
        using var wireInput = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        using var wireOutput = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        await new IdeBridge(store, submissions, wireInput, wireOutput, workSession).Run(cancel.Token);
        return 0;
    }
    return await new CliApp(submissions, Console.Out).Run(actual.ToArray(), cancel.Token);
}
catch (OperationCanceledException) { return 0; }
catch (Exception ex) when (ex is WorkModelException or AgentException or IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or ArgumentException or System.Text.Json.JsonException or TransportException or HttpRequestException or OpenIddict.Abstractions.OpenIddictExceptions.ProtocolException)
{
    Console.Error.WriteLine(ex is WorkModelException work ? work.Code : ex is AgentException a ? a.Code : "agent_operation_failed");
    return 2;
}
    }
}
