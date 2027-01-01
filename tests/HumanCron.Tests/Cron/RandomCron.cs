using HumanCron.Cron;

namespace HumanCron.Tests.Cron;

/// <summary>
/// Random cron text in the forms that a scheduler knows, and some that it does not. Uses no code of the library.
/// </summary>
internal static class RandomCron
{
    private static readonly string[] Months = ["jan", "FEB", "Mar", "apr", "MAY", "jun", "jul", "AUG", "sep", "oct", "nov", "DEC"];
    private static readonly string[] Weekdays = ["sun", "MON", "Tue", "wed", "THU", "fri", "Sat"];

    public static string Create(Random random, CronDialect dialect)
    {
        var isQuartz = dialect == CronDialect.Quartz;
        var seconds = random.Next(6) == 0 ? Field(random, 0, 59, []) : "0";
        var minutes = random.Next(3) == 0 ? "0" : Field(random, 0, 59, []);
        var hours = random.Next(4) == 0 ? $"{random.Next(24)}" : Field(random, 0, 23, []);
        var dates = random.Next(2) == 0 ? "*" : dialect.HasSpecialDays && random.Next(3) == 0 ? SpecialDate(random, isQuartz) : Field(random, 1, 31, []);
        var months = random.Next(2) == 0 ? "*" : Field(random, 1, 12, Months);
        var weekdays = random.Next(5) switch
        {
            < 3 when dates != "*" => "*",
            0 or 3 when dialect.HasSpecialDays => SpecialWeekday(random, isQuartz ? 1 : 0),
            _ => Field(random, isQuartz ? 1 : 0, isQuartz ? 7 : 6, Weekdays)
        };
        if (isQuartz)
        {
            (dates, weekdays) = weekdays == "*" ? (dates, "?") : dates == "*" ? ("?", weekdays) : (dates, weekdays);
        }

        var days = $"{dates} {months} {weekdays}";
        return dialect.Seconds == SecondsField.None || (dialect == CronDialect.Hangfire && seconds == "0")
            ? $"{minutes} {hours} {days}"
            : $"{seconds} {minutes} {hours} {days}{(isQuartz && random.Next(8) == 0 ? " 2028" : "")}";
    }

    private static string Field(Random random, int min, int max, string[] names) => random.Next(9) switch
    {
        0 or 1 => "*",
        2 => $"*/{random.Next(1, max + 3)}",
        3 or 4 => string.Join(',', Enumerable.Range(0, random.Next(2, 5)).Select(_ => Value(random, min, max, names))),
        5 or 6 => $"{Range(random, min, max, names)}{(random.Next(2) == 0 ? $"/{random.Next(1, 8)}" : "")}",
        7 => random.Next(3) == 0 ? $"{Value(random, min, max, names)}/{random.Next(1, 20)}" : Value(random, min, max, names),
        _ => $"{Range(random, min, max, names)},{Value(random, min, max, names)}"
    };

    private static string Range(Random random, int min, int max, string[] names) =>
        $"{Value(random, min, max, names)}-{Value(random, min, max, names)}";

    private static string Value(Random random, int min, int max, string[] names)
    {
        var value = random.Next(min, max + 1);
        return names.Length > 0 && random.Next(2) == 0 ? names[value - min] : $"{value}";
    }

    private static string SpecialDate(Random random, bool inLists) => random.Next(inLists ? 6 : 4) switch
    {
        0 => "L",
        1 => $"L-{random.Next(0, 31)}",
        2 => "LW",
        3 => $"{random.Next(1, 32)}W",
        4 => $"{random.Next(1, 32)},L",
        _ => $"{random.Next(1, 32)}W,{random.Next(1, 32)},L-{random.Next(5)}"
    };

    private static string SpecialWeekday(Random random, int first)
    {
        var day = Value(random, first, first + 6, Weekdays);
        return random.Next(2) == 0 ? $"{day}L" : $"{day}#{random.Next(1, 6)}";
    }
}
