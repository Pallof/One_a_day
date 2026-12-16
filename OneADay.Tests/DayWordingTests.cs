using System.Globalization;
using OneADay.Models;

namespace OneADay.Tests;

/// <summary>
/// How the site's pages write a day (PRD 09): one way everywhere, "Wednesday, December 16", so a
/// visitor never sees the same day written two ways (first-visitor review, 2026-12-16).
/// </summary>
public class DayWordingTests
{
    [Theory]
    [InlineData(2026, 12, 16, "Wednesday, December 16")]
    [InlineData(2026, 12, 15, "Tuesday, December 15")]
    [InlineData(2027, 1, 1, "Friday, January 1")]   // no leading nought, and no year
    public void A_day_is_written_weekday_comma_month_day(int year, int month, int day, string written)
    {
        // In English whatever language the server runs in, like the rest of the site.
        var before = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("fr-FR");
        try
        {
            Assert.Equal(written, Wording.Day(new DateOnly(year, month, day)));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = before;
        }
    }
}
