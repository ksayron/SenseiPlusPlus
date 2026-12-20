namespace Sensei.Modules.Learning.Application;

public static class EfOrders
{
    public const string Starter = """
using Microsoft.EntityFrameworkCore;

public static class Solution
{
    // Shop : DbContext
    // db.Orders : DbSet<Order>   Order(int Id, int Day)
    // db.Lines  : DbSet<Line>    Line(int Id, int OrderId, int Quantity)
    // public record Row(int Id, int Units);
    public static Row[] Load(Shop db)
    {
        var orders = db.Orders.OrderByDescending(o => o.Day)
            .ThenBy(o => o.Id).ToList();
        return orders.Select(o => new Row(o.Id,
            db.Lines.Where(l => l.OrderId == o.Id)
                .Sum(l => l.Quantity))).ToArray();
    }
}
""";
    public const string Reference = """
public static class Solution
{
    public static Row[] Load(Shop db) =>
        db.Orders.OrderByDescending(o => o.Day).ThenBy(o => o.Id)
            .Select(o => new Row(o.Id, db.Lines
                .Where(l => l.OrderId == o.Id)
                .Sum(l => (int?)l.Quantity) ?? 0))
            .ToArray();
}
""";
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru,string en)=>locale=="ru"?ru:en;
        return new("ef-orders",2,"orders-1","efcore-additions-n-plus-one",
            L("EF Core: заказы без N+1","EF Core: orders without N+1"),
            L("Сократите число запросов в C# без потери заказов. Проверка на SQLite.","Reduce C# query count without losing orders. Tested on SQLite."),
            "lab",null,[],[],
            [new("count","choice","learning",L("Сколько запросов?","Count the commands"),
             L("Один SELECT загрузил 8 заказов в список. Затем для каждого заказа отдельно вызвали db.Lines.Where(...).Sum(...). Сколько команд ушло в базу?",
               "One SELECT fetched 8 orders into a list. Then db.Lines.Where(...).Sum(...) ran once per order. How many commands reached the database?"),
             [new("one","1"),new("eight","8"),new("nine","9")],"nine",
             L("Учтите чтение списка.","Include the initial list read."),
             L("Один запрос списка плюс восемь независимых агрегатов.","One list query plus eight separate aggregates.")),
             new("orders-query","code","transfer",L("Сводка заказов","Order summary"),
             L("Исправьте Solution.Load. На каждый заказ верните Row(Id, сумма Quantity), включая пустые с нулём. Сортировка: Day по убыванию, при равенстве Id по возрастанию. Не более двух SQL-команд через переданный Shop независимо от размера списка. Только чтение через LINQ. Проба: 4 и 16 заказов; при сдаче также пустой и большие наборы.",
             "Fix Solution.Load. Return one Row(Id, sum of Quantity) per order, including empty orders with zero. Sort by Day descending, then Id ascending. At most two SQL commands through the supplied Shop regardless of order count. Read-only LINQ. Preview: 4 and 16 orders; grading also includes empty and larger sets."),
             [],"pass",L("Где заканчивается IQueryable и начинается перебор в памяти?","Where does IQueryable end and in-memory iteration begin?"),Reference)]);
    }
}