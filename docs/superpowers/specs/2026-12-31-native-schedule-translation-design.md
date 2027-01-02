# Native schedule translation

Date: 2026-12-31
Status: draft, strict and relaxed modes decided, awaiting final review

## Goal

HumanCron turns plain language into cron exactly as cron works, in both directions, with minimal
loss. When a target cannot express a phrase natively, the caller chooses what happens: an error
(strict, the default) or the closest schedule with a warning (relaxed). Nothing is ever changed or
dropped silently.

It serves two people: someone who does not know cron and writes a schedule in words they understand,
and someone who has a cron expression and wants to know what it does. Neither can be expected to
know cron's quirks, so errors and generated text must make sense without that knowledge.

Developers use HumanCron to offer schedules in an app without exposing cron, or to build tools that
read cron and explain it. HumanCron does what the destination really supports, and tells the caller
when something is impossible (error) or may become wrong over time (warning).

"Minimal loss" means: converting back may change the wording, but never the fire times.

## Why

The matrix tests in `tests/HumanCron.Tests/Matrix` fail 144 of 296 checks on 0.10.0 (net11.0 run).
Examples:

| Phrase | Target | Actual behavior |
| --- | --- | --- |
| `every year on april 10 at 9am` | Quartz | January 10 every year |
| `every week` | Quartz | every day |
| `every month` | Unix, NCrontab | every day |
| `every month on last day at 9am` | Unix, NCrontab | every day |
| `every day at noon` | all | midnight |
| `every 2 weeks on friday at 5pm` | Quartz, New York | 6pm after the spring clock change |

Root causes:

1. The parser searches for patterns independently and ignores text that no pattern used.
2. The Unix and NCrontab builders ignore the fields they cannot express.
3. The Quartz builder picks a trigger type by unit alone, then uses only part of the schedule.
4. Documented defaults were never fully implemented, and some came from a wrong assumption that
   cron counts from when a schedule was created.

## Shared rules

### Parser

- Replace the independent pattern searches with one parser that must account for every word.
  Anything left over is an error that quotes the text.
- Values out of range are errors, never skipped (`at hours 9,25`).
- Dates that never occur are errors (`february 30`). All three engines accept them and never fire.

### Meaning of phrases

The target platform decides what `every` means. Cron counts from the first value of each field:
minute 0, hour 0, the 1st, January. Cron has no week field, so weeks follow `@weekly`.

The platform fills in what a phrase leaves open. It never contradicts what the phrase says: `every
week` names no day, so cron may choose Sunday, but `every 2 days` states a gap that `*/2` breaks.

HumanCron does not override how a target works. The one thing it adds is moving times between the
user's zone and the server's zone, and only for targets that cannot store a zone.

| Phrase | Meaning | Basis |
| --- | --- | --- |
| `every month` | the 1st at midnight | `@monthly` |
| `every year` | January 1 at midnight | `@yearly` |
| `every week` | Sunday at midnight | `@weekly` |
| `every 3 months` | January, April, July, October | `*/3` in the month field |
| `every month on 31` | only months that have a 31st | cron day field |
| `at noon`, `at midnight` | 12:00, 00:00 | DSL specification |
| `3rd to last day` | `L-2` | today's `L-3` is the 4th to last day |

### Even and uneven intervals

Cron restarts its count in every field, so a step is exact only when it divides the field evenly.

| Unit | Exact in cron |
| --- | --- |
| seconds, minutes | divisors of 60 |
| hours | divisors of 24 |
| days | 1 only, because months differ in length |
| weeks | 1 only |
| months | divisors of 12 |
| years | 1 only |

An interval of seconds, minutes, hours or months that equals an even interval of a larger unit is that
interval: `every 120 minutes` is every 2 hours. `every 48 hours` is 2 days and `every 24 months` is 2 years,
so they stay errors.
`every 12 months in april` stays an error too, like `every month in april`: it does not say which day.
7 days or 168 hours with a weekday are a week on every target: `every 7 days on monday` is every Monday. `every 7 days` alone stays an error in cron.

Everything else is an error in cron, including `every 45 minutes`, `every 7 days` and
`every 2 days`. The error suggests a phrase that does work. Quartz expresses these natively
in other ways.

Cron's own step stays available through the range wording, which states the restart:
`every 2 days between the 1st and 31st of each month`.

### Words without effect

