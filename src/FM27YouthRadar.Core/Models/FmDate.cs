namespace FM27YouthRadar.Core.Models;

/// <summary>
/// FM stores dates as two int16 values: day-of-year and year (e.g. DOB "185, 2004").
/// Whether day 0 or day 1 means 1 January is configured per profile ("date.dayBase") until verified
/// against a date shown in the game. "readonly struct" = a small immutable value type (copied, not referenced).
/// </summary>
public readonly record struct FmDate(short DayOfYear, short Year)
{
    public bool IsValid => Year is >= 1900 and <= 2200 && DayOfYear is >= 0 and <= 366;

    public DateOnly? ToDate(int dayBase)
    {
        if (!IsValid) return null;
        int dayIndex = DayOfYear - dayBase; // 0 = 1 January
        if (dayIndex < 0 || dayIndex >= (DateTime.IsLeapYear(Year) ? 366 : 365)) return null;
        return DateOnly.FromDateTime(new DateTime(Year, 1, 1).AddDays(dayIndex));
    }

    public override string ToString() => $"{DayOfYear}/{Year}";
}
