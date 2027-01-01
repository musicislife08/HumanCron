namespace HumanCron.Tests.Matrix;

/// <summary>
/// Phrases and what they must become, shared by every platform matrix. Expected values come from the
/// documented meaning of each phrase and the native schedule translation design, never from what the
/// library currently returns. Conversion time is Tuesday, January 5, 2027, 12:00 UTC.
/// </summary>
internal static class PhraseRows
{
    /// <summary>
    /// Phrase, Unix cron, Quartz cron. Hangfire is the Unix cron. NCrontab is the Unix cron with a
    /// leading "0 ".
    /// </summary>
    public static readonly string[][] Documented =
    [
        // Intervals
        ["every minute", "* * * * *", "0 * * * * ?"],
        ["every 15 minutes", "*/15 * * * *", "0 */15 * * * ?"],
        ["every 30 minutes", "*/30 * * * *", "0 */30 * * * ?"],
        ["every 60 minutes", "0 * * * *", "0 0 * * * ?"],
        ["every hour", "0 * * * *", "0 0 * * * ?"],
        ["every 6 hours", "0 */6 * * *", "0 0 */6 * * ?"],
        ["every 12 hours", "0 */12 * * *", "0 0 */12 * * ?"],
        ["every 24 hours", "0 0 * * *", "0 0 0 * * ?"],
        ["every day", "0 0 * * *", "0 0 0 * * ?"],
        ["every week", "0 0 * * 0", "0 0 0 ? * SUN"],
        ["every week at 2pm", "0 14 * * 0", "0 0 14 ? * SUN"],
        ["every month", "0 0 1 * *", "0 0 0 1 * ?"],
        ["every month at 2pm", "0 14 1 * *", "0 0 14 1 * ?"],
        ["every 3 months", "0 0 1 */3 *", "0 0 0 1 */3 ?"],
        ["every 6 months at 2pm", "0 14 1 */6 *", "0 0 14 1 */6 ?"],
        ["every 12 months", "0 0 1 1 *", "0 0 0 1 1 ?"],
        ["every year", "0 0 1 1 *", "0 0 0 1 1 ?"],
        ["every year at 9am", "0 9 1 1 *", "0 0 9 1 1 ?"],
        ["every year on the 15th", "0 0 15 1 *", "0 0 0 15 1 ?"],
        ["every year in april", "0 0 1 4 *", "0 0 0 1 4 ?"],

        // Time of day
        ["every day at 2pm", "0 14 * * *", "0 0 14 * * ?"],
        ["every day at 14:30", "30 14 * * *", "0 30 14 * * ?"],
        ["every day at 3:30am", "30 3 * * *", "0 30 3 * * ?"],
        ["every day at noon", "0 12 * * *", "0 0 12 * * ?"],
        ["every day at midnight", "0 0 * * *", "0 0 0 * * ?"],
        ["every 6 hours at 2pm", "0 2,8,14,20 * * *", "0 0 2,8,14,20 * * ?"],

        // Days of the week
        ["every monday", "0 0 * * 1", "0 0 0 ? * MON"],
        ["every mon at 9am", "0 9 * * 1", "0 0 9 ? * MON"],
        ["every weekday at 9am", "0 9 * * 1-5", "0 0 9 ? * MON-FRI"],
        ["every day on weekends", "0 0 * * 0,6", "0 0 0 ? * SUN,SAT"],
        ["every day at 2pm on weekdays", "0 14 * * 1-5", "0 0 14 ? * MON-FRI"],
        ["every monday,wednesday,friday at 9am", "0 9 * * 1,3,5", "0 0 9 ? * MON,WED,FRI"],
        ["every tuesday-thursday at 9am", "0 9 * * 2-4", "0 0 9 ? * TUE-THU"],
        ["every friday-monday", "0 0 * * 0,1,5,6", "0 0 0 ? * SUN,MON,FRI,SAT"],
        ["every day between monday and friday", "0 0 * * 1-5", "0 0 0 ? * MON-FRI"],
        ["every hour on monday", "0 * * * 1", "0 0 * ? * MON"],
        ["every 7 days on monday at 9am", "0 9 * * 1", "0 0 9 ? * MON"],
        ["every 168 hours on weekends", "0 0 * * 0,6", "0 0 0 ? * SUN,SAT"],

        // Months
        ["every day in january at 9am", "0 9 * 1 *", "0 0 9 * 1 ?"],
        ["every day between january and march", "0 0 * 1-3 *", "0 0 0 * 1-3 ?"],
        ["every day in january,april,july,october", "0 0 * 1,4,7,10 *", "0 0 0 * 1,4,7,10 ?"],
        ["every weekday in january at 9am", "0 9 * 1 1-5", "0 0 9 ? 1 MON-FRI"],
        ["every monday in december at 2pm", "0 14 * 12 1", "0 0 14 ? 12 MON"],

        // Days of the month
        ["every month on 15", "0 0 15 * *", "0 0 0 15 * ?"],
        ["every month on the 15th at 2pm", "0 14 15 * *", "0 0 14 15 * ?"],
        ["every month on the 1st, 15th at 9am", "0 9 1,15 * *", "0 0 9 1,15 * ?"],
        ["every month on the 1st and 15th", "0 0 1,15 * *", "0 0 0 1,15 * ?"],
        ["every month on the 1st, 15th, and 30th", "0 0 1,15,30 * *", "0 0 0 1,15,30 * ?"],
        ["every month on the 1st,and 15th", "0 0 1,15 * *", "0 0 0 1,15 * ?"],
        ["every month on the 2nd,and 3rd ,and 22nd", "0 0 2,3,22 * *", "0 0 0 2,3,22 * ?"],
        ["every month on the 1-4,8-10", "0 0 1-4,8-10 * *", "0 0 0 1-4,8-10 * ?"],
        ["every month on the 1st-4th,8th-10th", "0 0 1-4,8-10 * *", "0 0 0 1-4,8-10 * ?"],
        ["every month between the 1st and 15th", "0 0 1-15 * *", "0 0 0 1-15 * ?"],
        ["every 3 days between the 1st and 15th of each month", "0 0 1-15/3 * *", "0 0 0 1-15/3 * ?"],
        ["on 15 every month at 2pm", "0 14 15 * *", "0 0 14 15 * ?"],
        ["every 3 months on the 15th at 9am", "0 9 15 */3 *", "0 0 9 15 */3 ?"],
        ["every 3 months on 1 at 9am", "0 9 1 */3 *", "0 0 9 1 */3 ?"],
        ["every 3 months on the 1st, 15th at 9am", "0 9 1,15 */3 *", "0 0 9 1,15 */3 ?"],
        ["every 3 months between the 1st and 15th", "0 0 1-15 */3 *", "0 0 0 1-15 */3 ?"],
        ["on 15 every 2 months at 9am", "0 9 15 */2 *", "0 0 9 15 */2 ?"],

        // Month and day together
        ["every month on january 1st at 1am", "0 1 1 1 *", "0 0 1 1 1 ?"],
        ["every month on april 10th at 9am", "0 9 10 4 *", "0 0 9 10 4 ?"],
        ["every year on april 10 at 9am", "0 9 10 4 *", "0 0 9 10 4 ?"],
        ["every year on dec 25th", "0 0 25 12 *", "0 0 0 25 12 ?"],
        ["every month on the 15th in january,april", "0 0 15 1,4 *", "0 0 0 15 1,4 ?"],
        ["every month on the 15th between june and august", "0 0 15 6-8 *", "0 0 0 15 6-8 ?"],
        ["on january 15th", "0 0 15 1 *", "0 0 0 15 1 ?"],
        ["on 15 in january,april,july,october at 9am", "0 9 15 1,4,7,10 *", "0 0 9 15 1,4,7,10 ?"],

        // Lists, ranges and steps inside the day
        ["every hour at minutes 0,15,30,45", "0,15,30,45 * * * *", "0 0,15,30,45 * * * ?"],
        ["every hour between minutes 0 and 30", "0-30 * * * *", "0 0-30 * * * ?"],
        ["every day at hours 9,12,15,18", "0 9,12,15,18 * * *", "0 0 9,12,15,18 * * ?"],
        ["every day at hours 9,12,15,18 in january", "0 9,12,15,18 * 1 *", "0 0 9,12,15,18 * 1 ?"],
        ["every day between hours 9 and 17", "0 9-17 * * *", "0 0 9-17 * * ?"],
        ["every 5 minutes between 0 and 30 of each hour", "0-30/5 * * * *", "0 0-30/5 * * * ?"],
        ["every 2 hours between 9am and 5pm of each day", "0 9-17/2 * * *", "0 0 9-17/2 * * ?"],
        ["every 2 hours between 9am and 5pm", "0 9-17/2 * * *", "0 0 9-17/2 * * ?"],
        ["every hour between 9am and 5pm", "0 9-17 * * *", "0 0 9-17 * * ?"],
        ["every hour between 9am and 5pm of each day", "0 9-17 * * *", "0 0 9-17 * * ?"],
    ];