An accepted phrase has no words that change nothing, unless they only say what would happen anyway, such as `every day at midnight`. So strict refuses a time
next to an interval of 1 second or 1 minute, and next to `every hour` (or 60 minutes) when the time is on the full hour. `every hour at 9am` runs 24 times a day with and without
the time. The error suggests `every day at 9am`, and for minutes and seconds also `every minute at hours 9`. `every hour at 9:30am` stays and uses the minute. Longer
intervals stay, because the time says where the count starts. Relaxed leaves the time out and says so.

### Suggestions

A suggestion keeps every part of the phrase that the message does not name as changed: `every month on monday at 9am` suggests `every month on 1st monday at 9am`.
The parser refuses only text it does not understand, contradictions and dates that never occur. Phrases that leave something open are refused for the target, with the
whole phrase kept.

### Windows that wrap

`between 10pm and 6am` goes past midnight, `between the 25th and 5th` past the end of a month, and `between minutes 45 and 15` past the end of an
hour. Schedulers have only the hours of one date: `every monday between 10pm and 6am` runs early on Monday and again late on Monday, never on Tuesday. So
such a window is exact only when the next larger unit is unrestricted:

| Window | Needs |
| --- | --- |
| hours | every day of every month and year |
| dates | every month of every year |
| minutes | every hour of every day |

An interval that skips days, weeks, months or years counts as a restriction. A window that has no run after the wrap is exact too.

A step through dates that wrap is never exact when it has a run after the end of a month: `every 2 days between the 20th and 10th` comes to July 2 after June 30, but to August 1
after July 30. Cron has the same dates in every month. This is counted from the real start date with the real length of each month, before looking for a run after the
wrap: `every 5 days between the 16th and 3rd` has none after a 31st, but December 1 after November 26. In a month without the first date, the range starts on the 1st. Strict
refuses on every target and in every Quartz form, and offers the list of dates as a different choice. Relaxed runs the same dates in every month, with a warning. A step
without such a run stays exact (`every 20 days between the 20th and 5th`), and so does a step of 1.

Otherwise strict refuses on every target and in every Quartz form, says what would run, and suggests the list (`every monday at hours 0-6,22,23`), which does not
sound like one night. Relaxed runs the hours of each date, with a warning that says so. Cron to text uses the list.

### Strict and relaxed

The caller picks a `TranslationMode` in `ScheduleParserOptions`. `Strict` is the default. This document
describes strict behavior everywhere else.

| Mode | Result |
| --- | --- |
| `Strict` | exactly what the phrase says, or an error |
| `Relaxed` | exactly what the phrase says, or the closest schedule the target can run, always with a warning |

Relaxed refuses only two things: text HumanCron does not understand (`every blursday`, `at 25:00`), and
schedules below `MinInterval`. It never returns `NotSupportedByTarget`. `MinInterval` is checked against
the schedule that will run, never against the wording, in both modes.

"Closest" is decided in this order:

1. How often it runs.
2. The day.
3. The time.

On a tie, the schedule that runs less often wins. The result depends only on the phrase, the target and
the time zones, never on the date of the conversion beyond today's zone difference.

For a range of days this is measured on real dates. A schedule that skips a month or year the phrase can reach, or runs
outside the range, is never the result, unless no day of the range ever occurs. Exactly what a phrase says stays, also when
it skips months: every 24 days from the 31st are the 31st.

