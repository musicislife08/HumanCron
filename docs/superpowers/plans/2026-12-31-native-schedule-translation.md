# Native Schedule Translation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every phrase becomes exactly what the target scheduler natively does, or an error that says which part it cannot do. In relaxed mode, the closest schedule with a warning instead of an error. Every cron reads back as text with the same fire times. Released as 0.11.0.

**Architecture:** One left-to-right parser turns a phrase into the existing `ScheduleSpec`. One compiler turns that into a neutral `CronSchedule` (explicit fields plus one day rule) or an error. Each target is a small `CronDialect` used by one renderer and one reader. Quartz adds recurrence rules and calendar intervals for what cron cannot say. Relaxed mode is one separate step that runs only when strict translation fails or a day is above 28. Cron to text checks itself by parsing its own output again.

**Tech Stack:** .NET 10 and 11, C# latest, NodaTime, Quartz.NET 4.x, Hangfire.Core 1.8.25, NUnit 5, Central Package Management.

**Spec:** `docs/superpowers/specs/2026-12-31-native-schedule-translation-design.md`

## Global Constraints

- Branch `feature/fix-silent-schedule-drops`, in the normal checkout. No worktrees. Do not push, open a PR or publish.
- No backwards compatibility layers and no `[Obsolete]`. Delete what is replaced.
- One C# type per file, named after the type. Enums for fixed sets. No tuples across method boundaries. No exceptions for expected outcomes.
- American English, no em dashes. Messages must make sense to someone who does not know cron.
- Packages change only through `dotnet add package --version`. Keep shipped minimums low; `Directory.Packages.props` explains why.
- Test the full suite with one solution-level `dotnet test HumanCron.slnx`, redirected to a scratch file, never piped. Single tasks may add `-f net11.0 --filter`. The .NET 10 runtime is not installed on this machine, so the net10.0 half must be reported as not run.
- When an existing test asserts behavior the spec changes, update it in the task that changes the behavior and name it in the commit body. Never loosen an assertion to make it pass.
- Commits end with `Co-Authored-By: Claude <noreply@anthropic.com>`.

## Decisions this plan adds to the spec

These are strict results. Relaxed results are in Tasks 9 and 10.

| Phrase | Result | Why |
| --- | --- | --- |
| `every month on monday` (also with `in january`) | `NotUnderstood`: `Which Monday of the month? Try "every month on 1st monday" or "every month on last monday".` | it means once a month, but not which Monday. Never suggest or produce `every monday`, which runs weekly. Replaces a case in `CompleteBidirectionalTests` that did |
| `every month on weekdays` | `NotUnderstood`, suggests `every month on last weekday` or `every month on weekday nearest the 1st` | same reason |
| `every month in january` | `NotUnderstood` | DSL specification already calls it a conflict |
| `every year on the 15th`, `every year in april` | January 15, April 1 | `@yearly` fills in what is missing |
| `every 30 minutes between 9am and 5pm` | `NotSupportedByTarget`, suggests `between hours 9 and 16` | cron would also run at 5:30pm |
| `every 24 hours`, `every 60 minutes`, `every 12 months` | the single value (`0 0 * * *`, `0 * * * *`, `0 0 1 1 *`) | engines reject `*/24` |

## Review Focus

- `every 30 minutes between 9am and 5pm`: must not run after 5pm. Pinned in Task 4.
- Zones with half-hour offsets (`Asia/Kolkata`): minutes move too, or an error. Pinned in Task 5.
- Zones whose clocks change on the same night (New York and Chicago): no warning. Pinned in Task 5.
- `every month` for a Chicago user on a Phoenix server: midnight on the 1st is the previous month there, so an error, never a wrong day. Pinned in Task 5.
- `every 45 minutes` in relaxed with a 30 minute `MinInterval`: refused, because `*/45` runs 15 minutes apart. Pinned in Task 10.
- Mixed case and extra spaces (`  Every  Day AT 2PM `): accepted. Pinned in Task 3.

## File Structure

| File | Responsibility |
| --- | --- |
| `src/HumanCron/Models/ParseErrorReason.cs`, `ParseWarning.cs`, `ParseWarningKind.cs` | public result details |
| `src/HumanCron/Parsing/NaturalLanguageParser*.cs` | rewritten as ordered clause matching |
| `src/HumanCron/Cron/CronField.cs`, `CronSchedule.cs`, `Days/*.cs` | neutral schedule model |
| `src/HumanCron/Cron/CronScheduleCompiler.cs` | `ScheduleSpec` to `CronSchedule` |
| `src/HumanCron/Cron/CronDialect.cs`, `CronRenderer.cs`, `CronReader.cs` | platform rules, writing, reading |
| `src/HumanCron/Cron/CronZoneShifter.cs`, `ClockChangeDetector.cs` | user zone to server zone, warnings |
| `src/HumanCron/Parsing/TranslationMode.cs` | strict or relaxed |
| `src/HumanCron/Cron/ScheduleRelaxer.cs`, `RelaxedSchedule.cs` | closest schedule plus warnings |
| `src/HumanCron/Cron/CronDescriber.cs` | `CronSchedule` to checked text |
| `src/HumanCron.Hangfire/HangfireCronConverter.cs`, `IHangfireCronConverter.cs` | Hangfire as its own target |
| `src/HumanCron.Quartz/Builders/QuartzSchedulePlan.cs` | schedule plus optional start time |
| `tests/HumanCron.Tests/Matrix/*` | rows and one test class per platform |
| `tests/HumanCron.Tests/Engines/*` | runs expressions through the real engines |
| Deleted | `UnixCronBuilder`, `NCrontabBuilder`, `QuartzCronBuilder`, `UnixCronParser*`, `NCrontabParser`, `QuartzCronParser*`, `DayFormatStrategy` if unused |

