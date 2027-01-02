using System.Globalization;

namespace Esti.Application;

/// <summary>How much a message or a state matters, in rising order. Each has one colour and one icon in every window.</summary>
public enum Alert { None, Information, Success, Warning, Error }

/// <summary>
/// What earns an alert. An error is something asked for that was not done, or a date that has passed. A warning goes ahead
/// but needs a look. Success is done or approved. Information is under way, or there was nothing to do.
/// </summary>
public static class Alerts
{
    /// <summary>The alert for a state word of a tender, bill, task, order, request or drawing. Others have none.</summary>
    public static Alert ForState(string state) => state.Split(',', 2)[0].Trim() switch
    {
        "Late" or "Overdue" or "Lost" or "Rejected" or "Urgent" => Alert.Error,
        "Reorder" or "Soon" or "Part received" => Alert.Warning,
        "Done" or "Final" or "Approved" or "Won" or "Filed" => Alert.Success,
        "In progress" or "Submitted" or "Checked" or "Ordered" or "Next" => Alert.Information,
        _ => Alert.None
    };

    /// <summary>The alert for a date something is due by: passed or today is an error, within the week a warning.</summary>
    public static Alert ForDue(string date, DateOnly today) =>
        !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var due) ? Alert.None
        : due <= today ? Alert.Error : due.DayNumber - today.DayNumber <= Attention.DueSoonDays ? Alert.Warning : Alert.None;
}
