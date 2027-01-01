# Integration guide

How to use HumanCron in an app. The [README](README.md) has the overview, and the [DSL specification](DSL-SPECIFICATION.md) has the language.

## Registration

```csharp
using HumanCron;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHumanCron();
```

`AddHumanCron` finds the installed HumanCron packages and registers their converters:

| Package | Interface | Without dependency injection |
| --- | --- | --- |
| HumanCron | `IHumanCronConverter` (Unix) | `UnixCronConverter.Create()` |
| HumanCron | `IHumanDurationConverter` | `HumanDurationConverter.Create()` |
| HumanCron.NCrontab | `INCrontabConverter` | `NCrontabConverter.Create()` |
| HumanCron.Hangfire | `IHangfireCronConverter` | `HangfireCronConverter.Create()` |
| HumanCron.Quartz | `IQuartzScheduleConverter` | `QuartzScheduleConverterFactory.Create()` |

## Checking what a user typed

Every conversion returns a `ParseResult<T>`. It is either a `Success` with the value and a list of warnings, or an `Error` with a message and a reason. Bad input never throws.

```csharp
using HumanCron.Abstractions;
using HumanCron.Models;
using HumanCron.Parsing;
using NodaTime;

public sealed class ScheduleForm(IHumanCronConverter converter)
{
    public string? Cron { get; private set; }

    public List<string> Messages { get; } = [];

    public void Check(string phrase, DateTimeZone userTimeZone)
    {
        var options = new ScheduleParserOptions
        {
            TimeZone = userTimeZone,
            Mode = TranslationMode.Relaxed,
            MinInterval = TimeSpan.FromMinutes(5)
        };

        Messages.Clear();
        Cron = null;

        switch (converter.ToCron(phrase, options))
        {
            case ParseResult<string>.Success success:
                Cron = success.Value;
                Messages.AddRange(success.Warnings.Select(warning => warning.Message));
                break;

            case ParseResult<string>.Error error:
                Messages.Add(error.Message);
                break;
        }
    }
}
```

- `ParseResult<T>.Error.Reason` is `NotUnderstood`, `NotSupportedByTarget` or `BelowMinInterval`.
- `ParseWarning.Kind` is `Adjusted`, `SkipsDates`, `ClockChange` or `StartTimeRequired`. Several warnings come in this order.
- With relaxed mode, show the `Adjusted` warnings before you save. They say how the schedule differs from the phrase.
- `BelowMinInterval` is about the schedule that would run. In relaxed mode, its message describes that schedule.
- `Error.Exception` is set only when something unexpected failed. Log it. The message is safe to show.
- Save the phrase together with the schedule. You need it to convert again when clocks change, and to show what the user wrote.

`ScheduleParserOptions` is a record. Keep one instance and change single values with `with`. Its `TimeZone` is the zone of the computer when you do not set it.

## Unix and NCrontab

Cron text has no time zone. HumanCron moves the schedule from the user's zone to the zone of the computer that converts it, with today's difference between the two. The day and the month move too, when needed.

```csharp
using HumanCron.NCrontab.Converters;
using NodaTime;

var converter = NCrontabConverter.Create(); // on a server in UTC
var phoenix = DateTimeZoneProviders.Tzdb["America/Phoenix"];

var result = converter.ToNCrontab("every monday at 11pm", phoenix); // "0 0 6 * * 2"
```

- Convert on a computer in the time zone in which the scheduler runs.
- When the difference changes during the year, a `ClockChange` warning says from when until when the run time moves, and by how much. Convert the phrase again after the change, or use Hangfire or Quartz.
- Some moves cannot be written as cron, such as 11pm on the 28th in Phoenix, which is the 29th or the 1st in UTC. Strict mode refuses them. Relaxed mode keeps the day and moves the time.

NCrontab text always has 6 fields, with the seconds first. NCrontab reads some text in other ways than other schedulers, such as `FRI-MON`. HumanCron does not write such text.

## Hangfire

```csharp
using Hangfire;
using HumanCron.Builders;
using HumanCron.Hangfire.Extensions;
using NodaTime;

var newYork = DateTimeZoneProviders.Tzdb["America/New_York"];

RecurringJobExtensions.AddOrUpdate("report", "every month on last day at 2pm", () => SendReport(), newYork);

RecurringJobExtensions.AddOrUpdate<ReportService>(
    "report-async", "every weekday at 9am", service => service.SendAsync(),
    options: new RecurringJobOptions { MisfireHandling = MisfireHandlingMode.Ignorable });

Schedule.Every(1).Day().OnWeekdays().AtHour(9)
    .InTimeZone(newYork)
    .AddOrUpdateHangfireJob("weekday-report", () => SendReport());
```

Call `RecurringJobExtensions.AddOrUpdate` by its full name. Hangfire's own `RecurringJob.AddOrUpdate` takes only cron and refuses a phrase.

HumanCron converts no times for Hangfire. Hangfire saves a time zone with the job, and it is the first of these that is set:

1. the `userTimeZone` argument, or the zone of the fluent builder
2. `RecurringJobOptions.TimeZone`
3. UTC

The time zone of the server is never used, except after `InLocalTime()`.

These methods are strict and throw: `ArgumentException` from the text methods, `InvalidOperationException` from the fluent ones. For warnings, relaxed mode or a minimum interval, convert the phrase first:

```csharp
using Hangfire;
using HumanCron.Hangfire;
using HumanCron.Models;
using HumanCron.Parsing;

var converter = HangfireCronConverter.Create();
var options = new ScheduleParserOptions { Mode = TranslationMode.Relaxed };

if (converter.ToHangfireCron("every 2 weeks on friday at 5pm", options) is ParseResult<string>.Success success)
{
    RecurringJob.AddOrUpdate(
        "report", () => SendReport(), success.Value,
        new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York") });
}
```

`ToHangfireCron` does not use `ScheduleParserOptions.TimeZone`. Put the zone into the job options.

## Quartz.NET

`CreateTriggerBuilder` returns a trigger builder with the schedule, the time zone, the misfire policy and, when needed, the start time.

```csharp
using HumanCron.Models;
using HumanCron.Parsing;
using HumanCron.Quartz.Abstractions;
using NodaTime;
using Quartz;

public sealed class ReportTriggers(IQuartzScheduleConverter converter, IScheduler scheduler)
{
    public async Task<IReadOnlyList<ParseWarning>> Save(string phrase, DateTimeZone userTimeZone)
    {
        var options = new ScheduleParserOptions { TimeZone = userTimeZone };
        if (converter.CreateTriggerBuilder(phrase, options) is not ParseResult<TriggerBuilder<IJob>>.Success success)
        {
            throw new ArgumentException($"Quartz cannot run \"{phrase}\".");
        }

        var key = new TriggerKey("report");
        var trigger = success.Value.WithIdentity(key).ForJob("report").Build();

        // Returns null when there is no trigger with this key yet
        if (await scheduler.RescheduleJob(key, trigger) is null)
        {
            await scheduler.ScheduleJob(trigger);
        }

        return success.Warnings;
    }
}
```

HumanCron uses the first kind of Quartz schedule that is exact:

| Phrase | Quartz | Meaning |
| --- | --- | --- |
| `every 3 months on the 15th at 9am` | `0 0 9 15 */3 ?` | A cron trigger, whenever cron is exact |
| `every 2 weeks on friday at 5pm` | recurrence rule | Days, weeks, months and years that cron cannot count |
| `every 45 minutes` | calendar interval | Seconds, minutes and hours that cron cannot count |

### Start time

Recurrence rules and calendar intervals count from the start of the trigger.

- When the phrase names a day or a time, `CreateTriggerBuilder` starts the trigger at the next time that fits. Otherwise the count starts when the trigger is created.
- `ToQuartzSchedule` returns only a schedule, which cannot hold a start time. When one is needed, the result has a `StartTimeRequired` warning. Use it to check a phrase, and `CreateTriggerBuilder` to create the trigger.
- Creating the trigger again starts the count again. An app that creates all triggers at startup moves `every 2 weeks` to another week with every restart. Save triggers once, and change them only when the phrase changes.

### Weeks

Weeks start on Sunday, as in cron. For example, `every 2 weeks on sunday,monday` runs on a Sunday and the Monday after it. `every 2 weeks on friday,sunday` counts weeks from Sunday too, so the Sunday comes before the Friday.

A weekend stays together. When a phrase names both Saturday and Sunday, its weeks start on Monday: `every 2 weeks on weekends` runs on a Saturday and the Sunday after it, and `every 2 weeks on wednesday,saturday,sunday` on a Wednesday and the weekend after it. When the weekend goes on into Monday, the week starts with the first day of that row, such as the Friday of `every 2 weeks on friday-monday`.

### Clock changes

Cron triggers and recurrence rules keep the local time. Calendar intervals count real time, so `every 45 minutes` always has 45 minutes between two runs.

Two cases are special, and HumanCron leaves them as Quartz handles them:

- A time that does not exist on the day clocks go forward. In New York, 2:18am is skipped on March 14, 2027. A cron trigger then runs at 3:00am, and a recurrence rule at 3:18am.
- A trigger created in the hour that is repeated in autumn. With a phrase that has only an interval, such as `every 2 days`, Quartz can give the first run a time up to an hour before the trigger was created. It runs at once, unless the misfire policy is `DoNothing`, which skips it.

### Nearest weekday

`every month on weekday nearest the 31st` runs in every month in Quartz, on the last weekday of shorter months. Hangfire skips the shorter months. `every month on last weekday` is the same in both.

### Misfires

The recurring methods take a `CronTriggerMisfireInstruction` and apply it to whichever kind of trigger the phrase needs. The kinds have the same four policies.

```csharp
using HumanCron.Quartz;
using Quartz;

var converter = QuartzScheduleConverterFactory.Create();

var skipMissed = converter.CreateTriggerBuilder("every day at 2pm", CronTriggerMisfireInstruction.DoNothing);
```