---

### Task 1: Packages, engines and matrix rows

**Files:** `Directory.Packages.props`, `tests/HumanCron.Tests/HumanCron.Tests.csproj`; create `tests/HumanCron.Tests/Engines/{ICronEngine,HangfireEngine,NCrontabEngine,QuartzEngine}.cs`, `tests/HumanCron.Tests/Engines/CronEngineTests.cs`, `tests/HumanCron.Tests/Matrix/PhraseRows.cs`; delete the uncommitted `CronMatrixTests.cs` and `CalendarIntervalMatrixTests.cs` after moving their rows.

**Produces:**
- `interface ICronEngine { IReadOnlyList<LocalDateTime> Next(string expression, DateTimeZone zone, Instant from, int count); }`
- `PhraseRows.Documented`, `.QuartzAndHangfireOnly`, `.ExactOrRefused`, `.CalendarIntervals`, `.CalendarRefusals`

- [ ] **Step 1: Update packages.** Run `--outdated` and `--vulnerable`. In the test project: NUnit 5.1.0, NodaTime.Testing 3.3.9, Quartz override 4.11.0, and new NCrontab 3.4.0 (test only). Leave shipped minimums.
- [ ] **Step 2: Run the full suite.** Expected: net11.0 passes 1135 after the two matrix files are removed. Commit `chore(deps): update test packages`.
- [ ] **Step 3: Write failing engine tests**, zone UTC, from 2027-01-05T12:00Z:

```csharp
[Test] public void Hangfire_LastDay() => Assert.That(new HangfireEngine().Next("0 9 L * *", Utc, From, 2),
    Is.EqualTo(new[] { new LocalDateTime(2027, 1, 31, 9, 0), new LocalDateTime(2027, 2, 28, 9, 0) }));
[Test] public void NCrontab_RejectsLastDay() => Assert.That(() => new NCrontabEngine().Next("0 0 9 L * *", Utc, From, 1), Throws.Exception);
[Test] public void Quartz_WeekdayOneIsSunday() => Assert.That(new QuartzEngine().Next("0 0 0 ? * 1", Utc, From, 1)[0].DayOfWeek, Is.EqualTo(IsoDayOfWeek.Sunday));
```

- [ ] **Step 4: Implement the engines.** `HangfireEngine` reaches the `CronExpression` type inside Hangfire.Core by reflection (`Parse(string, CronFormat)`, `GetNextOccurrence(DateTimeOffset, TimeZoneInfo, bool)`), so the test runs Hangfire's real parser; it picks 5 or 6 fields by count. Run, expect PASS.
- [ ] **Step 5: Move the rows into `PhraseRows`** and correct them to the spec: `every week` is `0 0 * * 0` / `0 0 0 ? * SUN` (same for `at 2pm`); `every 3 months`, `every 3 months on ...` and `every 6 months at 2pm` move from calendar rows to `Documented` with `*/3` and `*/6`; `on 15 every 2 months at 9am` is `0 9 15 */2 *`; `3rd to last day` is `L-2`; drop `every 2 weeks` and `every 2 years` without a day or time from the fire date rows. Weekdays are sorted from Sunday and compacted: `tuesday-thursday` is `2-4` / `TUE-THU`, `friday-monday` is `0,1,5,6` / `SUN,MON,FRI,SAT`, weekends are `0,6` / `SUN,SAT`. Hangfire crons for the special days use weekday 5 for Friday (`5#3`, `5L`). `every 3 months on last day at 9am` and `every 2 months on 3rd friday at 9am` are plain cron, so they belong in `QuartzAndHangfireOnly`, not in the refusals. Add the rows from "Decisions this plan adds".
- [ ] **Step 6: Commit** `test: add scheduler engines and phrase rows`.

### Task 2: Error reasons and warnings

**Files:** create the three `Models` files above and `src/HumanCron/Parsing/TranslationMode.cs`; modify `ScheduleParserOptions.cs`, `ParseResult.cs` and every `new ParseResult<...>.Error(` site (about 100); test `tests/HumanCron.Tests/Models/ParseResultTests.cs`.

**Produces (public):**

