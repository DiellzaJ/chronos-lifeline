namespace Chronos.Core.Domain;

internal static class Guard
{
    public static int Id(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, name);
        return value;
    }

    public static string Name(string value, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        return value;
    }

    public static double Finite(double value, string name)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(name, "Must be finite.");
        return value;
    }

    public static double Nonnegative(double value, string name)
    {
        Finite(value, name);
        ArgumentOutOfRangeException.ThrowIfNegative(value, name);
        return value;
    }

    public static double Positive(double value, string name)
    {
        Nonnegative(value, name);
        ArgumentOutOfRangeException.ThrowIfZero(value, name);
        return value;
    }

    public static double Probability(double value, string name)
    {
        Nonnegative(value, name);
        if (value > 1) throw new ArgumentOutOfRangeException(name, "Must be in [0, 1].");
        return value;
    }

    public static T Defined<T>(T value, string name) where T : struct, Enum
    {
        if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(name);
        return value;
    }
}
