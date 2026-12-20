namespace Sensei.Modules.Learning.Application;

public static class ReservationPolicy
{
    public sealed record Trial(int Seconds, string Initial, string[] Trace, int Bookings, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var policy = (source ?? "").Split('|');
        if (policy.Length != 5 || policy.Any(a => a is not ("same" or "new" or "get" or "return" or "stop")))
            throw new ArgumentException("invalid_retry_policy");

        Trial Simulate(int age, string initial)
        {
            var trace = new List<string> { "POST → timeout" };
            var actual = initial;
            var bookings = initial == "confirmed" ? 1 : 0;
            var observed = "";
            var received = false;
            for (int step = 0; step < 5; step++)
            {
                var action = policy[observed switch { "pending"=>2, "confirmed"=>3, "absent"=>4, _=>age<600 ? 0 : 1 }];
                if (action is "return" or "stop")
                {
                    received = action == "return" && observed == "confirmed";
                    trace.Add(received ? "return 201" : action == "stop" ? "stop" : "return ?");
                    break;
                }
                if (action == "get")
                {
                    observed = actual;
                    trace.Add("GET → "+observed);
                }
                else
                {
                    var create = action == "new" || age >= 600 || actual == "absent";
                    if (create) bookings++;
                    observed = create ? "confirmed" : actual;
                    trace.Add("POST "+(action == "same" ? "K1" : "K2")+" → "+(create ? "201" : actual == "pending" ? "202" : "200"));
                    if (observed == "confirmed") received = true;
                }
                if (actual == "pending") { actual = "confirmed"; bookings++; trace.Add("commit K1"); }
                if (received) break;
            }
            if (actual == "pending") bookings++;
            return new(age, initial, trace.ToArray(), bookings, received && bookings == 1);
        }
        var times = assess ? new[]{ 1,599,600,601,1200 } : new[]{ 60,1200 };
        return (from time in times from state in new[]{"confirmed","pending","absent"} select Simulate(time,state)).ToArray();
    }
}