```csharp
public enum ParseErrorReason { NotUnderstood, NotSupportedByTarget, BelowMinInterval }
public enum ParseWarningKind { ClockChange, StartTimeRequired, SkipsDates, Adjusted }
public enum TranslationMode { Strict, Relaxed }
// in ScheduleParserOptions
public TranslationMode Mode { get; init; } = TranslationMode.Strict;
public sealed record ParseWarning(ParseWarningKind Kind, string Message);
// in ParseResult<T>
public sealed record Success(T Value) : ParseResult<T> { public IReadOnlyList<ParseWarning> Warnings { get; init; } = []; }
public sealed record Error(string Message, ParseErrorReason Reason, Exception? Exception = null) : ParseResult<T>;
```

- [ ] **Step 1: Write failing tests:** a new `Success` has no warnings; `"banana"` gives `NotUnderstood`; `every 30 seconds` to Unix gives `NotSupportedByTarget`; `every 5 minutes` with a 15 minute floor gives `BelowMinInterval`, each through Unix, NCrontab and Quartz (Quartz accepts seconds, so use the last two cases there).
- [ ] **Step 2: Implement.** `Reason` has no default so the compiler finds every site. Wrapping code passes the inner reason through unchanged. Remove `catch (Exception)` blocks that turn bugs into results.
- [ ] **Step 3: Run the full suite, expect PASS. Commit** `feat!: report why a schedule was refused`.

### Task 3: Parser that accounts for every word

**Files:** rewrite `src/HumanCron/Parsing/NaturalLanguageParser*.cs`; modify `src/HumanCron/Validation/TightestGapCalculator.cs`; tests `tests/HumanCron.Tests/Parsing/{UnusedTextTests,MinIntervalFloorTests}.cs`.

**Produces:** unchanged `ParseResult<ScheduleSpec> Parse(string, ScheduleParserOptions)`. `LastDayOffset` now means days before the last day, so `3rd to last day` is 2 and `1st to last day` sets `IsLastDay`.

- [ ] **Step 1: Write failing tests:**

```csharp
[TestCase("every day at 9am banana", "banana")]
[TestCase("every day at 9am and 5pm", "and 5pm")]
[TestCase("every monday and thursday at 9am", "and thursday")]
[TestCase("every day in january and april", "and april")]
[TestCase("every day in sept", "in sept")]
[TestCase("every day at hours 9,25", "25")]
[TestCase("on monday", "every")]
[TestCase("on 15 every day", "15")]
[TestCase("every year on february 30", "february 30")]
[TestCase("every day at 9am at 5pm", "at 5pm")]
public void RefusesAndQuotesTheText(string phrase, string quoted) // Error, NotUnderstood, Message contains quoted

[TestCase("  Every  Day AT 2PM ", 14, 0)]
[TestCase("every day at noon", 12, 0)]
[TestCase("every day at midnight", 0, 0)]
public void ReadsTime(string phrase, int hour, int minute)

[TestCase("every month on the 1st and 15th", new[] { 1, 15 })]
[TestCase("every month on the 1st, 15th, and 30th", new[] { 1, 15, 30 })]
[TestCase("every month on the 1st-4th,8th-10th", new[] { 1, 2, 3, 4, 8, 9, 10 })]
public void ReadsDayList(string phrase, int[] days)

// MinIntervalFloorTests: 15 minute floor, expect BelowMinInterval
[TestCase("every 5 minutes on monday")]
[TestCase("every 5 minutes in january on weekdays")]
```

- [ ] **Step 2: Implement.** Hold a position in the trimmed input. At each position skip whitespace, then try an ordered list of anchored (`\G`) clause patterns, most specific first; each ends at a word boundary. No match, or a second clause of the same kind, is an error that quotes the remaining text. Clause kinds: interval, weekdays, time of day, minutes, hours, plain hour window (`between 9am and 5pm`, optional `of each day`), stepped range, day of month, month and day, special day, months, year. Reuse the vocabulary of the existing patterns, including `the` before special days and ranges such as `between hours 9am and 5pm`. Clauses may come in any order, but the phrase still starts with `every` or `on`. `on` phrases without an interval are monthly only when they name a day of the month or a special day.
- [ ] **Step 3: Apply "Decisions" rows 1 to 3** as `NotUnderstood` errors with the suggested phrase, one test each. These and dates that never occur (`february 30`, `april 31`) are refused only in `Strict`; in `Relaxed` the parser returns the spec as written. Day 32 is refused in both. Test both modes.
- [ ] **Step 4: Fix `TightestGapCalculator`:** a seconds, minutes or hours interval is measured by its interval even when weekdays or days are set. In `Relaxed` the parser does not apply the floor; the converter does, on the final schedule.
- [ ] **Step 5: Run the full suite, expect PASS. Commit** `fix!: refuse text the parser does not use`.

### Task 4: Neutral schedule model and compiler

**Files:** create `src/HumanCron/Cron/{CronField,CronSchedule,CronScheduleCompiler,SkippedDateDetector}.cs`; modify `TightestGapCalculator.cs`; create `src/HumanCron/Cron/Days/{DayRule,EveryDay,DaysOfMonth,DaysOfWeek,LastDay,LastWeekday,NearestWeekday,NthWeekday,LastDayOfWeek}.cs`; tests `tests/HumanCron.Tests/Cron/{CronScheduleCompilerTests,ScheduleSpecCoverageTests}.cs`.