    /// <summary>Phrase, Quartz cron, Hangfire cron. Unix and NCrontab have no L, W or #, so they refuse.</summary>
    public static readonly string[][] QuartzAndHangfireOnly =
    [
        ["every month on last day at 9am", "0 0 9 L * ?", "0 9 L * *"],
        ["every month on day before last at 9am", "0 0 9 L-1 * ?", "0 9 L-1 * *"],
        ["every month on 3rd to last day at 9am", "0 0 9 L-2 * ?", "0 9 L-2 * *"],
        ["every month on last weekday at 9am", "0 0 9 LW * ?", "0 9 LW * *"],
        ["every month on weekday nearest the 15th at 9am", "0 0 9 15W * ?", "0 9 15W * *"],
        ["every month on 3rd friday at 9am", "0 0 9 ? * FRI#3", "0 9 * * 5#3"],
        ["every month on last friday at 9am", "0 0 9 ? * FRIL", "0 9 * * 5L"],
        ["every 3 months on last day at 9am", "0 0 9 L */3 ?", "0 9 L */3 *"],
        ["every 2 months on 3rd friday at 9am", "0 0 9 ? */2 FRI#3", "0 9 * */2 5#3"],
    ];

    /// <summary>
    /// Phrase, Unix cron, Quartz cron, Hangfire cron. The last day of months that are always equally long is a date, which every scheduler has.
    /// </summary>
    public static readonly string[][] LastDayOfNamedMonths =
    [
        ["on last day in january at 9am", "0 9 31 1 *", "0 0 9 L 1 ?", "0 9 L 1 *"],
        ["every month on last day in june", "0 0 30 6 *", "0 0 0 L 6 ?", "0 0 L 6 *"],
        ["every month on last day in april,june,september,november", "0 0 30 4,6,9,11 *", "0 0 0 L 4,6,9,11 ?", "0 0 L 4,6,9,11 *"],
        ["every year on last day in december at 11pm", "0 23 31 12 *", "0 0 23 L 12 ?", "0 23 L 12 *"],
        ["every month on day before last in june", "0 0 29 6 *", "0 0 0 L-1 6 ?", "0 0 L-1 6 *"],
    ];

