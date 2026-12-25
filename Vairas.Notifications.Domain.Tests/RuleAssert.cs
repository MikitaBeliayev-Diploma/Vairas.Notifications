namespace Vairas.Notifications.Domain.Tests;

/// <summary>A broken rule is told by the kind of the exception and by its message, which names the rule.</summary>
internal static class RuleAssert
{
    public static void Throws<TException>(TestDelegate action, string message)
        where TException : VairasBaseException
    {
        Assert.That(Assert.Throws<TException>(action)!.Message, Is.EqualTo(message));
    }
}
