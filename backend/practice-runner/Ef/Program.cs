using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

var output = Console.Out;
Console.SetOut(TextWriter.Null);
var submission = AssemblyLoadContext.Default.LoadFromAssemblyPath(args[0]);
var method = submission.GetType("Solution")?.GetMethod("Load", BindingFlags.Static | BindingFlags.Public);
var results = new List<object>();
foreach (var n in args[1]=="grade" ? new[]{4,16,0,1,53,119} : new[]{4,16})
{
    using var connection = new SqliteConnection("Data Source=:memory:");
    connection.Open();
    var commands=0;
    var options = new DbContextOptionsBuilder<Shop>().UseSqlite(connection)
        .LogTo(_ => commands++, [RelationalEventId.CommandExecuted]).Options;
    var random=new Random(1234+n+int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture));
    var orders=Enumerable.Range(1,n).Select(i=>new Order { Id=10+i*3, Day=random.Next(1,4) }).ToArray();
    var lines=orders.SelectMany((o,i)=>Enumerable.Range(0,i%5).Select(_=>new Line { OrderId=o.Id, Quantity=random.Next(1,8) })).ToArray();
    using(var seed=new Shop(options))
    {
        seed.Database.EnsureCreated();
        seed.Orders.AddRange(orders);
        seed.Lines.AddRange(lines);
        seed.SaveChanges();
    }
    var expected=orders.OrderByDescending(o=>o.Day).ThenBy(o=>o.Id)
        .Select(o=>new Row(o.Id,lines.Where(x=>x.OrderId==o.Id).Sum(x=>x.Quantity))).ToArray();
    using var db=new Shop(options);
    commands=0;
    var rows=method?.Invoke(null,[db]) as Row[];
    results.Add(new { count=n, commands, matches=rows!=null && expected.SequenceEqual(rows) });
}
output.WriteLine(JsonSerializer.Serialize(results));

public sealed record Row(int Id,int Units);
public sealed class Order { public int Id {get;set;} public int Day {get;set;} }
public sealed class Line { public int Id {get;set;} public int OrderId {get;set;} public int Quantity {get;set;} }
public sealed class Shop(DbContextOptions<Shop> options):DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Line> Lines => Set<Line>();
}
