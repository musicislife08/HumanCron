# HumanCron language

This is everything a schedule phrase can say. Every word must belong to one of the parts below. Text that belongs to none is an error that quotes it.

The examples are for a user and a server in the same time zone. A test runs all of them.

## Rules for all phrases

- A phrase starts with `every`, or with `on` and a day of the month.
- After that, the parts can be in any order. Each part can be used once.
- Upper and lower case mean the same. Commas and extra spaces between parts, and a period at the end, are ignored.
- Names of days and months can be short: `mon`, `tues`, `jan`. Days can be plural: `mondays`. Text made from cron always has the full names.

| Phrase | Unix | Quartz |
| --- | --- | --- |
| `every day in january at 9am`, `every day at 9am in january`, `Every day, at 9AM, in jan.` | `0 9 * 1 *` | `0 0 9 * 1 ?` |

## How often

`every`, an optional number from 1 to 1000, and `second`, `minute`, `hour`, `day`, `week`, `month` or `year`, singular or plural. `every` with days of the week is weekly.

| Phrase | Unix | Quartz |
| --- | --- | --- |
| `every minute` | `* * * * *` | `0 * * * * ?` |
| `every 15 minutes` | `*/15 * * * *` | `0 */15 * * * ?` |
| `every hour`, `every 60 minutes` | `0 * * * *` | `0 0 * * * ?` |
| `every 2 hours`, `every 120 minutes` | `0 */2 * * *` | `0 0 */2 * * ?` |
| `every day`, `every 24 hours` | `0 0 * * *` | `0 0 0 * * ?` |
| `every week` | `0 0 * * 0` | `0 0 0 ? * SUN` |
| `every month` | `0 0 1 * *` | `0 0 0 1 * ?` |
| `every 3 months` | `0 0 1 */3 *` | `0 0 0 1 */3 ?` |
| `every year`, `every 12 months` | `0 0 1 1 *` | `0 0 0 1 1 ?` |
| `every 30 seconds` | refused | `*/30 * * * * ?` |

### What a phrase leaves open

Cron starts at the first value of each field, and so does HumanCron: midnight, Sunday, the 1st, January. The day on which you convert the phrase does not matter.

| Phrase | Unix | Meaning |
| --- | --- | --- |
| `every week at 2pm` | `0 14 * * 0` | Sunday |
| `every month at 2pm` | `0 14 1 * *` | The 1st |
| `every 6 months` | `0 0 1 */6 *` | January 1 and July 1 |
| `every year on the 15th` | `0 0 15 1 *` | January 15 |
| `every year in april` | `0 0 1 4 *` | April 1 |

### Even and uneven intervals

Cron starts counting again in each field. An interval is exact in cron only when it divides the next larger unit evenly:

| Unit | Exact in cron |
| --- | --- |
| Seconds, minutes | 1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30, and whole minutes or hours |
| Hours | 1, 2, 3, 4, 6, 8, 12, 24 |
| Days, weeks, years | 1 |
| Months | 1, 2, 3, 4, 6, 12 |

With a day of the week, 7 days are a week: `every 7 days on monday` is every Monday. `every 7 days` alone does not say on which day to start.

Unix, NCrontab and Hangfire refuse the others in strict mode. Quartz can run them, but not with a cron trigger:

| Phrase | Unix | NCrontab | Hangfire | Quartz |
| --- | --- | --- | --- | --- |
| `every 45 minutes`, `every 90 minutes`, `every 5 hours` | refused | refused | refused | calendar interval |
| `every 45 minutes at 9am` | refused | refused | refused | calendar interval |
| `every 2 days`, `every 7 days`, `every 10 days`, `every 48 hours` | refused | refused | refused | recurrence rule |
| `every 7 days on monday` | `0 0 * * 1` | `0 0 0 * * 1` | `0 0 * * 1` | `0 0 0 ? * MON` |
| `every 2 weeks`, `every 2 weeks on monday,thursday` | refused | refused | refused | recurrence rule |
| `every 2 weeks on friday in january`, `every 2 weeks on friday in year 2027` | refused | refused | refused | recurrence rule |
| `every 5 months on the 15th`, `every 2 years on april 10` | refused | refused | refused | recurrence rule |
| `every 45 minutes on monday`, `every 45 minutes in year 2027`, `every 10 days on monday` | refused | refused | refused | refused |

