using System.IO;
using GearShare.Admin.Services.Messaging;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class InboxFailurePolicyTests
{
    [Theory]
    [InlineData(typeof(ArgumentException), true)]
    [InlineData(typeof(InvalidOperationException), true)]
    [InlineData(typeof(TimeoutException), false)]
    [InlineData(typeof(IOException), false)]
    public void Classifies_message_specific_and_transient_failures(Type exceptionType, bool deadLetter)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType, "test failure")!;
        Assert.Equal(deadLetter, InboxFailurePolicy.ShouldDeadLetter(exception));
    }

}