**Produces (internal):**

```csharp
abstract record CronField { abstract IReadOnlyList<int> Values(int min, int max); } // AnyValue, Step(Start, End?, Interval), ValueList(Values): one file each
sealed record CronSchedule(CronField Seconds, CronField Minutes, CronField Hours, CronField Months, DayRule Day, int? Year) { bool HasSameFireTimes(CronSchedule other); }
static ParseResult<CronSchedule> CronScheduleCompiler.Compile(ScheduleSpec spec);
static ParseWarning? SkippedDateDetector.Detect(CronSchedule schedule);
static TimeSpan TightestGapCalculator.Calculate(CronSchedule schedule); // overload, smallest real gap between fires
```

`HasSameFireTimes` compares values, not form. `LastDay(int DaysBefore)`, `NearestWeekday(int Day)`, `NthWeekday(DayOfWeek Day, int Nth)`, `LastDayOfWeek(DayOfWeek Day)`.

- [ ] **Step 1: Write failing compiler tests** on values: `every 6 hours at 2pm` hours 2,8,14,20; `every 30 minutes at 9:10am` minutes 10,40; `every 24 hours` hours 0; `every month` day 1; `every year` January 1; `every year on the 15th` January 15; `every week` Sunday; `every 3 months` months 1,4,7,10; `every hour between 9am and 5pm` hours 9 to 17; `every 2 hours between hours 9 and 17` hours 9,11,13,15,17.
- [ ] **Step 2: Write failing refusal tests**, all `NotSupportedByTarget`: `every 2 days`, `every 7 days`, `every 45 minutes`, `every 45 seconds`, `every 5 hours`, `every 5 months`, `every 2 weeks`, `every 2 years`, `every 90 minutes`, `every 30 minutes between 9am and 5pm`. Exact message for the first: `This scheduler cannot run something every 2 days, because it starts counting again each month. If that is fine, use "every 2 days between the 1st and 31st of each month".` The suggested phrase of every message must itself compile; assert that.
- [ ] **Step 3: Write `ScheduleSpecCoverageTests`:** a dictionary from each `ScheduleSpec` property name to a spec that sets it. Fail if a property is missing from the dictionary (`TimeZone` is exempt), and fail unless compiling that spec gives an error or different fire times from the same spec without it.
- [ ] **Step 4: Write detector and gap tests:** `SkipsDates` for `every month on 31`, `on the 15th and 30th`, `every year on february 29` and `every month on 5th monday`; none for day 28, `every year on march 31` or range wording. The gap of `every 45 minutes between 0 and 59 of each hour` is 15 minutes.
- [ ] **Step 5: Implement, run, expect PASS. Commit** `feat: compile schedules to a neutral cron model`. Every converter from Task 5 on adds the `SkipsDates` warning and checks `MinInterval` against the compiled schedule.

### Task 5: Unix

**Files:** create `CronDialect.cs`, `WeekdayStyle.cs`, `CronRenderer.cs`, `CronZoneShifter.cs`, `ClockChangeDetector.cs`; modify `UnixCronConverter.cs`; delete `UnixCronBuilder.cs`; tests `Matrix/UnixMatrixTests.cs`, `Cron/CronZoneShifterTests.cs`.

**Produces (internal):**

```csharp
enum WeekdayStyle { SundayIsZero, QuartzNames }
sealed record CronDialect(string Name, bool HasSeconds, bool HasYear, bool HasSpecialDays, bool BothDayFieldsMatch, WeekdayStyle Weekdays, bool UsesQuestionMark); // static Unix, NCrontab, Hangfire, Quartz
static ParseResult<string> CronRenderer.Render(CronSchedule schedule, CronDialect dialect);
static ParseResult<CronSchedule> CronZoneShifter.Shift(CronSchedule schedule, DateTimeZone from, DateTimeZone to, Instant now);
static ParseWarning? ClockChangeDetector.Detect(CronSchedule schedule, DateTimeZone user, DateTimeZone server, Instant now);
```

- [ ] **Step 1: Write `UnixMatrixTests`** over the `PhraseRows` groups: exact cron text; `QuartzAndHangfireOnly` and calendar rows refuse with `NotSupportedByTarget`; `ExactOrRefused` rows are exact or refused.
- [ ] **Step 2: Write shifter tests**, clock 2027-01-05T12:00Z:

| Phrase | User zone | Server zone | Expected |
| --- | --- | --- | --- |
| `every monday at 11pm` | Phoenix | UTC | `0 6 * * 2` |
| `every weekday at 11pm` | Phoenix | UTC | `0 6 * * 2-6` |
| `every monday at midnight` | Chicago | Phoenix | `0 23 * * 0` plus `ClockChange` |
| `every month on the 15th at 11pm` | Phoenix | UTC | `0 6 16 * *` |
| `every month on the 28th at 11pm` | Phoenix | UTC | error |
| `every month` | Chicago | Phoenix | error |
| `every day at hours 9,12` | Phoenix | UTC | `0 16,19 * * *` |
| `every day at hours 9,20` | Phoenix | UTC | `0 3,16 * * *` |
| `every monday at hours 9,20` | Phoenix | UTC | error |
| `every monday in january at 11pm` | Phoenix | UTC | error |
| `every day at 9am` | Kolkata | UTC | `30 3 * * *` |
| `every hour` | Kolkata | UTC | `30 * * * *` |
| `every day at 9am` | New York | UTC | `0 14 * * *` plus `ClockChange` naming March 14 and 10am |
| `every day at 9am` | New York | Chicago | `0 8 * * *`, no warning |
| `every 15 minutes` | New York | UTC | `*/15 * * * *`, no warning |

