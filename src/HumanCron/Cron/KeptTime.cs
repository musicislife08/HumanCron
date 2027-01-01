using System;

namespace HumanCron.Cron;

/// <summary>
/// A time of day that stays on its day on the server, even when that moves it
/// </summary>
/// <param name="Original">The time that the phrase asks for, in the user's zone</param>
/// <param name="OnServer">When it runs, in the time of the server</param>
/// <param name="ForUser">When it runs, in the time of the user</param>
/// <param name="Days">How many days later that is for the user. Zero unless the zones are about a day apart.</param>
internal sealed record KeptTime(TimeOnly Original, TimeOnly OnServer, TimeOnly ForUser, int Days)
{
    public bool Changes => Original != ForUser || Days != 0;
}
