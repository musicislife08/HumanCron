namespace HumanCron.Parsing;

/// <summary>
/// The kinds of clauses a phrase is made of
/// </summary>
internal enum ClauseKind
{
    /// <summary>"every 15 minutes", "every day"</summary>
    Interval,

    /// <summary>"every monday", "every weekday", "every monday,friday", "every tuesday-thursday"</summary>
    EveryWeekday,

    /// <summary>"on monday", "on weekends", "on monday,friday", "between monday and friday"</summary>
    OnWeekday,

    /// <summary>"at 2pm", "at 14:30", "at noon"</summary>
    TimeOfDay,

    /// <summary>"at minutes 0,15,30,45"</summary>
    MinuteList,

    /// <summary>"between minutes 0 and 30"</summary>
    MinuteRange,

    /// <summary>"between 0 and 30 of each hour"</summary>
    MinutesOfEachHour,

    /// <summary>"at hours 9,12,15,18"</summary>
    HourList,

    /// <summary>"between hours 9 and 17"</summary>
    HourRange,

    /// <summary>"between 9am and 5pm", "between 9 and 17 of each day"</summary>
    ClockWindow,

    /// <summary>"on 15", "on the 1st and 15th"</summary>
    DayOfMonth,

    /// <summary>"between the 1st and 15th"</summary>
    DayRange,

    /// <summary>"on last day", "on 3rd friday", "on weekday nearest the 15th"</summary>
    SpecialDay,

    /// <summary>"on january 15th"</summary>
    MonthAndDay,

    /// <summary>"in january", "in january,april", "between june and august"</summary>
    Month,

    /// <summary>"in year 2027"</summary>
    Year
}
