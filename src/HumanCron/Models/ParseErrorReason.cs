namespace HumanCron.Models;

/// <summary>
/// Why a conversion was refused, so that callers can react without reading the message
/// </summary>
public enum ParseErrorReason
{
    /// <summary>
    /// The phrase (or, when converting back, the cron text) is not valid
    /// </summary>
    NotUnderstood,

    /// <summary>
    /// The input is valid, but this target or HumanCron's wording cannot express it
    /// </summary>
    NotSupportedByTarget,

    /// <summary>
    /// The schedule runs more often than <see cref="Parsing.ScheduleParserOptions.MinInterval"/> allows
    /// </summary>
    BelowMinInterval
}