    /// <summary>Phrase, Quartz cron. Only Quartz has a year, so every other target refuses.</summary>
    public static readonly string[][] QuartzOnly =
    [
        ["every day at 12pm in year 2027", "0 0 12 * * ? 2027"],
        ["every month on the 15th at 9am in year 2027", "0 0 9 15 * ? 2027"],
    ];

    /// <summary>
    /// Phrase, NCrontab and Hangfire cron, Quartz cron. Unix has no seconds, so it refuses.
    /// </summary>
    public static readonly string[][] Seconds =
    [
        ["every 30 seconds", "*/30 * * * * *", "*/30 * * * * ?"],
        ["every second", "* * * * * *", "* * * * * ?"],
    ];

    /// <summary>
    /// Undocumented phrases: phrase, Unix cron, Quartz cron. Refusing is fine, and so is the exact cron.
    /// Any other success means that part of the phrase was dropped.
    /// </summary>
    public static readonly string[][] ExactOrRefused =
    [
        ["every day at 9am and 5pm", "0 9,17 * * *", "0 0 9,17 * * ?"],
        ["every monday and thursday at 9am", "0 9 * * 1,4", "0 0 9 ? * MON,THU"],
        ["every day on monday,wednesday at 9am", "0 9 * * 1,3", "0 0 9 ? * MON,WED"],
        ["every hour on monday-friday", "0 * * * 1-5", "0 0 * ? * MON-FRI"],
        ["every day in january and april at 9am", "0 9 * 1,4 *", "0 0 9 * 1,4 ?"],
        ["every day in sept at 9am", "0 9 * 9 *", "0 0 9 * 9 ?"],
        ["every month on 1,15 at 9am", "0 9 1,15 * *", "0 0 9 1,15 * ?"],
        ["every 2 hours between hours 9 and 17", "0 9-17/2 * * *", "0 0 9-17/2 * * ?"],
        ["every 5 minutes between minutes 0 and 30", "0-30/5 * * * *", "0 0-30/5 * * * ?"],
        ["every 2 hours between 9am and 5pm of each day on monday", "0 9-17/2 * * 1", "0 0 9-17/2 ? * MON"],
        ["every 30 minutes at 9:10am", "10,40 * * * *", "0 10,40 * * * ?"],
        ["every day at 9am except sunday", "0 9 * * 1-6", "0 0 9 ? * MON-SAT"],
    ];

