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
    /// Names everywhere, such as "MON-FRI" and "FRI#3". Its numbers start with 1 for Sunday, which is easy to misread.
    /// </summary>
    QuartzNames
}
