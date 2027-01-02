namespace HumanCron.Parsing;

/// <summary>
/// What to do when a target cannot run exactly what a phrase says
/// </summary>
public enum TranslationMode
{
    /// <summary>
    /// Exactly what the phrase says, or an error
    /// </summary>
    Strict,

    /// <summary>
    /// Exactly what the phrase says, or the closest schedule the target can run, always with a warning.
    /// Text that is not understood and schedules below
    /// <see cref="ScheduleParserOptions.MinInterval"/> are still errors.
    /// </summary>
    Relaxed
}
