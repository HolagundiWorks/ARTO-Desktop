using Esti.Application;
using Xunit;

namespace Esti.Infrastructure.Tests;

public sealed class AlertTests
{
    [Theory]
    [InlineData("Late, critical", Alert.Error)]
    [InlineData("Lost", Alert.Error)]
    [InlineData("Reorder", Alert.Warning)]
    [InlineData("Approved", Alert.Success)]
    [InlineData("In progress", Alert.Information)]
    [InlineData("Draft", Alert.None)]
    [InlineData("", Alert.None)]
    public void AStateHasOneAlertWhereverItIsShown(string state, Alert expected) => Assert.Equal(expected, Alerts.ForState(state));

    [Theory]
    [InlineData("2027-01-01", Alert.Error)]
    [InlineData("2027-01-02", Alert.Error)]
    [InlineData("2027-01-09", Alert.Warning)]
    [InlineData("2027-01-10", Alert.None)]
    [InlineData("", Alert.None)]
    public void ADueDateWarnsInTheWeekBeforeIt(string due, Alert expected) =>
        Assert.Equal(expected, Alerts.ForDue(due, new DateOnly(2027, 1, 2)));
}
