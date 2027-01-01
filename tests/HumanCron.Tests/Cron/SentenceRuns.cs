using System.Globalization;
using System.Text.RegularExpressions;

namespace HumanCron.Tests.Cron;

/// <summary>
/// When a schedule runs according to the sentence that describes it. Reads only the words, and uses no code of the library, so that a sentence
/// that is not true cannot hide here. Throws for a sentence that it does not know.
/// </summary>
/// <param name="Dates">The dates of 28 years, or of the year it names</param>
/// <param name="Times">The times on each of them</param>
internal sealed partial record SentenceRuns(IReadOnlyList<DateOnly> Dates, IReadOnlyList<TimeOnly> Times)
{
    private const string Time = "[0-9]{1,2}(?::[0-9]{2}){0,2}[ap]m";
    private const string Window = $"from {Time} to {Time}";
    private const string Numbers = "[0-9]+(?: to [0-9]+)?(?:(?:, | and )[0-9]+(?: to [0-9]+)?)*";
    private const string TimesText =
        $"at {Time}(?:(?:, | and ){Time})*" +
        $"|(?:every(?: [0-9]+)? (?:second|minute|hour)s?(?: in minutes? {Numbers})?|at (?:minute [0-9]+ and second [0-9]+|minutes? {Numbers}|seconds? {Numbers} of (?:every minute|minutes? {Numbers})))" +
        $"(?: of every hour)?(?: {Window}(?:(?:, | and ){Window})*)?";

    private static readonly string[] Months = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames[..12];

    /// <summary>
    /// "every 2 weeks on Friday at 5pm", counted from its first run: the days as if it ran every week, and of those the ones in every second week
    /// </summary>
    /// <param name="sentence">The words</param>
    /// <param name="first">The date of the first run</param>
    /// <param name="weekStart">
    /// The day on which the sentence says that weeks start. Otherwise it is the first weekday it names, because those of one week are named in order.
    /// </param>
    public static SentenceRuns ReadCounted(string sentence, DateOnly first, DayOfWeek? weekStart = null)
    {
        weekStart ??= Regex.Match(sentence, "(?:Mon|Tues|Wednes|Thurs|Fri|Satur|Sun)day") is { Success: true } named ? Enum.Parse<DayOfWeek>(named.Value) : DayOfWeek.Sunday;
        var start = Regex.Match(sentence, "^(?<times>.*, )?every (?<count>[0-9]+ )?(?<unit>day|week|month|year)s?");
        var count = start.Groups["count"].Success ? int.Parse(start.Groups["count"].Value) : 1;
        var unit = start.Groups["unit"].Value;
        var rest = sentence[start.Length..];

        // ", but only on the 15th of the month" and " on the 15th of the month" name the days in the same way
        rest = Regex.Replace(rest, "(.*), but only( on .+)$", "$2$1").Replace("of the month", "of every month");
        rest = Regex.Replace(rest, "^ on each ", " every ");
        rest = Regex.Replace(rest, "^ on ((?:(?:, | and )?(?:Mon|Tues|Wednes|Thurs|Fri|Satur|Sun)day)+|Monday to Friday)", " every $1");
        var all = Read((start.Groups["times"].Value + (Regex.IsMatch(rest, "^ (?:on|every) ") ? rest[1..] : $"every day{rest}")).Trim(), first.Year);
        return all with { Dates = all.Dates.Where(date => date >= first && Counts(date)).ToList() };

        bool Counts(DateOnly date) => unit switch
        {
            "day" => (date.DayNumber - first.DayNumber) % count == 0,
            "week" => (StartOfWeek(date) - StartOfWeek(first)) / 7 % count == 0,
            "month" => ((date.Year - first.Year) * 12 + date.Month - first.Month) % count == 0,
            _ => (date.Year - first.Year) % count == 0
        };

        int StartOfWeek(DateOnly date) => date.DayNumber - (date.DayOfWeek - weekStart.Value + 7) % 7;
    }

    public static SentenceRuns Read(string sentence, int firstYear = 2000)
    {
        var first = TimesFirst().Match(sentence);
        var timesText = first.Success ? first.Groups["times"].Value : TimesInside().Match(sentence) is { Success: true } inside ? inside.Groups["times"].Value : "at 12am";
        var daysText = first.Success ? first.Groups["days"].Value : TimesInside().Replace(sentence, "", 1);

        return new SentenceRuns(
            (daysText == "" ? "every day" : daysText).Split(" and also ").SelectMany(text => ReadDates(text, firstYear)).Distinct().Order().ToList(),
            ReadTimes(timesText).Distinct().Order().ToList());
    }

