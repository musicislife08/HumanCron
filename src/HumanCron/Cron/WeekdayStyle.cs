namespace HumanCron.Cron;

/// <summary>
/// How a scheduler writes weekdays
/// </summary>
internal enum WeekdayStyle
{
    /// <summary>
    /// Numbers, where Sunday is 0
    /// </summary>
    SundayIsZero,

    /// <summary>
    /// Names such as MON, and numbers where Sunday is 1 when a name cannot be used: "6#3"
    /// </summary>
    QuartzNames
}