| Situation | Relaxed result |
| --- | --- |
| Day 29, 30 or 31, or a date that never occurs (`february 30`) | last day of the month, or the 28th where the target has no last day or cannot combine it with other days. Quartz can (`15,L`), Hangfire cannot |
| Uneven interval that fits the field | the target's own step: `*/2` days, `*/45` minutes |
| The same, but the step would run more than 1.5 times as often as asked (`every 59 minutes`) | once per next larger unit: every hour |
| Interval larger than the field (`every 90 minutes`) | the nearest interval in the next larger unit: every 2 hours |
| Interval that is a whole larger unit (`every 7 days`, `every 14 days`) | that unit: weekly on Sunday, or like `every 2 weeks` |
| Uneven interval with a weekday, month, window or time | the same, and the other parts stay: `every 90 minutes between 9am and 5pm` is every 2 hours in that window |
| `every 2 weeks`, `every 3 weeks` with weekdays | weekdays 1 and 3, or 1 and 4, of the month; on Unix, as many days as there are weekdays, from the 1st and 15th, or the 1st and 22nd: 1 and 15 for Monday, 1 to 5 and 15 to 19 for weekdays |
| `every 2 weeks`, `every 3 weeks` without weekdays | days 1 and 15, or 1 and 22 |
| `every 4 weeks` | monthly; longer gaps use the nearest number of months that divides 12 |
| Several years | every year |
| A year limit the target lacks | the same schedule every year |
| Seconds on Unix | every minute, or the nearest whole number of minutes |
| A day of the month, or a list of them, together with a weekday (`every month on 15 on monday`) | the day of the month |
| A range of days together with a weekday (`every monday between the 1st and 7th`) | those weekdays among those days (`1-7 * 1`), with a warning that says how it was read. A weekday that the range has in every year is not lost by skipping days, unless a date comes closer to the asked rate; on Unix, dates of the range at about the same rate |
| Uneven days with weekdays (`every 2 days on weekdays`) | the interval first, then the weekdays stay: `*/2 * 1-5`. Every 30 days on Monday is the first Monday of every month. On Unix, evenly spread dates at about the asked rate: n days on k weekdays is about every 7n/k days |
| Weeks, or days longer than the range, with a range of days (`every 4 weeks between the 1st and 7th`) | once in the range in each month, or the nearest number of months. With a weekday, on that weekday where the target can. On Unix, a weekday in a range shorter than a week runs on a date, in fewer months, about as often as the range has the weekday |
| `every year on monday`, `every month in january` | the first Monday of January, January 1 |
| `every year on last day` and other "last" days without a month | December |
| `every 3 months on april 10` | every April 10 |
| `every month on monday`, `every month on weekdays` | the first Monday, the first weekday; the 1st on Unix |
| `every hour at 9am`, `every minute at 9am` | every hour, every minute, without the time |
| `every 2 days between the 20th and 10th` | the same dates in every month: 1, 3, 5, 7, 9, 20, 22 to 30 |
| Nth weekday on Unix | the first day it can fall on: 1, 8, 15, 22; the 28th for the 5th and last |
| Last weekday of the month on NCrontab (`last monday`) | the 4th |
| Last day, `3rd to last day` without `L` | 28, and 28 minus the offset |
| Nearest weekday without `W` | the day itself |
| A zone conversion that cron cannot express | the correct day, at the nearest time still inside that day on the server |

Quartz needs few of these, because its recurrence rules and calendar intervals are exact. There, relaxed
changes only the first row, the missing weekday, and combinations Quartz refuses. Measured: recurrence
rules run the last day of every 5th month and the last day of February every 2 years.

The fluent builder and the Hangfire `AddOrUpdate` text methods are always strict, because they have no
way to return a warning. A caller who wants relaxed there converts the phrase first.

### Errors

`ParseResult.Error` gains a reason so that callers can react without reading the message:

| Reason | Meaning |
| --- | --- |
| `NotUnderstood` | the phrase is not valid HumanCron language |
| `NotSupportedByTarget` | the phrase is valid, but this target cannot express it, or it leaves something open that no target decides (which Monday) |
| `BelowMinInterval` | the schedule runs more often than `MinInterval` allows |

The message names the part that failed.

### Warnings

`ParseResult.Success` gains a list of warnings, empty by default. Each has a kind (enum) and a
message that can be shown to a user. An error means there is no usable result. A warning means the
result is usable, but the caller should know something. There are four kinds:

- A clock change between the user's zone and the server's zone will move the run time. Zones with a
  fixed difference give no warning.
- The schedule needs a start time that the returned type cannot carry (`ToQuartzSchedule`).
- Some months or years are skipped, because the date or weekday does not occur in them (the 31st,
  February 29, the 5th Monday). Given in both modes.
- Relaxed changed the schedule. The message says what was asked, what will run and why: `Unix cron
  cannot run every 2 years. This runs every year on April 10.` There is one for each change, and every part of the phrase that is
  lost or changed is named.

README examples show how to read warnings.

### Output

- Use the plainest syntax the target accepts. No nicknames, no wrapped ranges, no `14/6`.
- Each target must account for every part of the parsed schedule or return an error. Adding a new
  part without handling it in a target must fail a test.

### Cron to text

- The text states what the cron really does: `*/45 * * * *` becomes
  `every hour at minutes 0,45`, and `0 0 */10 * *` becomes
  `every month on the 1st, 11th, 21st, 31st`.
- Prefer the wording from which a reader guesses the right number of runs: `0 9 1-15 */3 *` is `every day between the 1st and 15th at 9am in
  january,april,july,october`, not `every 3 months between the 1st and 15th`.
