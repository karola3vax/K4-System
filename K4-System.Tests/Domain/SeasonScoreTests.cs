namespace K4System.Tests.Domain;

using K4System.Config;
using K4System.Players;

/// <summary>The separate season score of seasons.reset "none".</summary>
public class SeasonScoreTests
{
	private static RankState State(int points, int season) => new(points, null!, 0) { SeasonPoints = season };

	[Fact]
	public void Losses_stop_at_zero_on_each_side()
	{
		RankState state = State(500, 20);
		state.AddPoints(-50);
		Assert.Equal((450, 0), (state.Points, state.SeasonPoints));
		state.AddPoints(30);
		Assert.Equal((480, 30), (state.Points, state.SeasonPoints));
	}

	[Theory]
	[InlineData(0, 100, 100, 0)] // nothing paid, stake returned: nothing gained
	[InlineData(40, 100, 100, 40)] // a tie gives back only what was paid
	[InlineData(40, 100, 200, 140)] // a win is worth the other player's stake
	[InlineData(300, 100, 200, 400)]
	public void A_returned_stake_never_adds_season_points(int season, int stake, int payout, int expected)
	{
		RankState state = State(5000, season);
		int unpaid = state.PayStake(stake);
		state.Receive(payout, unpaid);
		Assert.Equal(expected, state.SeasonPoints);
		Assert.Equal(5000 - stake + payout, state.Points);
	}

	[Theory]
	[InlineData(200, 100, 100, true, 200)] // neither season score could pay: a win creates none
	[InlineData(200, 0, 60, true, 60)]
	[InlineData(100, 30, 60, true, 30)] // a tie returns only the own stake
	[InlineData(200, 0, 0, false, 200)] // the season ended meanwhile
	public void A_duel_moves_only_season_points_that_were_paid(int amount, int own, int other, bool sameSeason, int expected)
		=> Assert.Equal(expected, K4System.Domain.DuelRules.NotForSeason(amount, 100, own, other, sameSeason));

	[Fact]
	public void It_needs_the_setting_and_the_season_and_rank_modules()
	{
		PluginConfig config = new();
		Assert.False(config.HasSeasonScore);

		config.Seasons.Reset = " None ";
		Assert.DoesNotContain(ConfigValidator.ValidateAndNormalize(config), warning => warning.Contains("seasons.reset"));
		Assert.True(config.HasSeasonScore);
		Assert.False(config.Seasons.ResetsStats);

		config.Modules.Seasons = false;
		Assert.False(config.HasSeasonScore);
	}
}