- [ ] **Step 3: Implement rendering.** Keep the written form (`0-30/5`, `9,12,15,18`), compact three or more consecutive values to a range, write a step with one value as that value, never write `a/n`, nicknames or wrapped ranges. Weekdays follow the same rule, counted from Sunday.
- [ ] **Step 4: Implement shifting.** Move minutes and hours by today's difference. If all times cross to the same neighboring day, move the day rule; if only some do, allow it only for every day of every month. Moving forward is safe for days 1 to 27, moving back for days 2 to 31. Anything else is `NotSupportedByTarget`. `Detect` looks one year ahead, ignores differences lasting under 24 hours, and returns null when the schedule runs every hour and the change is a whole number of hours.
- [ ] **Step 5: Run accepted rows through `HangfireEngine` in 5-field mode** and compare the next 6 fire times with the dates in the rows that list them.
- [ ] **Step 6: Run the full suite, expect PASS. Commit** `fix!: translate Unix cron exactly or refuse`.

### Task 6: NCrontab

**Files:** modify `NCrontabConverter.cs`; delete `NCrontabBuilder.cs`; test `Matrix/NCrontabMatrixTests.cs`.

- [ ] **Step 1: Write the matrix tests:** expected text is `"0 "` plus the Unix cron; `every 30 seconds` is `*/30 * * * * *`; `every 45 seconds` refuses; `every month on 1st monday at 9am` is `0 0 9 1-7 * 1`, `4th` is `22-28`, `5th` is `29-31`, `last` refuses; repeat the `every monday at 11pm` and `every day at 9am` New York rows from Task 5; fire times from `NCrontabEngine` equal those of `HangfireEngine` for every accepted row.
- [ ] **Step 2: Implement with `CronDialect.NCrontab`. Run the full suite, expect PASS. Commit** `fix!: translate NCrontab exactly or refuse`.

### Task 7: Hangfire as its own target

**Files:** create `HangfireCronConverter.cs`, `IHangfireCronConverter.cs`, `ServiceCollectionExtensions.cs` in `src/HumanCron.Hangfire`; modify both extension files, `ScheduleBuilder.cs`, the Quartz `ScheduleBuilderExtensions.cs` and `HumanCron.Hangfire.csproj`; tests `Matrix/HangfireMatrixTests.cs`, `Hangfire/HangfireTimeZoneTests.cs`.

**Produces:**

```csharp
public interface IHangfireCronConverter { ParseResult<string> ToHangfireCron(string naturalLanguage); ParseResult<string> ToHangfireCron(string naturalLanguage, ScheduleParserOptions options); }
// RecurringJobExtensions, all four overloads
AddOrUpdate(string jobId, string naturalLanguageSchedule, Expression<...> methodCall, DateTimeZone? userTimeZone = null, RecurringJobOptions? options = null)
// ScheduleBuilder extensions: ToNCrontabExpression() becomes
string ToHangfireCronExpression()
// internal on ScheduleBuilder, replacing both UnsafeAccessor blocks
ScheduleSpec ToSpec(); DateTimeZone? ExplicitTimeZone { get; }
```

- [ ] **Step 1: Write the matrix tests** with special days accepted, year refused, and every accepted row run through `HangfireEngine`.
- [ ] **Step 2: Write time zone tests** with a fake `JobStorage` or recording `IRecurringJobManagerV2`: user zone New York gives options zone New York and cron `0 0 14 * * *` for `every day at 2pm`; no user zone with options in Phoenix stays Phoenix; neither gives UTC; fluent `.InTimeZone(NewYork)` wins over options; the caller's options object is not changed.
- [ ] **Step 3: Implement.** Convert no times. Remove the references to `HumanCron.NCrontab`. Run the full suite, expect PASS. **Commit** `feat!: make Hangfire its own target`.

### Task 8: Quartz

**Files:** create `QuartzSchedulePlan.cs`, `QuartzRecurrenceBuilder.cs`; rewrite `QuartzScheduleBuilder.cs`, `QuartzCalendarIntervalBuilder.cs`; modify `IQuartzScheduleBuilder.cs`, `QuartzScheduleConverter.cs`, `MisfireInstructionHelper.cs`, Quartz `ScheduleBuilderExtensions.cs`; delete `QuartzCronBuilder.cs`; tests `Matrix/{QuartzMatrixTests,QuartzUnevenIntervalTests}.cs`.

