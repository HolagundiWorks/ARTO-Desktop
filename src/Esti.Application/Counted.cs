namespace Esti.Application;

/// <summary>A number with its noun, as people write it: 1 item, 2 items.</summary>
public static class Counted
{
    public static string Of(int value, string one, string? many = null) => $"{value} {(value == 1 ? one : many ?? one + "s")}";
}