### One-time triggers

```csharp
using HumanCron.Models;
using HumanCron.Quartz;
using Quartz;

var converter = QuartzScheduleConverterFactory.Create();

if (converter.CreateOneTimeTriggerBuilder("2 hours") is ParseResult<TriggerBuilder<IJob>>.Success success)
{
    await scheduler.ScheduleJob(success.Value.WithIdentity("reminder").ForJob("reminder").Build());
}
```

These are simple triggers and take a `SimpleTriggerMisfireInstruction`.

## Fluent builder

Use `Schedule` when the schedule comes from code and not from a user:

```csharp
using HumanCron.Builders;
using HumanCron.Hangfire.Extensions;
using HumanCron.Quartz.Extensions;
using Quartz;

var phrase = Schedule.Every(1).Day().OnWeekdays().AtHour(9).Build(); // "every weekday at 9am"
var cron = Schedule.Every(15).Minutes().ToHangfireCronExpression(); // "*/15 * * * *"

var everyOtherFriday = Schedule.Every(2).Weeks().OnFriday().AtHour(17);
var trigger = TriggerBuilder.Create()
    .WithSchedule(everyOtherFriday.ToQuartzSchedule())
    .StartAt(everyOtherFriday.CalculateQuartzStartTime() ?? DateTimeOffset.UtcNow)
    .Build();
```

The builder is always strict. `ToHangfireCronExpression` throws an `InvalidOperationException` and `ToQuartzSchedule` a `NotSupportedException` when the scheduler cannot run the schedule.

## Cron to text

Each converter has `ToNaturalLanguage`. It returns a phrase that runs at exactly the same times, or an error. When no phrase fits, the error has the reason `NotSupportedByTarget` and its message explains the cron in words.

| Converter | Takes | Times in the text |
| --- | --- | --- |
| Unix, NCrontab | Cron text | The server's. With a reader's zone, the reader's |
| Hangfire | Cron text | The job's. With the zone of the job and the zone of the reader, the reader's |
| Quartz | An `ITrigger` or an `IScheduleBuilder` | The trigger's. With a reader's zone, the reader's (triggers only) |

```csharp
using HumanCron.Hangfire;
using NodaTime;

var converter = HangfireCronConverter.Create();
var jobZone = DateTimeZoneProviders.Tzdb["Etc/UTC"];
var readerZone = DateTimeZoneProviders.Tzdb["Asia/Tokyo"];

var result = converter.ToNaturalLanguage("0 15 * * 5", jobZone, readerZone); // "every saturday at 12am"
```

For Quartz, pass the trigger when you have it. A schedule does not know when it starts, so the text for `every 2 weeks on friday` cannot say in which weeks it runs. With the trigger, a `StartTimeRequired` warning names the next run. Do not save that warning, because it is about the moment of the call. Triggers with an end time or a calendar are errors that say what the trigger does.

Quartz versions read some cron text in different ways, for example `MON-FRI/2` and `*,L`. The converter refuses that text and says what to write instead.

## Durations

Durations are not schedules and have their own converter.

```csharp
using HumanCron.Converters.Duration;
using NodaTime;

var converter = HumanDurationConverter.Create();
var start = DateTimeOffset.UtcNow;

var length = converter.ParseDuration("1 day 2 hours 30 minutes"); // a TimeSpan
var text = converter.FormatDuration(TimeSpan.FromMinutes(150)); // "2 hours 30 minutes"

var later = converter.ToFutureTime("2 hours", start); // a DateTimeOffset
var difference = converter.ToNaturalDuration(start.AddHours(2), start); // "2 hours"

var newYork = DateTimeZoneProviders.Tzdb["America/New_York"];
var nextMonth = converter.ToFutureTime("1 month", start, newYork);
```

- Units are `millisecond`, `second`, `minute`, `hour`, `day`, `week`, `month` and `year`, or `ms`, `s`, `m`, `h`, `d`, `w`, `M` and `y`. `m` is minutes and `M` is months.
- Separate the parts with spaces: `1d 2h 30m`. Start with `-`, `minus` or `negative` for a negative duration.
- `ParseDuration` refuses months and years, because they have no fixed length. `ToFutureTime` accepts them.
- With months or years, pass the time zone. Without one, the result can be an hour off when clocks change in between.

## Testing

Converters use the clock of the computer. For `every 2 weeks on friday`, test the runs of the trigger rather than its text:

```csharp
using HumanCron.Models;
using HumanCron.Quartz;
using Quartz;

var converter = QuartzScheduleConverterFactory.Create();
var success = (ParseResult<TriggerBuilder<IJob>>.Success)converter.CreateTriggerBuilder("every 2 weeks on friday at 5pm");
var trigger = success.Value.Build();

var first = trigger.GetFireTimeAfter(DateTimeOffset.UtcNow);
var second = trigger.GetFireTimeAfter(first);

Console.WriteLine($"{first} and {second} are 14 days apart");
```
