namespace HumanCron.Cron.Relaxed;

/// <summary>
/// Drops a year limit that the scheduler does not have
/// </summary>
internal static class YearRelaxer
{
    public static Draft Relax(Draft draft, CronDialect dialect) => draft.Spec.Year switch
    {
        { } year when year < 1 || !dialect.HasYear =>
            (draft with { Spec = draft.Spec with { Year = null } })
            .Because($"{dialect.Name} cannot run only in the year {year:0000}."),
        _ => draft
    };
}