    private static IEnumerable<DateOnly> ReadDates(string text, int firstYear)
    {
        var year = Regex.Match(text, " in ([0-9]{4})");
        var years = year.Success ? [int.Parse(year.Groups[1].Value)] : Enumerable.Range(firstYear, 28);
        text = text.Replace(year.Success ? year.Value : "\0", "");

        // "but only when that is the 1st to 7th" names another rule for the same days
        var limit = Regex.Match(text, ", but only when that is (?:a )?(.+)$");
        text = text.Replace(limit.Success ? limit.Value : "\0", "");
        var onlyOn = Regex.Match(text, ", and only on (.+)$");
        text = text.Replace(onlyOn.Success ? onlyOn.Value : "\0", "");
        var inShorterMonths = text.Contains(", or the last one of a shorter month");
        text = Regex.Replace(text, ", or the last one of a shorter month|, where (?:these dates exist|that day exists)|that has one|^every year ", "").Trim();

        var months = Months.Where(month => Regex.IsMatch(text, $@"\b{month}\b")).ToList();
        text = months.Count == 0 ? text : Regex.Replace(text, $"(?: (?:in|of))? (?:{string.Join('|', Months)})(?:(?:, | and )(?:{string.Join('|', Months)}))*", "").Trim();
        text = Regex.Replace(text, " of every month$", "");

        return from eachYear in years
            from month in Enumerable.Range(1, 12)
            where months.Count == 0 || months.Contains(Months[month - 1])
            let days = ReadDays(text, eachYear, month) is { Count: > 0 } || !inShorterMonths ? ReadDays(text, eachYear, month) : ReadDays("on the last day from Monday to Friday", eachYear, month)
            let limits = limit.Success ? ReadDays(limit.Groups[1].Value.StartsWith("the ") ? $"on {limit.Groups[1].Value}" : $"every {limit.Groups[1].Value.Replace(" or ", " and ")}", eachYear, month) : days
            let weekdays = onlyOn.Success ? ReadDays($"every {onlyOn.Groups[1].Value}", eachYear, month) : days
            from day in days.Intersect(limits).Intersect(weekdays)
            select new DateOnly(eachYear, month, day);
    }

