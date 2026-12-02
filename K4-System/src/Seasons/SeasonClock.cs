namespace K4System.Seasons;

using System.Globalization;

/// <summary>
/// How long a season runs: a calendar month (the default, <see cref="Days"/> 0), or a number of days. Day seasons
/// start on <see cref="Anchor"/> and every <see cref="Days"/> days after (and before) it; without an anchor each
/// season simply runs <see cref="Days"/> days from the day it started.
/// </summary>
internal readonly record struct SeasonLength(int Days, DateOnly? Anchor = null)
{
	public static readonly SeasonLength Monthly = new(0);

	public bool IsMonthly => Days <= 0;
}

/// <summary>
/// Season dates. A season's id is the local date it started ("2026-11-01"), and by default it runs until the 1st of
/// the next month at midnight in the mission time zone. A season ended early by an admin starts a new one that day
/// ("2026-11-15"), which still ends on the 1st of the next month. With seasons.length-days the season instead ends
/// on the next day-season boundary (see <see cref="SeasonLength"/>).
/// </summary>
internal static class SeasonClock
{
	public const string IdFormat = "yyyy-MM-dd";

	/// <summary>The days before the end in which players are reminded that the season ends soon.</summary>
	public const int FinalDays = 3;

	/// <summary>The season a fresh start or a monthly change begins: the 1st of the current local month.</summary>
	public static string MonthlyId(DateTime utc, TimeZoneInfo zone)
	{
		DateTime local = TimeZoneInfo.ConvertTimeFromUtc(Utc(utc), zone);
		return new DateTime(local.Year, local.Month, 1).ToString(IdFormat, CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// The season that runs today: for monthly seasons the 1st of this month, for day seasons the last boundary on or
	/// before today, counted from the anchor (or from <paramref name="from"/>, the season that just ended).
	/// </summary>
	public static string CurrentId(DateTime utc, TimeZoneInfo zone, SeasonLength length, string? from = null)
	{
		if (length.IsMonthly)
			return MonthlyId(utc, zone);

		DateOnly today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Utc(utc), zone));
		// Before the start date there is no day rhythm yet: a season begun now runs until the start date.
		if (length.Anchor is DateOnly future && future > today)
			return today.ToString(IdFormat, CultureInfo.InvariantCulture);
		DateOnly anchor = length.Anchor ?? (TryParse(from, out DateTime started) ? DateOnly.FromDateTime(started) : today);
		long steps = FloorDiv(today.DayNumber - anchor.DayNumber, length.Days);
		return anchor.AddDays((int)(steps * length.Days)).ToString(IdFormat, CultureInfo.InvariantCulture);
	}

	private static long FloorDiv(long value, long divisor) => value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

	/// <summary>The season an early end begins: today's local date.</summary>
	public static string TodayId(DateTime utc, TimeZoneInfo zone)
		=> TimeZoneInfo.ConvertTimeFromUtc(Utc(utc), zone).Date.ToString(IdFormat, CultureInfo.InvariantCulture);

	public static bool TryParse(string? id, out DateTime start)
		=> DateTime.TryParseExact(id, IdFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out start);

	/// <summary>
	/// When the season ends, at local midnight: monthly, on the 1st of the month after it started; with days, on the first
	/// boundary after its start (its start plus the length when there is no anchor).
	/// </summary>
	public static DateTime EndsUtc(string id, TimeZoneInfo zone, SeasonLength length = default)
	{
		if (!TryParse(id, out DateTime start))
			throw new FormatException($"'{id}' is not a season id");

		if (length.IsMonthly)
			return LocalMidnightUtc(new DateTime(start.Year, start.Month, 1).AddMonths(1), zone);

		DateOnly first = DateOnly.FromDateTime(start);
		// A season that began before the start date runs until it, however far ahead it is.
		if (length.Anchor is DateOnly future && future > first)
			return LocalMidnightUtc(future.ToDateTime(TimeOnly.MinValue), zone);
		DateOnly anchor = length.Anchor ?? first;
		long steps = FloorDiv(first.DayNumber - anchor.DayNumber, length.Days) + 1;
		return LocalMidnightUtc(anchor.AddDays((int)(steps * length.Days)).ToDateTime(TimeOnly.MinValue), zone);
	}

	/// <summary>When the season started: midnight on its first day, local time.</summary>
	public static DateTime StartsUtc(string id, TimeZoneInfo zone)
	{
		if (!TryParse(id, out DateTime start))
			throw new FormatException($"'{id}' is not a season id");

		return LocalMidnightUtc(start, zone);
	}

	// Midnight can fall in a daylight-saving gap in a few zones (Santiago, Beirut, Havana); the first valid minute after
	// it is used then, because converting a time that does not exist throws.
	private static DateTime LocalMidnightUtc(DateTime local, TimeZoneInfo zone)
	{
		local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
		while (zone.IsInvalidTime(local))
			local = local.AddMinutes(1);
		return TimeZoneInfo.ConvertTimeToUtc(local, zone);
	}

	public static bool IsOver(string id, DateTime utc, TimeZoneInfo zone, SeasonLength length = default) => Utc(utc) >= EndsUtc(id, zone, length);

	public static TimeSpan Left(string id, DateTime utc, TimeZoneInfo zone, SeasonLength length = default)
	{
		TimeSpan left = EndsUtc(id, zone, length) - Utc(utc);
		return left < TimeSpan.Zero ? TimeSpan.Zero : left;
	}

	/// <summary>True in the last <see cref="FinalDays"/> days of the season.</summary>
	public static bool EndsSoon(string id, DateTime utc, TimeZoneInfo zone, SeasonLength length = default)
		=> !IsOver(id, utc, zone, length) && Left(id, utc, zone, length) <= TimeSpan.FromDays(FinalDays);

	/// <summary>
	/// "November 2026" for a monthly season that began on the 1st, "15 Nov 2026" for one an admin started mid-month and
	/// for every day season (a 14-day season from 1 December is not "December").
	/// </summary>
	public static string Name(string id, CultureInfo language, SeasonLength length = default)
	{
		if (!TryParse(id, out DateTime start))
			return id;

		string name = start.Day == 1 && length.IsMonthly ? start.ToString("MMMM yyyy", language) : start.ToString("d MMM yyyy", language);
		return name.Length > 0 ? char.ToUpper(name[0], language) + name[1..] : name;
	}

	private static DateTime Utc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
