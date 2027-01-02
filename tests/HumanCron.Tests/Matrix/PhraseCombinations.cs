namespace HumanCron.Tests.Matrix;

/// <summary>
/// Every interval with every pair of clauses, most of which no target can run. For tests of refusals.
/// </summary>
internal static class PhraseCombinations
{
    public static readonly string[] Intervals =
    [
        "every second", "every 45 seconds", "every 420 seconds", "every minute", "every 5 minutes", "every 45 minutes", "every 90 minutes",
        "every 120 minutes", "every 1000 minutes", "every hour", "every 6 hours", "every 5 hours", "every 16 hours", "every 19 hours", "every 36 hours", "every 168 hours",
        "every 1000 hours", "every day", "every 2 days", "every 14 days", "every 24 days", "every 100 days", "every 1000 days",
        "every week", "every 2 weeks", "every 4 weeks", "every 52 weeks", "every monday", "every month", "every 3 months", "every 5 months",
        "every 10 months", "every 12 months", "every 30 months", "every year", "every 2 years", "every 1000 years"
    ];

    public static readonly string[] Clauses =
    [
        "", "on monday", "on monday,friday", "on weekdays", "at 9am", "at 9:10am", "at 3:50pm", "at minutes 0,30", "between minutes 10 and 20",
        "between 45 and 15 of each hour", "at hours 9,17", "between hours 9 and 17", "between 9am and 5pm", "between 10pm and 6am",
        "between 9am and 9am", "on the 15th", "on the 1st and 31st", "between the 1st and 7th", "between the 25th and 5th", "on last day",
        "on day before last", "on 29th to last day", "on last weekday", "on last friday", "on 5th monday", "on weekday nearest the 31st",
        "on january 1st", "on february 30", "in january", "in january,april", "between june and august", "in year 2027"
    ];

    public static IEnumerable<string> StartingWith(string interval) =>
        Clauses.SelectMany(first => Clauses.Select(second => string.Join(' ', new[] { interval, first, second }.Where(part => part != ""))));
}