**Produces (internal):** `sealed record QuartzSchedulePlan(IScheduleBuilder Schedule, DateTimeOffset? StartAt)`; `ParseResult<QuartzSchedulePlan> IQuartzScheduleBuilder.Build(ScheduleSpec spec)`, replacing `CalculateStartTime`. Public converter signatures do not change.

- [ ] **Step 1: Write the matrix tests:** every `Documented` row is a cron trigger with the expected text and fires as `QuartzEngine` says.
- [ ] **Step 2: Write uneven interval tests** in New York and Phoenix, stepping with `ComputeFirstFireTimeUtc` and `Triggered`. Recurrence rules: the day, week, month and year rows of `PhraseRows.CalendarIntervals`, plus `every 2 days at 9am`, `every 10 days at 9am`, `every 5 months on the 15th at 9am`, `every 5 months on 3rd friday at 9am`, `every 2 years on april 10 at 9am`, `every 2 weeks on monday,thursday at 9am` (from Tuesday 2027-01-05: Jan 7, 18, 21, Feb 1, 4), `every 2 weeks on weekdays at 9am`, `every 2 weeks on monday in january at 9am`, `every 2 weeks at hours 9,17`. Move those last rows out of `PhraseRows.CalendarRefusals`. Hours must not move on March 14. Calendar intervals: `every 45 minutes at 9am`, `every 5 hours`, `every 90 minutes`. Refusals: `every 2 years on february 29`, `every 5 months on april 10`, `every 45 minutes in year 2027`. `every 2 weeks on friday at 9am in year 2027` succeeds: first fire Jan 1 2027 or later, last fire in 2027, using `UNTIL` at the end of the year in the user's zone, converted to UTC.
- [ ] **Step 3: Write result tests:** `ToQuartzSchedule("every 2 weeks on friday")` succeeds with `StartTimeRequired`; `CreateTriggerBuilder` for the same phrase has no warning; `every 2 weeks` sets no start time; misfire `DoNothing` reaches all three trigger types (first assert that the names and values of `RecurrenceTriggerMisfireInstruction` equal the cron enum).
- [ ] **Step 4: Implement.** Compile first; on success render with `CronDialect.Quartz` in the phrase's zone. Otherwise use `RecurrenceScheduleBuilder.Create(rule).InTimeZone(zone)` for days, weeks, months and years, with `INTERVAL`, `WKST=SU` and the matching `BYDAY`, `BYMONTHDAY`, `BYMONTH`, `BYHOUR`, `BYMINUTE` and `BYSECOND` parts, and `CalendarIntervalScheduleBuilder` for seconds, minutes and hours. Every part of the spec must be used or refused, covered by `ScheduleSpecCoverageTests`. Start at the next fitting local time through `AtLeniently`.
- [ ] **Step 5: Run the full suite, expect PASS.** Update tests that required calendar intervals for `every month` and `every year`. **Commit** `fix!: fire Quartz schedules on the right dates`.

### Task 9: Relaxed schedules

**Files:** create `src/HumanCron/Cron/{ScheduleRelaxer,RelaxedSchedule}.cs`, `src/HumanCron/Cron/Days/WeekdaysInWeeks.cs`; modify `CronRenderer.cs`; tests `tests/HumanCron.Tests/Cron/ScheduleRelaxerTests.cs`.

**Consumes:** `CronScheduleCompiler.Compile`, `CronRenderer.Render`, `CronDialect`.

**Produces (internal):**

```csharp
sealed record RelaxedSchedule(CronSchedule Schedule, IReadOnlyList<ParseWarning> Warnings);
static RelaxedSchedule ScheduleRelaxer.Relax(ScheduleSpec spec, CronDialect dialect); // cannot fail
sealed record WeekdaysInWeeks(IReadOnlyList<int> Weeks, IReadOnlyList<DayOfWeek> Days) : DayRule; // rendered as days plus weekdays, only when BothDayFieldsMatch
```

- [ ] **Step 1: Write failing tests** for the rendered cron and the warnings (6-field targets add `0 ` in front; `=` means the same as Unix). Every row has at least one `Adjusted` warning on the targets where the result is not exact:

| Phrase | Unix | NCrontab | Hangfire |
| --- | --- | --- | --- |
| `every month on 31 at 9am` | `0 9 28 * *` | = | `0 9 L * *` |
| `every month on 30 at 9am` | `0 9 28 * *` | = | `0 9 L * *` |
| `every month on the 15th and 31st at 9am` | `0 9 15,28 * *` | = | `0 9 15,28 * *` |
| `every year on february 29` | `0 0 28 2 *` | = | `0 0 L 2 *` |
| `every year on february 30` | `0 0 28 2 *` | = | `0 0 L 2 *` |
| `every 2 days` | `0 0 */2 * *` | = | = |
| `every 7 days` | `0 0 */7 * *` | = | = |
| `every 30 days` | `0 0 1 * *` | = | = |
| `every 45 days` | `0 0 1 */2 *` | = | = |
| `every 45 minutes` | `*/45 * * * *` | = | = |
| `every 59 minutes` | `0 * * * *` | = | = |
| `every 90 minutes` | `0 */2 * * *` | = | = |
| `every 30 seconds` | `* * * * *` | exact | exact |
| `every 5 months` | `0 0 1 */5 *` | = | = |
| `every 2 weeks` | `0 0 1,15 * *` | = | = |
| `every 2 weeks on monday at 9am` | `0 9 1,15 * *` | `0 9 1-7,15-21 * 1` | `0 9 1-7,15-21 * 1` |
| `every 3 weeks on monday at 9am` | `0 9 1,22 * *` | `0 9 1-7,22-28 * 1` | `0 9 1-7,22-28 * 1` |
| `every 4 weeks on monday at 9am` | `0 9 1 * *` | `0 9 1-7 * 1` | `0 9 * * 1#1` |
| `every 2 years on april 10 at 9am` | `0 9 10 4 *` | = | = |
| `every year on april 10 at 9am in year 2027` | `0 9 10 4 *` | = | = |
| `every month on monday at 9am` | `0 9 1 * *` | `0 9 1-7 * 1` | `0 9 * * 1#1` |
| `every month on weekdays at 9am` | `0 9 1 * *` | = | `0 9 1W * *` |
| `every month on 3rd friday at 9am` | `0 9 15 * *` | exact | exact |
| `every month on last monday at 9am` | `0 9 28 * *` | `0 9 22-28 * 1` | exact |
| `every month on 3rd to last day at 9am` | `0 9 26 * *` | = | exact |
| `every month on weekday nearest the 15th at 9am` | `0 9 15 * *` | = | exact |
| `every month in january` | `0 0 1 1 *` | = | = |
| `every 30 minutes between 9am and 5pm` | `*/30 9-16 * * *` | = | = |

  Exact message for `every 2 years on april 10` on Unix: `Unix cron cannot run every 2 years. This runs every year on April 10.` Every message names the target, what was asked and what will run.
- [ ] **Step 2: Implement.** Compile and render first; if that succeeds and no day is above 28 in an explicit day list, return it unchanged. Range wording such as `between the 1st and 31st` is never changed. Otherwise apply the spec's table in this order: interval, year, day, time window. For an interval of `n` in a field of `size` values (60, 60, 24, 31, 12), use `*/n` when `n < size` and `ceil(size / n) * n / size <= 1.5`, otherwise once per next larger unit. For `n >= size`, convert to the next larger unit (1 month is 365.25 / 12 days) and take the whole value with the smallest ratio to the request, on a tie the larger one; above a day it may be any `n` the day rule accepts, otherwise it must divide the field. An interval that was exact in the larger unit still warns only if its fire times differ.
- [ ] **Step 3: Run the full suite, expect PASS. Commit** `feat: find the closest schedule a target can run`.

### Task 10: Relaxed mode in every target

**Files:** modify `CronZoneShifter.cs`, the Unix, NCrontab, Hangfire and Quartz converters, `QuartzScheduleBuilder.cs`, `QuartzRecurrenceBuilder.cs`; tests `Matrix/RelaxedMatrixTests.cs`, `Cron/CronZoneShifterTests.cs`, `Parsing/MinIntervalFloorTests.cs`.

**Consumes:** `ScheduleRelaxer.Relax`, `TranslationMode`, `TightestGapCalculator.Calculate(CronSchedule)`.

**Produces (internal):** `static RelaxedSchedule CronZoneShifter.ShiftToNearest(CronSchedule schedule, DateTimeZone from, DateTimeZone to, Instant now, string targetName);`

- [ ] **Step 1: Write failing tests for the promise:** every phrase in `PhraseRows`, including the refusals, succeeds in `Relaxed` on all four targets. Where strict also succeeds with the same fire times, the warnings are the same as in strict; everywhere else there is an `Adjusted` warning. Every cron result runs in its real engine and fires at least once in the next 5 years. `every blursday` and `every day at 25:00` stay `NotUnderstood`.
- [ ] **Step 2: Write Quartz tests:** `every month on 31 at 9am` is `0 0 9 L * ?`; `every month on the 15th and 31st at 9am` is `0 0 9 15,L * ?`; `every month on monday at 9am` is `0 0 9 ? * MON#1`; `every 5 months on 31 at 9am` uses `BYMONTHDAY=-1` and from 2027-01-31 fires Jan 31, Jun 30, Nov 30, 2028-04-30; `every 2 years on february 29 at 9am` uses `BYMONTH=2;BYMONTHDAY=-1`; `every 5 months on april 10` is every April 10; `every 45 minutes in year 2027` keeps the interval and drops the year. `every 2 days` and `every 45 minutes` stay exact with no `Adjusted` warning.
- [ ] **Step 3: Write zone tests**, same clock as Task 5, each with an `Adjusted` warning that names the new time in the user's zone: `every month` Chicago to Phoenix is `0 0 1 * *`; `every month on the 28th at 11pm` Phoenix to UTC is `0 23 28 * *`; `every monday at hours 9,20` Phoenix to UTC is `0 16,23 * * 1`.
- [ ] **Step 4: Write floor tests in relaxed:** `every 45 minutes` on Unix with a 30 minute floor is `BelowMinInterval` (it runs 15 minutes apart); `every 30 seconds` on Unix with a 1 minute floor succeeds; `every 5 minutes` with a 15 minute floor is `BelowMinInterval` on every target.
- [ ] **Step 5: Implement.** `ShiftToNearest` uses `Shift` when it succeeds. Otherwise it keeps the day and moves each time that would leave it to the first or last hour of that day on the server. Quartz relaxes only what its three native forms refuse, plus explicit days above 28. Keep `ClockChange` alongside `Adjusted`.
- [ ] **Step 6: Run the full suite, expect PASS. Commit** `feat: add relaxed translation mode`.