- Steps with many values use the range wording instead of a list: `0 0 */2 * *` becomes
  `every 2 days between the 1st and 31st of each month`.
- Accept an optional time zone for the reader. Without one, the text states the server's time. With
  one, the hour and the day both move, and the clock change warning applies: `0 6 * * 2` on a UTC
  server reads as `every monday at 11pm` in Phoenix.
- A step must never be dropped. Today `0 0 1 */3 *` reads as `every month on the 1st at 12am`.
- If no phrase describes the cron exactly, return an error.
- Versions of Quartz disagree about a step behind a name (`MON-FRI/2`, `JAN/3`) and about every day together with L or W (`*,L`). Those are errors on every version, and
  the message says what to write instead. Measured with 4.0.0, 4.10.1 and 4.11.0.

## Platforms

Measured on 2026-12-31 with Quartz 4.0.0 and 4.10.1, Hangfire.Core 1.8.25 and NCrontab 3.4.0.
Unix facts come from the macOS `crontab(5)` manual (Vixie cron). No Unix engine was run.

| Feature | Unix | NCrontab | Hangfire | Quartz cron |
| --- | --- | --- | --- | --- |
| Fields | 5 | 5 or 6 | 5 or 6 | 6 or 7 |
| Sunday | 0 or 7 | 0 | 0 or 7 | 1 |
| Seconds | no | yes | yes | yes |
| Year | no | no | no | yes |
| `L`, `L-n`, `LW`, `nW`, `#` | no | no | yes | yes |
| Day of month and weekday together | either matches | both match | both match | either matches |
| Wrapped range (`FRI-MON`) | not documented | accepted, wrong days | yes | yes |
| Oversized step (`*/90` minutes) | not documented | accepted, runs hourly | rejected | rejected |
| Carries a time zone | no | no | yes, in job options | yes |

NCrontab is the only target where "both match" is used: `1st monday` is days 1 to 7 and Monday, and the
2nd to 5th follow the same way (the 5th is days 29 to 31). A phrase that combines a day of the month with a weekday is an error.

`every month on monday` means once a month but does not say which Monday. Measured: no target picks
one. Given only "Monday", cron and recurrence rules both run every Monday. So it is an error that asks
which Monday.

### 1. Unix

- The target is Vixie-style crontab, as on common Linux distributions and macOS.
- Errors: seconds, years, last day, nth weekday, nearest weekday, uneven intervals. The last day of months that always have the same length is a date, also in
  NCrontab: `every month on last day in june` is June 30.
- Weekdays are written as numbers. The manual does not allow ranges or lists of names.
- When the user's zone differs from the server's, the day must move with the hour: Monday 11pm in
  Phoenix is `0 6 * * 2` in UTC. Hour lists and ranges must move too, and so must the month:
  January 1 at midnight in Tokyo is `0 15 31 12 *` in UTC. Return an error only when no cron of the target
  runs at exactly the moved times, such as the last day of every month (the 1st at midnight, from Chicago
  to Phoenix).
- A converted time uses today's difference between the zones. If that difference changes during the
  year, the result succeeds with a warning that says when and how the run time will move.

### 2. NCrontab

- Same as Unix, plus seconds and the 1st to 5th weekday of the month. Sunday is always 0.
- NCrontab silently accepts wrapped ranges and oversized steps with the wrong meaning, so HumanCron
  must never emit them.
- Same time zone conversion and warning as Unix.

### 3. Hangfire

- Becomes its own target instead of using the NCrontab converter.
- Adds last day, nth weekday and nearest weekday natively.
- `weekday nearest the 31st` skips short months in Hangfire, but uses their last weekday in Quartz.
  This must be documented.
- Today times are converted to the server's zone, while `RecurringJobOptions.TimeZone` defaults to
  UTC. Jobs run at the wrong hour unless the server is in UTC or the caller sets the zone.
- Convert nothing. Hangfire stores a zone with each job, so pass it through the job options. The zone
  is, in order: the user's zone given with the phrase or the fluent schedule, the zone in the
  caller's job options, UTC. UTC is Hangfire's own default.
- The text methods gain a way to pass the user's zone. They have none today.
- No clock change warning is needed.

### 4. Quartz

Quartz has three native forms. Use the first one that says the phrase exactly, otherwise return an
error.

