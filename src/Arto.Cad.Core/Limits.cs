using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;

namespace Arto.Cad;

/// <summary>A number too large for the DXF reader. Whatever was being done is taken back whole.</summary>
public sealed class TooLargeException() : InvalidOperationException("That would be too large to draw or save. Nothing was changed.");

/// <summary>Nothing goes into a drawing that could be saved and then not opened again.</summary>
internal static class Limits
{
    public const double Largest = 1e12;
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Stored = new();

    public static void Check(object? value)
    {
        switch (value)
        {
            case null or string: return;
            case double number:
                if (!double.IsFinite(number) || Math.Abs(number) > Largest) throw new TooLargeException();
                return;
            case Pt point:
                Check(point.X);
                Check(point.Y);
                return;
            case IEnumerable list:
                foreach (var item in list) Check(item);
                return;
        }
        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || type.Assembly != typeof(Limits).Assembly) return;
        foreach (var property in Stored.GetOrAdd(type, t => t.GetProperties().Where(p => p.CanWrite && p.GetIndexParameters().Length == 0).ToArray()))
            Check(property.GetValue(value));
        // An element is written as the lines worked out from it, which reach further than its own numbers.
        if (value is ElementEntity element)
            foreach (var line in element.Lines())
            {
                Check(line.A);
                Check(line.B);
            }
    }
}