    private static IReadOnlyList<int> ReadDays(string text, int year, int month)
    {
        var all = Enumerable.Range(1, DateTime.DaysInMonth(year, month)).ToList();
        if (text == "every day")
        {
            return all;
        }

        if (Regex.Match(text, "^every ([0-9]+) days(?: until the ([0-9]+)..)?, starting again on the ([0-9]+).. of each month$") is { Success: true } step)
        {
            var start = int.Parse(step.Groups[3].Value);
            var last = step.Groups[2].Success ? int.Parse(step.Groups[2].Value) : 31;
            return all.Where(day => day >= start && day <= last && (day - start) % int.Parse(step.Groups[1].Value) == 0).ToList();
        }

        if (Regex.Match(text, "^every (.+) that falls on the (.+)$") is { Success: true } both)
        {
            return ReadDays($"every {both.Groups[1].Value}", year, month).Intersect(ReadNumbers(both.Groups[2].Value)).ToList();
        }

        if (text.StartsWith("every "))
        {
            return all.Where(day => ReadWeekdays(text["every ".Length..]).Contains(Weekday(day))).ToList();
        }

        // "on January 31" has lost its month above
        var named = Regex.Replace(text, "^on (?:the )?", "");
        return Regex.Split(named, " and (?=the )").SelectMany(part => ReadNamed(part.Replace("the ", ""))).ToList();

        DayOfWeek Weekday(int day) => new DateOnly(year, month, day).DayOfWeek;

        IEnumerable<int> ReadNamed(string name)
        {
            var workdays = all.Where(day => Weekday(day) is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
            if (Regex.Match(name, "^((?:[1-5]..(?:, | and )?)+) ([A-Z].+)$") is { Success: true } nth)
            {
                return ReadWeekdays(nth.Groups[2].Value).SelectMany(weekday =>
                    ReadNumbers(nth.Groups[1].Value).SelectMany(number => all.Where(day => Weekday(day) == weekday).Skip(number - 1).Take(1)));
            }

            return name switch
            {
                "last day" => [all[^1]],
                "last day from Monday to Friday" => [workdays[^1]],
                "first day from Monday to Friday" => [workdays[0]],
                _ when Regex.Match(name, "^([0-9]+).. to last day$") is { Success: true } back => all.Where(day => all[^1] - day + 1 == int.Parse(back.Groups[1].Value)),
                _ when Regex.Match(name, "^day from Monday to Friday nearest ([0-9]+)..$") is { Success: true } nearest =>
                    all.Contains(int.Parse(nearest.Groups[1].Value)) ? [workdays.MinBy(day => Math.Abs(day - int.Parse(nearest.Groups[1].Value)))] : [],
                _ when name.StartsWith("last ") => [all.Last(day => Weekday(day) == Enum.Parse<DayOfWeek>(name["last ".Length..]))],
                _ => ReadNumbers(name).Where(all.Contains)
            };
        }
    }

    private static IReadOnlyList<DayOfWeek> ReadWeekdays(string text) => text == "Monday to Friday"
        ? [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday]
        : text.Split([", ", " and "], StringSplitOptions.None).Select(Enum.Parse<DayOfWeek>).ToList();

    /// <summary>
    /// "1st, 3rd and 10th to 15th"
    /// </summary>
    private static IReadOnlyList<int> ReadNumbers(string text) => text.Split([", ", " and "], StringSplitOptions.None)
        .Select(part => part.Split(" to ").Select(number => int.Parse(Regex.Replace(number, "st|nd|rd|th", ""))).ToList())
        .SelectMany(ends => Enumerable.Range(ends[0], ends[^1] - ends[0] + 1)).ToList();

    private static IReadOnlyList<TimeOnly> ReadTimes(string text)
    {
        if (Regex.IsMatch(text, $"^at {Time}"))
        {
            return text["at ".Length..].Split([", ", " and "], StringSplitOptions.None).Select(ReadTime).ToList();
        }

        var windows = Regex.Matches(text, $"from ({Time}) to ({Time})").Select(match => new[] { ReadTime(match.Groups[1].Value), ReadTime(match.Groups[2].Value) }).ToList();
        text = Regex.Replace(text, $" {Window}(?:(?:, | and ){Window})*", "").Replace(" of every hour", "");
        return (windows.Count == 0 ? [[TimeOnly.MinValue, new TimeOnly(23, 59, 59)]] : windows).SelectMany(ends => InWindow(text, ends[0], ends[1])).ToList();
    }

    private static IEnumerable<TimeOnly> InWindow(string text, TimeOnly start, TimeOnly end)
    {
        if (Regex.Match(text, "^every(?: ([0-9]+))? (second|minute|hour)s?(?: in minutes? (.+))?$") is { Success: true } every)
        {
            var length = (every.Groups[1].Success ? int.Parse(every.Groups[1].Value) : 1) * every.Groups[2].Value switch { "second" => 1, "minute" => 60, _ => 3600 };
            var seconds = (int)(end - start).TotalSeconds;
            var inMinutes = every.Groups[3].Success ? ReadNumbers(every.Groups[3].Value) : null;
            return Enumerable.Range(0, seconds / length + 1).Select(index => start.Add(TimeSpan.FromSeconds(index * length)))
                .Where(time => inMinutes is null || inMinutes.Contains(time.Minute));
        }

        // "at minutes 0 and 30", "at seconds 0 and 45 of every minute", "at minute 5 and second 15"
        var minutes = Regex.Match(text, "minutes? ([0-9].*?)(?: and second|$)") is { Success: true } minute ? ReadNumbers(minute.Groups[1].Value) : Enumerable.Range(0, 60);
        var atSeconds = Regex.Match(text, "seconds? ([0-9].*?)(?: of|$)") is { Success: true } second ? ReadNumbers(second.Groups[1].Value) : [0];
        return from hour in Enumerable.Range(0, 24)
            from eachMinute in minutes
            from eachSecond in atSeconds
            let time = new TimeOnly(hour, eachMinute, eachSecond)
            where time >= start && time <= end || (start > end && (time >= start || time <= end))
            select time;
    }

    private static TimeOnly ReadTime(string text) =>
        TimeOnly.ParseExact(text.ToUpperInvariant(), ["htt", "h:mmtt", "h:mm:sstt"], CultureInfo.InvariantCulture, DateTimeStyles.None);

    [GeneratedRegex($"^(?<times>{TimesText})(?:, (?<days>.*))?$")]
    private static partial Regex TimesFirst();

    /// <summary>In the middle, after the days: "every Monday at 9am"</summary>
    [GeneratedRegex($" (?<times>at {Time}(?:(?:, | and ){Time})*|every(?: [0-9]+)? hours?(?: {Window})?)(?=,|$)")]
    private static partial Regex TimesInside();
}