1. **Cron trigger**, whenever cron is exact.
2. **Recurrence rule** (RFC 5545, `RecurrenceScheduleBuilder`, in Quartz since 4.0.0) for uneven
   intervals of days, weeks, months and years. Measured: it keeps the hour when clocks change, and
   runs `every 2 weeks on friday`, `every 2 weeks on monday,thursday`, `every 2 weeks on weekdays`,
   `every 2 weeks on monday in january`, `every 5 months on 3rd friday` and `every 10 days`. Weeks
   start on Monday, as Quartz does, see below.
3. **Calendar interval** for uneven intervals of seconds, minutes and hours, such as
   `every 45 minutes`. Measured: recurrence rules misplace these when clocks change.

- HumanCron does what the platform does. Recurrence rules start the week on Monday by default (RFC 5545), and so does Quartz: measured with 4.0.0 and 4.11.0, every
  rule without `WKST` runs like the same rule with `WKST=MO`. So intervals of several weeks count weeks from Monday, and the rule has no `WKST`:
  `every 2 weeks on friday,sunday`, created on Tuesday, January 5, 2027, is January 8, 10, 22 and 24. `every week` is Sunday, because it is cron. `every 2 weeks`
  without a day counts from the start of the trigger.
- One exception, because the phrase itself says that the days are one stretch: when the weekdays contain both Sunday and Monday, the week starts on the first day of
  that row: `FR` for `friday-monday`, `SA` for `saturday,sunday,monday`, `SU` for `sunday,monday` and `sunday-tuesday`. All seven days are no row. Every written form
  counts the same way.
- A rule with another week start has a phrase only when the phrase gives the same runs. Otherwise the error says the schedule and the day on which its weeks start. Text
  names the days in the order of their week: `every 2 weeks on friday,sunday`.
- `every 5 months on 31` skips months without a 31st, like cron. Several years on February 29 start on
  the next February 29 and skip counted years without one, with a warning. An interval that would run only
  once within 100 years is an error. Quartz fails when it finds no next run.
- Several years fill in what is missing like `every year`: `every 2 years on the 15th` is January 15.
  `every 2 years` alone counts from the start of the trigger.
- A year limit on an uneven interval of days, weeks or months starts the trigger in that year and ends
  the recurrence rule with `UNTIL`. Measured: it stops as expected. Calendar intervals have no end, so
  a year limit on uneven seconds, minutes or hours is an error; relaxed drops the year.
- An uneven interval needs a start time, but `ToQuartzSchedule` returns only a schedule. It succeeds
  with a warning that points to `CreateTriggerBuilder`. It must not be an error, because callers use
  it to validate what a user typed.
- The user's zone is stored with the trigger, so nothing is converted and no warning is needed.
- When the phrase names a day or time, the trigger starts at the next time that fits. Otherwise
  HumanCron sets no start time and Quartz starts counting when the trigger is created, as it does
  natively. Callers can set their own with `StartAt`.
- An app that recreates its triggers restarts the count. That is the app's responsibility; it is
  documented, with no warning.

## Tests

- Matrix per platform: phrase, expected output or expected error reason.
- The same for relaxed, with the expected warning. Every phrase the parser accepts must succeed in
  relaxed on every target, and every difference from strict must carry a warning.
- Run every accepted output through the platform's real engine and compare consecutive fire times,
  in New York and in Phoenix. Unix output is limited to syntax whose meaning all engines share, so
  it is checked with the 5-field Hangfire parser.
- Matrix for cron to text to cron that compares fire times.
- Rows that assume the old defaults change with this spec (`every week`, `every 3 months`,
  `every 2 years`). Existing tests that require a calendar interval for `every month` change too.
- `INTEGRATION.md` has clock changes for Quartz backwards. Measured: cron triggers keep the hour, and
  calendar intervals of a day or more drift by default.
- Cover the fluent builder and `MinInterval`. From reading the code, `every 5 minutes on monday`
  counts as a daily schedule and passes a 15 minute floor; this needs a test first.

## Delivery

One branch and one release, in this order: package updates, error reasons, parser, Unix, NCrontab,
Hangfire, Quartz, relaxed mode, cron to text, documentation. Each platform is finished with its matrix green
before the next one starts.

Suggested version: 0.11.0, marked as breaking. No compatibility layer. The release notes list the
phrases whose fire times change and the phrases that are now refused. They also say that
upgrading does not repair triggers already saved in a persistent Quartz store: apps must recreate
them.
