using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace HumanCron.Tests;

/// <summary>
/// A search for mistakes that nobody thought of: it goes through every combination, or calculates the answers itself. It
/// runs only when asked for, because it takes minutes and its answers are not written down. Write what it finds down as a
/// test case.
/// <code>dotnet test --filter TestCategory=ByHand</code>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class ByHandAttribute : NUnitAttribute, IApplyToTest
{
    public void ApplyToTest(Test test)
    {
        if (test.RunState is RunState.Runnable)
        {
            test.RunState = RunState.Explicit;
        }

        test.Properties.Add(PropertyNames.Category, "ByHand");
    }
}
