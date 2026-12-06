using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

var output = Console.Out;
Console.SetOut(TextWriter.Null);
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(args[0]);
var configure = assembly.GetType("Solution")?.GetMethod("Configure", BindingFlags.Static | BindingFlags.Public) ?? throw new InvalidOperationException("Solution.Configure missing");
var services = new ServiceCollection();
configure.Invoke(null, [services]);
using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
var processor = provider.GetRequiredService<IProcessor>();
var singleton = ReferenceEquals(processor, provider.GetRequiredService<IProcessor>());
var count = int.Parse(args[2]);
var disposedBeforeReturn = true;
var caught = false;
if (args[1] == "failure")
{
    WorkUnit.ThrowNext = true;
    try { processor.Run(); } catch (InvalidOperationException) { caught = true; }
    disposedBeforeReturn &= WorkUnit.Created.All(x => x.Disposed);
}
if (args[1] == "parallel") Parallel.For(0, count, _ => processor.Run());
else for (var i=0; i<count; i++) { processor.Run(); disposedBeforeReturn &= WorkUnit.Created.All(x=>x.Disposed); }
var records = WorkUnit.Created.Select(x=>new { x.Id, x.Calls, x.Disposed }).ToArray();
output.WriteLine(JsonSerializer.Serialize(new { singleton, disposedBeforeReturn, caught, records }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
