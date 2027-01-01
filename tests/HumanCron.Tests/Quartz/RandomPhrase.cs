using NodaTime;

namespace HumanCron.Tests.Quartz;

/// <summary>
/// A random phrase and when it must run, worked out day by day from its parts. Uses no code of the library, so that a
/// mistake there cannot hide here.
/// </summary>
/// <param name="Interval">2 for "every 2 weeks"</param>
/// <param name="Unit">"minutes" to "years"</param>
/// <param name="Weekdays">The weekdays it names, or none</param>
/// <param name="Day">The day of the month it names, -1 for the last day, or null</param>
/// <param name="Month">The month it names, or null</param>
/// <param name="Hours">The hours it names. Empty when it names no time.</param>
/// <param name="Minute">The minute of a single time</param>
/// <param name="Year">The year it is limited to, or null</param>
internal sealed record RandomPhrase(
    int Interval, string Unit, IReadOnlyList<IsoDayOfWeek> Weekdays, int? Day, int? Month, IReadOnlyList<int> Hours, int Minute, int? Year)
{
    private static readonly string[] MonthNames =
    [
        "january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"
    ];

    public string Text
    {
        get
        {
            List<string> words = [Interval == 1 ? $"every {Unit[..^1]}" : $"every {Interval} {Unit}"];
            if (Weekdays.Count > 0)
            {
                words.Add($"on {string.Join(',', Weekdays.Select(day => day.ToString().ToLowerInvariant()))}");
            }

            if (Day is { } day)
            {
                words.Add(day == -1 ? "on last day" : $"on {day}");
            }

            if (Month is { } month)
            {
                words.Add($"in {MonthNames[month - 1]}");
            }

            if (Hours.Count > 0)
            {
                words.Add(Hours.Count == 1 ? $"at {Hours[0]:00}:{Minute:00}" : $"at hours {string.Join(',', Hours)}");
            }

            if (Year is { } year)
            {
                words.Add($"in year {year}");
            }

            return string.Join(' ', words);
        }
    }

    private bool IsShort => Unit is "seconds" or "minutes" or "hours";

    /// <summary>Whether cron can say a schedule of days or longer</summary>
    private bool IsCron => Interval == 1 || (Unit == "months" && Interval == 3);

    /// <summary>
    /// Whether the trigger counts from its own start, in local time. In the hour that the clocks repeat, Quartz takes the
    /// first of both, so the run at the start can carry a time up to an hour before it.
    /// </summary>
    public bool CountsFromTheTrigger => !IsShort && !IsCron && NamesOnlyTheInterval;

    private bool NamesOnlyTheInterval => Weekdays.Count == 0 && Day is null && Month is null && Hours.Count == 0 && Year is null;

    public static RandomPhrase Create(Random random)
    {
        var unit = random.GetItems(["minutes", "hours", "days", "weeks", "weeks", "months", "months", "years"], 1)[0];
        IReadOnlyList<int> hours = random.Next(4) switch
        {
            0 => [],
            1 when unit is not ("minutes" or "hours") => [random.Next(0, 12), random.Next(12, 24)],
            _ => [random.Next(24)]
        };
        var minute = hours.Count == 1 ? random.Next(60) : 0;
        if (unit is "minutes" or "hours")
        {
            var length = unit == "minutes" ? random.GetItems([5, 7, 25, 30, 45, 50, 90, 200], 1)[0] : random.GetItems([2, 5, 6, 7, 9, 30, 36, 100], 1)[0];

            // An even interval counts from the first hour or minute of the day, which the matrix checks
            return new RandomPhrase(length, unit, [], null, null, IsEven(length, unit) ? [] : hours, IsEven(length, unit) ? 0 : minute, null);
        }

        var interval = random.GetItems<int>(unit == "days" ? [1, 2, 3, 10, 14] : unit == "months" ? [1, 3, 5, 7, 18] : [1, 2, 3], 1)[0];
        IReadOnlyList<IsoDayOfWeek> weekdays = unit == "weeks" && (interval == 1 || random.Next(4) > 0)
            ? random.GetItems<IsoDayOfWeek>(Enum.GetValues<IsoDayOfWeek>().Where(day => day != IsoDayOfWeek.None).ToArray(), random.Next(1, 4)).Distinct().Order().ToList()
            : [];
        int? day = unit is "months" or "years" && (interval is 1 or 3 || unit == "years" || random.Next(4) > 0)
            ? random.Next(5) == 0 ? -1 : random.Next(1, 32)
            : null;
        int? month = unit == "years" ? random.Next(3) == 0 ? 2 : random.Next(1, 13) : unit != "months" && random.Next(6) == 0 ? random.Next(1, 13) : null;
        if (month is { } named && day > 0)
        {
            day = Math.Min(day.Value, DateTime.DaysInMonth(2028, named));
        }

        int? year = unit is "days" or "weeks" && random.Next(6) == 0 ? random.Next(2027, 2029) : null;
        return new RandomPhrase(interval, unit, weekdays, day, month, hours, minute, year);
    }

    private static bool IsEven(int length, string unit) => (unit == "minutes" ? 60 : 24) % length == 0;

    /// <summary>
    /// The runs from now to the end
    /// </summary>
    public IReadOnlyList<Instant> Runs(Instant now, Instant end, DateTimeZone zone) =>
        (IsShort ? ShortRuns(now, end, zone) : DayRuns(now, zone).TakeWhile(run => run <= end).Distinct()).ToList();

    private IEnumerable<Instant> ShortRuns(Instant now, Instant end, DateTimeZone zone)
    {
        var length = Unit == "minutes" ? NodaTime.Duration.FromMinutes(Interval) : NodaTime.Duration.FromHours(Interval);
        if (IsEven(Interval, Unit))
        {
            // On the clock: 0, 5 and 10 past, or midnight, 2am and 4am
            if (Unit == "minutes")
            {
                for (var run = Instant.FromUnixTimeSeconds((now.ToUnixTimeSeconds() + 59) / 60 * 60); run <= end; run += NodaTime.Duration.FromMinutes(1))
                {
                    if (run.InZone(zone).Minute % Interval == 0)
                    {
                        yield return run;
                    }
                }

                yield break;
            }

            // An hour that the clocks skip runs right after the change, like the time of a day. One that they repeat runs twice.
            for (var hour = now.InZone(zone).Date.AtMidnight(); zone.AtLeniently(hour).ToInstant() <= end; hour = hour.PlusHours(Interval))
            {
                var clock = zone.MapLocal(hour);
                Instant[] runs = clock.Count == 2 ? [clock.First().ToInstant(), clock.Last().ToInstant()] : [zone.AtLeniently(hour).ToInstant()];
                foreach (var run in runs.Where(run => run >= now && run <= end))
                {
                    yield return run;
                }
            }

            yield break;
        }

        var start = now;
        if (Hours.Count > 0)
        {
            var time = new LocalTime(Hours[0], Minute);
            var date = now.InZone(zone).Date;
            while (zone.MapLocal(date + time).Count == 0 || zone.AtLeniently(date + time).ToInstant() <= now)
            {
                date = date.PlusDays(1);
            }

            start = zone.AtLeniently(date + time).ToInstant();
        }

        for (var run = start; run <= end; run += length)
        {
            yield return run;
        }
    }

    private IEnumerable<Instant> DayRuns(Instant now, DateTimeZone zone)
    {
        var local = now.InZone(zone);
        var times = NamesOnlyTheInterval && Interval > 1 ? [local.TimeOfDay]
            : Hours.Count == 0 ? [LocalTime.Midnight]
            : Hours.Select(hour => new LocalTime(hour, Minute)).ToList();
        LocalDate? start = null;
        for (var date = local.Date; date.Year < 2045; date = date.PlusDays(1))
        {
            if (!Fits(date) || (start is { } first && !Counts(first, date)))
            {
                continue;
            }

            foreach (var time in times)
            {
                var clock = zone.MapLocal(date + time);

                // A time that the clocks skip: Quartz cron runs right after the change, a recurrence rule an hour late
                var run = clock.Count == 0 && IsCron ? clock.EarlyInterval.End : zone.AtLeniently(date + time).ToInstant();

                // Once the clocks have changed, a time that they skipped has passed
                var isStart = CountsFromTheTrigger && date == local.Date;
                if ((run < now && !isStart) || (clock.Count == 0 && clock.EarlyInterval.End <= now) || (run == now && !NamesOnlyTheInterval) ||
                    (start is null && Interval > 1 && Weekdays.Count == 0 && Day is null && clock.Count == 0))
                {
                    continue;
                }

                start ??= date;
                yield return run;
            }
        }
    }

    private bool Fits(LocalDate date) =>
        (Weekdays.Count == 0 || Weekdays.Contains(date.DayOfWeek)) &&
        (Day is null || date.Day == (Day == -1 ? date.Calendar.GetDaysInMonth(date.Year, date.Month) : Day)) &&
        (Month is null || date.Month == Month) &&
        (Year is null || date.Year == Year) &&
        (Interval != 3 || Unit != "months" || date.Month % 3 == 1);

    /// <summary>
    /// Whether the date is in a period that counts from the first run, and on its day when the phrase names none
    /// </summary>
    private bool Counts(LocalDate first, LocalDate date)
    {
        var months = (date.Year - first.Year) * 12 + date.Month - first.Month;
        var sameDay = Day is not null || date.Day == Math.Min(first.Day, date.Calendar.GetDaysInMonth(date.Year, date.Month));
        return Unit switch
        {
            "days" => Period.Between(first, date, PeriodUnits.Days).Days % Interval == 0,
            "weeks" => Period.Between(WeekStart(first), WeekStart(date), PeriodUnits.Days).Days % (7 * Interval) == 0 &&
                       (Weekdays.Count > 0 || date.DayOfWeek == first.DayOfWeek),
            "months" => IsCron || (months % Interval == 0 && sameDay),
            _ => (date.Year - first.Year) % Interval == 0
        };
    }

    /// <summary>
    /// Weeks start on Sunday. When the phrase names Saturday and Sunday, they are one weekend, together with the days named right before or after it, unless other
    /// days are named as well.
    /// </summary>
    private LocalDate WeekStart(LocalDate date)
    {
        var start = IsoDayOfWeek.Sunday;
        if (Weekdays.Contains(IsoDayOfWeek.Saturday) && Weekdays.Contains(IsoDayOfWeek.Sunday))
        {
            var first = IsoDayOfWeek.Saturday;
            while (Weekdays.Contains(first - 1))
            {
                first--;
            }

            var last = IsoDayOfWeek.Monday;
            while (Weekdays.Contains(last) && last < first)
            {
                last++;
            }

            var inRow = IsoDayOfWeek.Sunday - first + 1 + (last - IsoDayOfWeek.Monday);
            start = inRow == Weekdays.Count ? first : start;
        }

        return date.DayOfWeek == start ? date : date.With(DateAdjusters.Previous(start));
    }
}