### Task 11: Cron to text

**Files:** create `CronReader.cs`, `CronDescriber.cs`; modify `NaturalLanguageFormatter.cs`, the four converters and their interfaces, `QuartzScheduleParser.cs`; delete the three cron parsers; move their test inputs to `tests/HumanCron.Tests/Cron/CronReaderTests.cs`; test `Matrix/CronToTextMatrixTests.cs`.

**Produces:**

```csharp
static ParseResult<CronSchedule> CronReader.Read(string expression, CronDialect dialect);       // internal
static ParseResult<string> CronDescriber.Describe(CronSchedule schedule, CronDialect dialect);  // internal
// public, added to IHumanCronConverter, INCrontabConverter, IHangfireCronConverter
ParseResult<string> ToNaturalLanguage(string cronExpression, DateTimeZone readerTimeZone);
// public, added to IQuartzScheduleConverter
ParseResult<string> ToNaturalLanguage(ITrigger trigger, DateTimeZone? readerTimeZone = null);
```

- [ ] **Step 1: Write failing text tests:**

| Cron (Unix) | Text |
| --- | --- |
| `*/45 * * * *` | `every hour at minutes 0,45` |
| `0 0 */10 * *` | `every month on the 1st, 11th, 21st, 31st at 12am` |
| `0 0 */2 * *` | `every 2 days between the 1st and 31st of each month` |
| `0 0 1 */3 *` | `every 3 months on the 1st at 12am` |
| `0 9 * * mon-fri`, `0 9 * * 1-5` | `every weekday at 9am` |
| `0 9 * * 7` | `every sunday at 9am` |
| `0 9 13 * 5` | error, `NotSupportedByTarget` |
| `0 6 * * 2`, server UTC, reader Phoenix | `every monday at 11pm` |
| `0 14 * * *`, server UTC, reader New York | `every day at 9am` plus `ClockChange` |

Quartz: `0 0 9 L-2 * ?` is `every month on the 3rd to last day at 9am`; `0 0 0 ? * 1` is Sunday; a trigger built from `every 2 weeks on friday at 5pm` reads back as the same phrase.

- [ ] **Step 2: Write the round-trip test:** for at least 60 expressions per dialect (all README examples, every field form, names in both cases), cron to text to cron must have the same fire times in that dialect's engine for 20 fires, or the text must be refused. Nothing may throw.
- [ ] **Step 3: Implement.** The reader rejects anything it does not fully understand. The describer maps to a `ScheduleSpec`, formats it, then parses and compiles the text again and returns an error unless `HasSameFireTimes` is true. Use a list for up to 5 step values and range wording above that. Recurrence rules written by HumanCron read back as their phrase; rules it did not write are refused unless every part is understood.
- [ ] **Step 4: Run the full suite, expect PASS. Commit** `fix!: describe cron by what it really does`.

### Task 12: Documentation, version and release notes

**Files:** `README.md`, `DSL-SPECIFICATION.md`, `INTEGRATION.md`, `ARCHITECTURE.md`, `Directory.Build.props`, package descriptions; create `docs/releases/0.11.0.md`; test `tests/HumanCron.Tests/Documentation/DocumentedExamplesTests.cs`.

- [ ] **Step 1: Write a failing test** that reads every `phrase → cron` line in the README examples block and checks it against the matching converter, so the README cannot drift again.
- [ ] **Step 2: Update the documents.** Correct the defaults, the uneven intervals, the clock change section and the Hangfire examples (confirm each compiles in a scratch project). Show `Warnings` in the main example. Explain strict and relaxed with the spec's table, and recommend showing the `Adjusted` warning to the user. Document: Hangfire defaults to UTC, recreating Quartz triggers restarts uneven intervals, `weekday nearest the 31st` differs between Hangfire and Quartz, Unix means Vixie-style crontab. Note that the NCrontab package description wrongly claims `L`.
- [ ] **Step 3: Set version 0.11.0.** Generate the before and after table by running every `PhraseRows` phrase through published 0.10.0 and this branch in a scratch project. The release notes start with `BREAKING CHANGE` and list schedules that fire on different dates, phrases now refused, API changes, and that triggers saved in a Quartz store must be recreated.
- [ ] **Step 4: Final check.** `dotnet build HumanCron.slnx`, full suite, `--outdated`, `--vulnerable`. Report the net10.0 half as not run locally. **Commit** `docs: describe 0.11.0 behavior`. Stop and report; do not push.