In Quartz, an interval alone, such as `every 2 days` or `every 2 weeks`, counts from the start of the trigger. When the phrase names a day or a time, the count starts at the next time that fits. See [Quartz](INTEGRATION.md#quartznet) in the integration guide.

### Cron's own step

If you want what `*/2` does in cron, say the range in which it counts. The count starts again in every range:

| Phrase | Unix | Quartz |
| --- | --- | --- |
| `every 2 days between the 1st and 31st of each month` | `0 0 1-31/2 * *` | `0 0 0 1-31/2 * ?` |
| `every 45 minutes between 0 and 59 of each hour` | `0-59/45 * * * *` | `0 0-59/45 * * * ?` |
| `every 5 hours between hours 0 and 23` | `0 0-23/5 * * *` | `0 0 0-23/5 * * ?` |
| `every 5 minutes between 0 and 30 of each hour` | `0-30/5 * * * *` | `0 0-30/5 * * * ?` |
| `every 3 days between the 1st and 15th` | `0 0 1-15/3 * *` | `0 0 0 1-15/3 * ?` |

## Time of day

| Write | Phrase | Unix | Quartz |
| --- | --- | --- | --- |
| 12-hour time | `every day at 2pm`, `every day at 2:00 pm` | `0 14 * * *` | `0 0 14 * * ?` |
| 24-hour time | `every day at 14:30` | `30 14 * * *` | `0 30 14 * * ?` |
| A name | `every day at noon` | `0 12 * * *` | `0 0 12 * * ?` |
| Several hours | `every day at hours 9,12,15-17` | `0 9,12,15-17 * * *` | `0 0 9,12,15-17 * * ?` |
| Several minutes | `every hour at minutes 0,15,40` | `0,15,40 * * * *` | `0 0,15,40 * * * ?` |
| Both | `every day at hours 9,17 at minutes 30` | `30 9,17 * * *` | `0 30 9,17 * * ?` |
| A range of minutes | `every hour between minutes 0 and 30` | `0-30 * * * *` | `0 0-30 * * * ?` |

With an interval of several minutes or hours, a time says where the count starts. It does not limit the schedule to that time. With `every hour`, it can only say the minute:

| Phrase | Unix | Quartz |
| --- | --- | --- |
| `every 6 hours at 2pm` | `0 2,8,14,20 * * *` | `0 0 2,8,14,20 * * ?` |
| `every 30 minutes at 9:10am` | `10,40 * * * *` | `0 10,40 * * * ?` |
| `every hour at 9:30am` | `30 * * * *` | `0 30 * * * ?` |

`every hour at 9am` and `every minute at 9am` are refused, because the time would change nothing. See [Phrases that miss a detail](#phrases-that-miss-a-detail).

### Windows of hours

`between 9am and 5pm` ends at 5pm exactly. `between hours 9 and 17` includes the whole hour that starts at 5pm. Cron can stop only at the end of an hour, so the first form works when nothing would run after 5pm.

| Phrase | Unix | Meaning |
| --- | --- | --- |
| `every hour between 9am and 5pm`, `every hour between hours 9 and 17` | `0 9-17 * * *` | 9am to 5pm |
| `every 2 hours between 9am and 5pm` | `0 9-17/2 * * *` | 9am, 11am, 1pm, 3pm, 5pm |
| `every 15 minutes between 9am and 5pm` | refused | It would also run at 5:15pm, 5:30pm and 5:45pm |
| `every 15 minutes between hours 9 and 16` | `*/15 9-16 * * *` | 9am to 4:45pm |
| `every 15 minutes between hours 9 and 17` | `*/15 9-17 * * *` | 9am to 5:45pm |

`every day between 9am and 5pm` runs every hour in the window. So does any phrase with a window and no interval of its own in minutes or hours.

### Windows that wrap

A window can go past midnight, past the end of an hour or past the end of a month, but only when nothing limits the next larger unit:

| Phrase | Unix | Quartz |
| --- | --- | --- |
| `every day between 10pm and 6am` | `0 0-6,22,23 * * *` | `0 0 0-6,22,23 * * ?` |
| `every hour between minutes 45 and 15` | `0-15,45-59 * * * *` | `0 0-15,45-59 * * * ?` |
| `every month between the 25th and 5th` | `0 0 1-5,25-31 * *` | `0 0 0 1-5,25-31 * ?` |

`every monday between 10pm and 6am` is refused. It sounds like one night, from Monday to Tuesday. But schedulers take the hours from one date: they would run early on Monday, from midnight to 6am, and again late on Monday. If that is what you want, write a list:

| Phrase | Write instead | Why |
| --- | --- | --- |
| `every monday between 10pm and 6am` | `every monday at hours 0-6,22,23` | The second half of the night is on Tuesday |
| `every day between the 25th and 5th in january` | `every month on the 1-5,25-31 in january` | The days after the 31st are in February |
| `every day at hours 9 between minutes 45 and 15` | `every day at hours 9 at minutes 0-15,45-59` | The last minutes are in the next hour |
| `every 2 days between the 20th and 10th` | `every month on the 1st, 3rd, 5th, 7th, 9th, 20th, 22nd, 24th, 26th, 28th, 30th` | After June 30 comes July 2, but after July 30 comes August 1. Schedulers have the same dates in every month, so the list runs on both June 30 and July 1 |

## Days of the week

| Write | Phrase | Unix | Quartz |
| --- | --- | --- | --- |
| One day | `every monday`, `every mon`, `every day on monday` | `0 0 * * 1` | `0 0 0 ? * MON` |
| A list | `every monday,wednesday,friday at 9am` | `0 9 * * 1,3,5` | `0 0 9 ? * MON,WED,FRI` |
| A range | `every tuesday-thursday` | `0 0 * * 2-4` | `0 0 0 ? * TUE-THU` |
| A range over the weekend | `every friday-monday` | `0 0 * * 0,1,5,6` | `0 0 0 ? * SUN,MON,FRI,SAT` |
| Monday to Friday | `every weekday`, `every day on weekdays`, `every day between monday and friday` | `0 0 * * 1-5` | `0 0 0 ? * MON-FRI` |
| Saturday and Sunday | `every weekend`, `every day on weekends` | `0 0 * * 0,6` | `0 0 0 ? * SUN,SAT` |
| With an interval | `every hour on monday` | `0 * * * 1` | `0 0 * ? * MON` |

## Days of the month

These need an interval of months or years. Without an interval they are monthly.

| Write | Phrase | Unix | Quartz |
| --- | --- | --- | --- |
| A date | `every month on 15`, `every month on the 15th`, `on 15` | `0 0 15 * *` | `0 0 0 15 * ?` |
| A list | `every month on the 1st and 15th`, `every month on the 1st, 15th` | `0 0 1,15 * *` | `0 0 0 1,15 * ?` |
| Ranges in a list | `every month on the 1st-4th,8th-10th`, `every month on the 1-4,8-10` | `0 0 1-4,8-10 * *` | `0 0 0 1-4,8-10 * ?` |
| A range | `every month between the 1st and 15th`, `every day between the 1st and 15th` | `0 0 1-15 * *` | `0 0 0 1-15 * ?` |
| A range with hours | `every hour between the 1st and 15th` | `0 * 1-15 * *` | `0 0 * 1-15 * ?` |

Special days work on some schedulers only. `on the last day` and `on last day` mean the same.

| Phrase | Unix | NCrontab | Hangfire | Quartz |
| --- | --- | --- | --- | --- |
| `every month on last day`, `on last day` | refused | refused | `0 0 L * *` | `0 0 0 L * ?` |
| `every month on day before last`, `every month on 2nd to last day` | refused | refused | `0 0 L-1 * *` | `0 0 0 L-1 * ?` |
| `every month on 3rd to last day` | refused | refused | `0 0 L-2 * *` | `0 0 0 L-2 * ?` |
| `every month on last weekday` | refused | refused | `0 0 LW * *` | `0 0 0 LW * ?` |
| `every month on weekday nearest the 15th` | refused | refused | `0 0 15W * *` | `0 0 0 15W * ?` |
| `every month on last friday` | refused | refused | `0 0 * * 5L` | `0 0 0 ? * FRIL` |
| `every month on 3rd friday` | refused | `0 0 0 15-21 * 5` | `0 0 * * 5#3` | `0 0 0 ? * FRI#3` |

The last day is the 1st to last day, so in January the 3rd to last day is the 29th.

When the phrase names months that always have the same length, the last day is a date, which every scheduler can run:

| Phrase | Unix | NCrontab | Hangfire | Quartz |
| --- | --- | --- | --- | --- |
| `every month on last day in june` | `0 0 30 6 *` | `0 0 0 30 6 *` | `0 0 L 6 *` | `0 0 0 L 6 ?` |
| `every month on last day in march,june,september,december` | refused | refused | `0 0 L 3,6,9,12 *` | `0 0 0 L 3,6,9,12 ?` |

`every 3 months on last day` is the end of January, April, July and October. For the ends of quarters, write `every month on last day in march,june,september,december`.

Months without the day are skipped, with a `SkipsDates` warning:

| Phrase | Hangfire | Warning | Quartz | Warning |
| --- | --- | --- | --- | --- |
| `every month on the 31st` | `0 0 31 * *` | There is no 31st in February, April, June, September and November. Those runs are skipped. | `0 0 0 31 * ?` | There is no 31st in February, April, June, September and November. Those runs are skipped. |
| `every month on 5th friday` | `0 0 * * 5#5` | Not every month has a 5th Friday. Months without one are skipped. | `0 0 0 ? * FRI#5` | Not every month has a 5th Friday. Months without one are skipped. |
| `every month on weekday nearest the 31st` | `0 0 31W * *` | There is no 31st in February, April, June, September and November. Those runs are skipped. | `0 0 0 31W * ?` | There is no 31st in February, April, June, September and November. Those runs happen on the last weekday of the month instead. |

In the last row, Hangfire and Quartz read the same cron in different ways. Use `every month on last weekday` to get the same days on both.

## Months

| Write | Phrase | Unix | Quartz |
| --- | --- | --- | --- |
| One month | `every day in january`, `every day in jan` | `0 0 * 1 *` | `0 0 0 * 1 ?` |
| A list | `every day in january,april,july,october` | `0 0 * 1,4,7,10 *` | `0 0 0 * 1,4,7,10 ?` |
| A range | `every day between january and march`, `every day in january-march` | `0 0 * 1-3 *` | `0 0 0 * 1-3 ?` |
| With a date | `on january 15th`, `every year on january 15th`, `every month on the 15th in january` | `0 0 15 1 *` | `0 0 0 15 1 ?` |
| With hours | `every hour on january 1st` | `0 * 1 1 *` | `0 0 * 1 1 ?` |

A range of months cannot go past December. Write `every day in november,december,january,february`.

## Years

`in year` and four digits. Only Quartz has years.

| Phrase | Unix | NCrontab | Hangfire | Quartz |
| --- | --- | --- | --- | --- |
| `every day at 9am in year 2027` | refused | refused | refused | `0 0 9 * * ? 2027` |

A year that has passed is refused.

## What is refused

### Text that is not understood

The reason is `NotUnderstood`. Relaxed mode refuses these too, except the last one, where it uses the end of February.

| Phrase | Message |
| --- | --- |
| `every day in summer` | Could not understand "in summer". |
| `every day at 9am except sunday` | Could not understand "except sunday". |
| `every day at 9am and 5pm` | Could not understand "and 5pm". Try "every day at hours 9,17". |
| `every monday and thursday at 9am` | Could not understand "and thursday at 9am". Try "every monday,thursday at 9am". |
| `on monday` | "on monday" does not say how often to run. Start with "every". Try "every monday". |
| `every day at 25:00` | Invalid hour for 24-hour format: 25 (must be 0-23) |
| `every day at hours 9,25` | Hours must be 0-23, got: 25 |
| `every 1 hour 30 minutes` | Could not understand "30 minutes". |
| `every monday on tuesday` | "on tuesday" gives the day of the week a second time. A schedule can have only one. |
| `every 5 minutes at minutes 0,30` | "every 5 minutes" and "at minutes 0,30" contradict each other. Use only one of them. |
| `every day on the 15th` | Day-of-month ("on the 15th") needs an interval in months or years, for example "every month on the 15th". |
| `every month on february 30` | There is no day "february 30", so it would never run. |

Text that does not start with `every` or `on` is refused too, such as `between monday and friday at 9am` or `at 9am every weekday`.

### Phrases that miss a detail

The reason is `NotSupportedByTarget`. Strict mode asks for the detail. Relaxed mode picks the first day that fits, and leaves out a time that changes nothing, with a warning.

| Phrase | Write instead | Why |
| --- | --- | --- |
| `every month on monday` | `every month on 1st monday` | Which Monday? |
| `every month on monday at 9am` | `every month on 1st monday at 9am` | Which Monday? |
| `every month on weekdays` | `every month on the 1st` | Which weekday? |
| `every year on monday` | `every year on 1st monday in january` | Which Monday of which month? |
| `every month in january` | `every month on the 1st in january`, `every day in january` | The 1st, or every day? |
| `every year on last day` | `every year on last day in december` | The last day of which month? |
| `every hour at 9am` | `every day at 9am` | Once a day, or 24 times? |
| `every minute at 9am` | `every day at 9am`, `every minute at hours 9` | Once a day, or in every minute of that hour? |

### Parts that do not go together

| Phrase | Write instead | Why |
| --- | --- | --- |
| `every month on 15 on monday` | `every month on 15`, `every monday` | Schedulers disagree about a date together with a weekday |
| `every 3 months on april 10` | `every month on the 10th in april` | Both say which months to run in |
| `every hour at 2pm at minutes 15,45` | `every hour at hours 14 at minutes 15,45` | Only in that hour, or in every hour? |

## Relaxed mode

Relaxed mode accepts what a scheduler cannot run and uses the closest schedule. Closest means, in this order: how often it runs, the day, the time.

| Phrase | Unix relaxed | Hangfire relaxed | Quartz relaxed |
| --- | --- | --- | --- |
| `every 30 seconds` | `* * * * *` | `*/30 * * * * *` | `*/30 * * * * ?` |
| `every 45 minutes` | `*/45 * * * *` | `*/45 * * * *` | calendar interval |
| `every 90 minutes` | `0 */2 * * *` | `0 */2 * * *` | calendar interval |
| `every 2 days` | `0 0 */2 * *` | `0 0 */2 * *` | recurrence rule |
| `every 7 days` | `0 0 * * 0` | `0 0 * * 0` | recurrence rule |
| `every 2 weeks on friday` | `0 0 1,15 * *` | `0 0 1-7,15-21 * 5` | recurrence rule |
| `every 2 years on april 10` | `0 0 10 4 *` | `0 0 10 4 *` | recurrence rule |
| `every month on the 31st` | `0 0 28 * *` | `0 0 L * *` | `0 0 0 L * ?` |
| `every month on last friday` | `0 0 28 * *` | `0 0 * * 5L` | `0 0 0 ? * FRIL` |
| `every month on monday` | `0 0 1 * *` | `0 0 * * 1#1` | `0 0 0 ? * MON#1` |
| `every hour at 9am` | `0 * * * *` | `0 * * * *` | `0 0 * * * ?` |
| `every 3 days between the 25th and 5th` | `0 0 3,25,28,31 * *` | `0 0 3,25,28,31 * *` | `0 0 0 3,25,28,31 * ?` |
| `every 30 minutes between 9am and 5pm` | `*/30 9-16 * * *` | `*/30 9-16 * * *` | `0 */30 9-16 * * ?` |
| `every monday between 10pm and 6am` | `0 0-6,22,23 * * 1` | `0 0-6,22,23 * * 1` | `0 0 0-6,22,23 ? * MON` |

Every result that differs from the phrase has an `Adjusted` warning that says what was asked, what will run, and why.

## Text from cron

The text runs at exactly the same times as the cron. It uses the wording of this document, always with full names.

| Unix cron | Text |
| --- | --- |
| `* * * * *` | `every minute` |
| `30 * * * *` | `every hour at minutes 30` |
| `*/7 * * * *` | `every 7 minutes between 0 and 59 of each hour` |
| `*/15 9-17 * * *` | `every 15 minutes between hours 9 and 17` |
| `0 9-17 * * 1-5` | `every weekday between hours 9am and 5pm` |
| `0 9 * * 0,6` | `every weekend at 9am` |
| `0 0 */10 * *` | `every month on the 1st, 11th, 21st, 31st at 12am` |
| `0 0 */2 * *` | `every 2 days between the 1st and 31st of each month` |
| `0 9 1-15 */3 *` | `every day between the 1st and 15th at 9am in january,april,july,october` |
| `0 1 1 1 *` | `every year on january 1st at 1am` |
| `@daily` | `every day at 12am` |
| `0 9 1,15 1 1-5` | error: No HumanCron phrase says exactly this schedule. It runs at 9am, every Monday to Friday in January and also every year on the 1st and 15th of January. |

| Quartz cron | Text |
| --- | --- |
| `0 0 9 L-2 * ?` | `every month on the 3rd to last day at 9am` |
| `0 0 9 15W * ?` | `every month on the weekday nearest the 15th at 9am` |
| `0 0 9 ? * 6#3` | `every month on the 3rd friday at 9am` |
| `0 0 9 ? * 6L` | `every month on the last friday at 9am` |
| `0 0 12 * * ? 2027` | `every day at 12pm in year 2027` |

| Hangfire cron | Text |
| --- | --- |
| `*/30 * * * * *` | `every 30 seconds` |
| `0 9 L * *` | `every month on the last day at 9am` |
| `0 9 13 * 5` | error: No HumanCron phrase says exactly this schedule. It runs every Friday that falls on the 13th of every month at 9am. |

Unix cron with a date and a weekday runs on both kinds of days. Hangfire and NCrontab run only on days that are both.

Text for a reader in another time zone moves the hour and the day:

| Unix cron | Server | Reader | Text | Warning |
| --- | --- | --- | --- | --- |
| `0 6 * * 2` | `UTC` | `America/Phoenix` | `every monday at 11pm` | none |
| `0 14 * * *` | `UTC` | `America/New_York` | `every day at 9am` | The time difference between America/New_York and the server (UTC) changes. From March 14, 2027 to November 7, 2027 this will run at 10am instead of 9am. |
