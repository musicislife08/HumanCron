namespace HumanCron.Cron;

/// <summary>
/// Whether a scheduler's cron text starts with a field for seconds
/// </summary>
internal enum SecondsField
{
    /// <summary>
    /// Never, so it only runs on the full minute
    /// </summary>
    None,

    /// <summary>
    /// Only when the seconds are not simply zero: "0 9 * * *" and "30 0 9 * * *" both work
    /// </summary>
    Optional,

    /// <summary>
    /// Always
    /// </summary>
    Required
}
