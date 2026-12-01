namespace K4System.Tests.Domain;

using System.Globalization;
using K4System.Missions;
using K4System.Seasons;

public class SeasonClockTests
{
	private sealed record SeasonCase(string Name, string TimeZone, string Season, DateTime NowUtc, bool ExpectedOver, DateTime ExpectedEndsUtc, bool ExpectedEndsSoon, string ExpectedNext);

	// Eval: every case in Evals/seasons.json. Season ends drive a full points reset, so a wrong end is a wrong reset.
	[Fact]
	public void Season_dates_follow_the_eval_cases()
	{
		List<SeasonCase> cases = TestData.LoadEvalList<SeasonCase>("seasons.json");
		Assert.True(cases.Count >= 10);

		foreach (SeasonCase item in cases)
		{
			TimeZoneInfo zone = MissionRules.ResolveTimeZone(item.TimeZone).Item1;
			DateTime now = DateTime.SpecifyKind(item.NowUtc.ToUniversalTime(), DateTimeKind.Utc);

			Assert.True(item.ExpectedOver == SeasonClock.IsOver(item.Season, now, zone), $"{item.Name}: over");
			Assert.True(item.ExpectedEndsUtc.ToUniversalTime() == SeasonClock.EndsUtc(item.Season, zone), $"{item.Name}: ends {SeasonClock.EndsUtc(item.Season, zone):O}");
			Assert.True(item.ExpectedEndsSoon == SeasonClock.EndsSoon(item.Season, now, zone), $"{item.Name}: ends soon");
			Assert.True(item.ExpectedNext == SeasonClock.MonthlyId(now, zone), $"{item.Name}: next {SeasonClock.MonthlyId(now, zone)}");
		}
	}

	[Fact]
	public void An_early_end_starts_a_season_named_after_today()
	{
		TimeZoneInfo zone = MissionRules.ResolveTimeZone("Europe/Istanbul").Item1;
		// 22:30 UTC on 14 November is already the 15th in Istanbul.
		Assert.Equal("2026-11-15", SeasonClock.TodayId(new DateTime(2026, 11, 14, 22, 30, 0, DateTimeKind.Utc), zone));
	}

	[Theory]
	[InlineData("2026-11-01", "en", "November 2026")]
	[InlineData("2026-11-15", "en", "15 Nov 2026")]
	[InlineData("2026-11-01", "tr", "Kasım 2026")]
	[InlineData("2026-11-01", "de", "November 2026")]
	[InlineData("not-a-date", "en", "not-a-date")]
	public void Season_names_read_in_the_players_language(string season, string language, string expected)
		=> Assert.Equal(expected, SeasonClock.Name(season, CultureInfo.GetCultureInfo(language)));

	[Fact]
	public void Time_left_never_goes_below_zero()
		=> Assert.Equal(TimeSpan.Zero, SeasonClock.Left("2026-01-01", new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Utc));

	// Joining resets points only from an older season; a player already in a newer one (another server ended it first) keeps them.
	[Theory]
	[InlineData("2026-10-01", "2026-11-01", true)]
	[InlineData("2026-12-01", "2026-11-01", false)]
	[InlineData("2026-11-01", "2026-11-01", false)]
	[InlineData("2026-11-01", "2026-11-11", true)] // css_k4_season end starts a season mid-month
	[InlineData("2026-12-31", "2027-01-01", true)]
	public void Only_an_older_season_counts_as_older(string season, string current, bool older)
		=> Assert.Equal(older, SeasonService.IsOlder(season, current));

	// css_k4_season end on the day daylight saving starts at midnight (as in Santiago): that midnight does not exist.
	[Fact]
	public void A_season_starting_in_a_daylight_saving_gap_has_a_start()
	{
		TimeZoneInfo.TransitionTime dstStart = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 9, 6);
		TimeZoneInfo.TransitionTime dstEnd = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 4, 5);
		TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1), dstStart, dstEnd);
		TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("Test/Gap", TimeSpan.FromHours(-4), "Gap", "Gap", "Gap summer", [rule]);
		Assert.True(zone.IsInvalidTime(new DateTime(2026, 9, 6)));

		Assert.Equal(new DateTime(2026, 9, 6, 4, 0, 0, DateTimeKind.Utc), SeasonClock.StartsUtc("2026-09-06", zone));
		Assert.Equal(SeasonClock.EndsUtc("2026-08-01", zone), SeasonClock.StartsUtc("2026-09-01", zone));
	}

	private sealed record LengthCase(string Name, string TimeZone, int LengthDays, string? Anchor, string Season, DateTime NowUtc,
		bool ExpectedOver, DateTime ExpectedEndsUtc, string ExpectedCurrent);

	// Eval: every case in Evals/season-lengths.json. Length 0 must behave exactly like the monthly seasons before 8.2.
	[Fact]
	public void Season_lengths_follow_the_eval_cases()
	{
		List<LengthCase> cases = TestData.LoadEvalList<LengthCase>("season-lengths.json");
		Assert.True(cases.Count >= 10);

		foreach (LengthCase item in cases)
		{
			TimeZoneInfo zone = MissionRules.ResolveTimeZone(item.TimeZone).Item1;
			DateTime now = DateTime.SpecifyKind(item.NowUtc.ToUniversalTime(), DateTimeKind.Utc);
			SeasonLength length = new(item.LengthDays, MissionRules.ParseDay(item.Anchor));

			Assert.True(item.ExpectedOver == SeasonClock.IsOver(item.Season, now, zone, length), $"{item.Name}: over");
			Assert.True(item.ExpectedEndsUtc.ToUniversalTime() == SeasonClock.EndsUtc(item.Season, zone, length), $"{item.Name}: ends {SeasonClock.EndsUtc(item.Season, zone, length):O}");
			string current = SeasonClock.CurrentId(now, zone, length, item.Season);
			Assert.True(item.ExpectedCurrent == current, $"{item.Name}: current {current}");
		}
	}

	[Fact]
	public void Monthly_length_is_the_old_clock()
	{
		TimeZoneInfo zone = MissionRules.ResolveTimeZone("Europe/Istanbul").Item1;
		DateTime now = new(2026, 11, 14, 22, 30, 0, DateTimeKind.Utc);
		foreach (string season in new[] { "2026-11-01", "2026-11-15", "2026-02-01" })
			Assert.Equal(SeasonClock.EndsUtc(season, zone), SeasonClock.EndsUtc(season, zone, SeasonLength.Monthly));
		Assert.Equal(SeasonClock.MonthlyId(now, zone), SeasonClock.CurrentId(now, zone, SeasonLength.Monthly, "2026-10-01"));
	}

	[Theory]
	[InlineData("2026-12-01", 0, "December 2026")]
	[InlineData("2026-12-01", 14, "1 Dec 2026")]
	[InlineData("2026-12-15", 14, "15 Dec 2026")]
	public void Day_seasons_are_named_by_their_start(string season, int days, string expected)
		=> Assert.Equal(expected, SeasonClock.Name(season, CultureInfo.GetCultureInfo("en"), new SeasonLength(days)));
}