    /// <summary>
    /// A user in America/Phoenix (UTC-7) with a server on UTC: phrase, Unix cron. NCrontab is the Unix
    /// cron with a leading "0 ". Late evening in Phoenix is already the next day on the server.
    /// </summary>
    public static readonly string[][] PhoenixUserOnUtcServer =
    [
        ["every monday at 11pm", "0 6 * * 2"],
        ["every weekday at 11pm", "0 6 * * 2-6"],
        ["every month on the 15th at 11pm", "0 6 16 * *"],
        ["every day at hours 9,12", "0 16,19 * * *"],
        ["every day at 9am", "0 16 * * *"],
    ];

    /// <summary>
    /// Phrases that are not valid HumanCron language: phrase, then each text the message must contain.
    /// </summary>
    public static readonly string[][] NotUnderstood =
    [
        ["every day at hours 9,25", "25"],
        ["every day at 9am banana", "banana"],
        ["on 15 every day", "15"],
        ["on 15 every week", "15"],
        ["on monday", "every"],
    ];

    /// <summary>
    /// Valid phrases that no target can run: phrase, then each text the message must contain.
    /// </summary>
    public static readonly string[][] NotSupportedByTarget =
    [
        // Cron would also run at 5:30pm.
        ["every 30 minutes between 9am and 5pm", "between hours 9 and 16"],
        ["every 2 days between the 20th and 10th", "how long the month is"],
    ];

    /// <summary>
    /// Valid phrases that leave something open, which no target can decide: phrase, then each text the message must contain.
    /// </summary>
    public static readonly string[][] MissingDetail =
    [
        ["every month on monday", "Which Monday of the month?"],
        ["every month on monday in january", "Which Monday of the month?"],
        ["every month on weekdays", "Which weekday of the month?"],
        ["every month in january", "every month on the 1st in january", "every day in january"],
        ["every hour at 9am", "every day at 9am"],
    ];

    /// <summary>
    /// Schedules that cron cannot express, but a Quartz recurrence rule can: phrase, then consecutive local fire times
    /// (yyyy-MM-dd HH:mm). The times are the same in America/New_York, which changes its clocks on
    /// March 14 and November 7, 2027, and in America/Phoenix, which does not.
    /// </summary>
    public static readonly string[][] CalendarIntervals =
    [
        [
            "every 2 weeks on friday at 5pm",
            "2027-01-08 17:00", "2027-01-22 17:00", "2027-02-05 17:00",
            "2027-02-19 17:00", "2027-03-05 17:00", "2027-03-19 17:00",
        ],
        [
            "every 3 weeks on sunday at 1pm",
            "2027-01-10 13:00", "2027-01-31 13:00", "2027-02-21 13:00", "2027-03-14 13:00", "2027-04-04 13:00",
        ],
        [
            "every 2 weeks on sunday",
            "2027-01-10 00:00", "2027-01-24 00:00", "2027-02-07 00:00",
            "2027-02-21 00:00", "2027-03-07 00:00", "2027-03-21 00:00",
        ],
        [
            "every 2 weeks at 9am",
            "2027-01-05 09:00", "2027-01-19 09:00", "2027-02-02 09:00",
            "2027-02-16 09:00", "2027-03-02 09:00", "2027-03-16 09:00",
        ],
        ["every 2 years on april 10 at 9am", "2027-04-10 09:00", "2029-04-10 09:00", "2031-04-10 09:00"],
        [
            "every 2 weeks on monday,thursday at 9am",
            "2027-01-07 09:00", "2027-01-18 09:00", "2027-01-21 09:00", "2027-02-01 09:00", "2027-02-04 09:00",
        ],
        [
            "every 2 weeks on weekdays at 9am",
            "2027-01-05 09:00", "2027-01-06 09:00", "2027-01-07 09:00", "2027-01-08 09:00", "2027-01-18 09:00", "2027-01-19 09:00",
        ],
        [
            "every 2 weeks on monday in january at 9am",
            "2027-01-11 09:00", "2027-01-25 09:00", "2028-01-10 09:00", "2028-01-24 09:00", "2029-01-08 09:00",
        ],
        [
            "every 2 weeks on friday at 9am in year 2027",
            "2027-01-08 09:00", "2027-01-22 09:00", "2027-02-05 09:00", "2027-02-19 09:00", "2027-03-05 09:00", "2027-03-19 09:00",
        ],
        [
            "every 2 weeks at hours 9,17",
            "2027-01-05 09:00", "2027-01-05 17:00", "2027-01-19 09:00", "2027-01-19 17:00", "2027-02-02 09:00",
        ],
    ];
}
