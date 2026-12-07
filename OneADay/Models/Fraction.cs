using System.Globalization;

namespace OneADay.Models;

/// <summary>
/// An exact fraction, always in lowest terms with the sign on top. The Twenty Four cards are
/// combined with it so a division keeps every digit: 8 ÷ 3 is 8/3, not 2.667, and 3 − 8/3 is
/// exactly 1/3, which is how 3 3 8 8 reaches 24 at all (PRD 07).
/// </summary>
/// <remarks>
/// Four cards from 1 to 10 never get far: the top can reach 10,000 and the bottom 1,000, so a
/// <see cref="long"/> has room to spare. The arithmetic is checked all the same.
/// </remarks>
public readonly record struct Fraction
{
    public long Numerator { get; }
    public long Denominator { get; }

    public Fraction(long numerator, long denominator = 1)
    {
        if (denominator == 0)
        {
            throw new DivideByZeroException();
        }
        if (denominator < 0)
        {
            numerator = checked(-numerator);
            denominator = checked(-denominator);
        }
        var divisor = Gcd(Math.Abs(numerator), denominator);
        Numerator = numerator / divisor;
        Denominator = denominator / divisor;
    }

    public bool IsWhole => Denominator == 1;

    public bool IsZero => Numerator == 0;

    public static Fraction operator +(Fraction a, Fraction b) =>
        new(checked(a.Numerator * b.Denominator + b.Numerator * a.Denominator), checked(a.Denominator * b.Denominator));

    public static Fraction operator -(Fraction a, Fraction b) =>
        new(checked(a.Numerator * b.Denominator - b.Numerator * a.Denominator), checked(a.Denominator * b.Denominator));

    public static Fraction operator *(Fraction a, Fraction b) =>
        new(checked(a.Numerator * b.Numerator), checked(a.Denominator * b.Denominator));

    /// <summary>Throws <see cref="DivideByZeroException"/> for a zero divisor; ask <see cref="IsZero"/> first.</summary>
    public static Fraction operator /(Fraction a, Fraction b) =>
        new(checked(a.Numerator * b.Denominator), checked(a.Denominator * b.Numerator));

    public static implicit operator Fraction(int whole) => new(whole);

    /// <summary>As a card prints it: 24, 8/3, and a real minus sign, −5 or −8/3.</summary>
    public override string ToString()
    {
        var sign = Numerator < 0 ? "\u2212" : "";
        var top = Math.Abs(Numerator).ToString(CultureInfo.InvariantCulture);
        return IsWhole ? sign + top : $"{sign}{top}/{Denominator.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>As a screen reader should say it: "8 over 3", "minus 5".</summary>
    public string Spoken()
    {
        var sign = Numerator < 0 ? "minus " : "";
        var top = Math.Abs(Numerator).ToString(CultureInfo.InvariantCulture);
        return IsWhole ? sign + top : $"{sign}{top} over {Denominator.ToString(CultureInfo.InvariantCulture)}";
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }
        return a == 0 ? 1 : a;
    }
}
