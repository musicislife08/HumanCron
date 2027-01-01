namespace HumanCron.Models;

/// <summary>
/// Why a conversion was refused, so that callers can react without reading the message
/// </summary>
public enum ParseErrorReason
{
    /// <summary>
    /// The phrase (or, when converting back, the cron text) is not valid.
    /// Refusals by the phrase parser are always this, including wording it does not support yet.
    /// </summary>
    NotUnderstood,

    /// <summary>
    /// The input is valid, but this target or HumanCron's wording cannot express it. Also when a phrase leaves something open that no target
    /// decides, such as which Monday "every month on monday" means.
    /// </summary>
    NotSupportedByTarget,

    /// <summary>
    /// The schedule runs more often than <see cref="Parsing.ScheduleParserOptions.MinInterval"/> allows
    /// </summary>
    BelowMinInterval
}
