namespace HumanCron.Models;

/// <summary>
/// What a warning on a successful result is about
/// </summary>
public enum ParseWarningKind
{
    /// <summary>
    /// A clock change between the user's time zone and the server's time zone will move the run time
    /// </summary>
    ClockChange,

    /// <summary>
    /// The schedule needs a start time that the returned type cannot carry, or the trigger has one that the returned text does not say
    /// </summary>
    StartTimeRequired,

    /// <summary>
    /// Some months or years are skipped, because the date or weekday does not occur in them
    /// </summary>
    SkipsDates,

    /// <summary>
    /// The schedule was changed to the closest one the target can run
    /// </summary>
    Adjusted
}
