namespace Sensei.PracticeLab;

static class Messaging
{
    public static Output Run(Solution solution, Mission mission, int seed)
    {
        var routes = solution.Edges!.ToDictionary(e => (e.From, e.Port), e => e.To);
        var scheduler = new Scheduler();
        var events = scheduler.Events;
        var rng = new Random(seed);
        var workload = mission.Operations.OrderBy(_ => rng.Next()).ToArray();
        var failureId = workload.First(o => o.Type == mission.Failure.Type).Id;
        var before = (seed & 1) == mission.Failure.BeforeParity;
        var roles = mission.Roles;
        var effects = new Dictionary<string, List<(string Node, string Kind)>>();
        var store = new HashSet<string>(StringComparer.Ordinal);
        var received = new HashSet<string>(StringComparer.Ordinal);
        var queue = scheduler.Deliveries;
        var rules = solution.Rules!;

        void Record(Operation op, int attempt, string from, string to, string kind, string detail, int rule = -1, string port = "") =>
            scheduler.Record(op.Id, attempt, from, to, kind, detail, rule, port, op.Type);
        string? Route(Operation op, int delivery, string from, string port, string expected, string kind, string detail, int rule = -1) {
            if (!routes.TryGetValue((from, port), out var target)) {
                Record(op, delivery, from, "", "disconnect", $"Выход {port} не подключён.", rule, port);
                return null;
            }
            if (target != expected && mission.Nodes.Any(n => n.Id == target && n.Role == "relay"))
            {
                Record(op, delivery, from, target, kind, "Операция передана обменнику.", rule, port);
                from = target;
                port = "out";
                if (!routes.TryGetValue((from, port), out target) || target == from)
                {
                    Record(op, delivery, from, "", "disconnect", "Нет выхода из обменника.", rule, port);
                    return null;
                }
            }
            if (target != expected)
                Record(op, delivery, from, target, "disconnect", $"Выход {port} ведёт не к тому узлу.", rule, port);
            else Record(op, delivery, from, target, kind, detail, rule, port);
            return target;
        }
        void ObserveEffect(Operation op, int attempt, string target, string effect, int rule) {
            if (!effects.TryGetValue(op.Id, out var rows)) effects.Add(op.Id, rows = []);
            rows.Add((target, effect));
            var correct = target == op.Destination && effect == op.Type;
            Record(op, attempt, roles.Handler, target, rows.Count > 1 ? "duplicate" : "effect",
                !correct ? "Операция применена не по назначению." : rows.Count > 1 ? "Бизнес-эффект повторился." : "Бизнес-эффект сохранён.", rule);
        }
        foreach (var op in workload)
            if (Route(op, 0, roles.Source, "out", roles.Broker, "publish", "Операция опубликована.") == roles.Broker)
                queue.Enqueue((op, 1));

        while (queue.TryDequeue(out var pending)) {
            var (op, attempt) = pending;
            var ack = false;
            var failure = attempt == 1 && op.Id == failureId;
            if (Route(op, attempt, roles.Broker, "out", roles.Handler, "delivery", "Брокер доставил сообщение.") != roles.Handler) continue;
            for (int index = 0; index < rules.Length; index++) {
                var rule = rules[index];
                if (rule.Condition != "always" && rule.Condition != op.Type) continue;
                Record(op, attempt, roles.Handler, roles.Handler, "rule", $"Сработало правило {index + 1}.", index);
                switch (rule.Action) {
                    case "ack":
                        if (Route(op, attempt, roles.Handler, "ack", roles.Broker, "ack", "Брокер принял ACK.", index) == roles.Broker)
                            ack = true;
                        continue;
                    case "write":
                    case "atomic":
                    case "upsert":
                    case "send":
                        if (failure && before) {
                            Record(op, attempt, roles.Handler, roles.Handler, "crash", "Потребитель остановился до записи.", index);
                            goto FinishDelivery;
                        }
                        var action = rule.Action;
                        var effect = action == "send" ? roles.NoticeType : roles.WriteType;
                        var port = action == "send" ? roles.NoticePort : roles.WritePort;
                        var expected = action == "send" ? roles.Mail : roles.Ledger;
                        if (action == "atomic" && store.Contains(op.Id)) {
                            Record(op, attempt, roles.Handler, roles.Handler, "ignored", "Обработчик уже сохранил операцию с этим ID.", index);
                        } else if (Route(op, attempt, roles.Handler, port, expected, "rule", "Запрос направлен получателю.", index) is string target) {
                            if (action == "upsert" && target == roles.Ledger && !received.Add(op.Id))
                                Record(op, attempt, target, target, "ignored", "Получатель уже применил операцию с этим ID.", index);
                            else {
                                ObserveEffect(op, attempt, target, effect, index);
                                if (action == "atomic" && target == roles.Ledger) store.Add(op.Id);
                            }
                        }
                        if (failure && !before) {
                            Record(op, attempt, roles.Handler, roles.Handler, "crash", "Потребитель остановился после действия; дальнейшие правила не выполнены.", index);
                            goto FinishDelivery;
                        }
                        break;
                }
            }
        FinishDelivery:
            if (!ack && attempt < mission.Failure.DeliveryLimit) {
                Record(op, attempt, roles.Broker, roles.Handler, "retry", "Подтверждения нет: брокер запланировал повторную доставку.");
                queue.Enqueue((op, attempt + 1));
            }
        }

        return Assessment.Evaluate(workload, effects, events, mission.Assertions, seed);
    }
}
