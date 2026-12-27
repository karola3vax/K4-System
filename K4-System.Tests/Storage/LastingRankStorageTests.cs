namespace K4System.Tests.Storage;

using K4System.Storage;

/// <summary>seasons.reset "none": points and ranks last; only the season score starts over.</summary>
public sealed class LastingRankStorageTests
{
	private const ulong Alice = 76561198000000001;
	private const ulong Bob = 76561198000000002;
	private const ulong Carol = 76561198000000003;
	private const string November = "2026-11-01";
	private const string December = "2026-12-01";

	private static TestDatabase Create(string kind) => kind == "mysql" ? new MySqlTestDatabase() : new SqliteTestDatabase();

	private static PlayerSnapshot Snap(ulong steamId, string name, int points, int? season, string id = November)
		=> new(steamId, name, points >= 5000 ? "Global Elite" : "Silver I", 0, points, null, null, null, Season: id, SeasonPoints: season);

	// Alice has the most points over all seasons, Bob leads this season, Carol has not played it.
	private static async Task<SqlPlayerStore> ReadyAsync(TestDatabase db, bool levelRanks = false)
	{
		SqlPlayerStore store = db.CreateStore(levelRanks, seasonScore: true);
		await store.InitializeAsync();
		await store.EnsureSeasonAsync(November);
		foreach ((ulong id, string name) in new[] { (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol") })
			await store.LoadOrCreateAsync(id, name, "None", 0);
		await store.SaveAsync([Snap(Alice, "Alice", 9000, 100), Snap(Bob, "Bob", 700, 400)]);
		return store;
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task The_season_and_all_time_boards_are_separate(string kind)
	{
		await using TestDatabase db = Create(kind);
		SqlPlayerStore store = await ReadyAsync(db);

		List<TopEntry> season = await store.GetTopAsync(2);
		Assert.Equal([("Bob", 400, 700), ("Alice", 100, 9000)], season.Select(entry => (entry.Name, entry.Points, entry.RankPoints!.Value)));
		Assert.Equal([("Alice", 9000), ("Bob", 700)], (await store.GetTopAsync(2, allTime: true)).Select(entry => (entry.Name, entry.Points)));

		Assert.Equal((2, 3), await store.GetPlacementAndTotalAsync(Alice));
		Assert.Equal((1, 3), await store.GetPlacementAndTotalAsync(Alice, allTime: true));
		Assert.Equal(1, (await store.GetPlacementsAsync([Bob]))[Bob]);

		ProfileRecord profile = (await store.GetProfileAsync(Alice, 5))!;
		Assert.Equal((9000, 100, 2, 1), (profile.Record.Points, profile.Record.SeasonPoints, profile.Record.Placement, profile.AllTimePlacement));
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task A_season_end_keeps_points_ranks_and_reward_claims(string kind)
	{
		await using TestDatabase db = Create(kind);
		SqlPlayerStore store = await ReadyAsync(db, levelRanks: true);
		await db.ExecuteAsync($"INSERT INTO `{db.Tables.Rewards}` (`steam_id`, `reward_id`, `rank_name`, `command`, `claimed_at`) VALUES (@Id, 'r1', 'Global Elite', 'say hi', CURRENT_TIMESTAMP);", new { Id = Alice.ToString() });

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", keepRanks: true));
		Assert.False(await store.EndSeasonAsync(November, December, 0, "None", keepRanks: true));

		PlayerRecord alice = (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!;
		Assert.Equal((9000, 0, December), (alice.Points, alice.SeasonPoints, alice.Season));
		Assert.Equal("Global Elite", await db.ScalarAsync<string>($"SELECT `rank` FROM `{db.Tables.Ranks}` WHERE `steam_id` = '{Alice}'"));
		Assert.Equal(1, await db.ScalarAsync<int>($"SELECT COUNT(*) FROM `{db.Tables.Rewards}`"));
		Assert.Equal(9000, await db.ScalarAsync<int>($"SELECT MAX(`value`) FROM `{db.Tables.LevelRanks}`"));

		// The final standings are the season scores; Carol never scored in it.
		(List<TopEntry> top, int players) = await store.GetSeasonTopAsync(November, 10);
		Assert.Equal(2, players);
		Assert.Equal([("Bob", 400), ("Alice", 100)], top.Select(entry => (entry.Name, entry.Points)));
		Assert.Equal(new SeasonResult(November, 100, "Global Elite", 100, 2, 2), Assert.Single(await store.GetPlayerSeasonsAsync(Alice, 5)));
		Assert.True(await store.SeasonKeptRanksAsync(November));
		Assert.Equal([November], await store.GetKeptSeasonsAsync());
		Assert.False(await store.SeasonKeptRanksAsync(December));
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task A_late_save_from_the_ended_season_keeps_its_points_but_not_its_score(string kind)
	{
		await using TestDatabase db = Create(kind);
		SqlPlayerStore store = await ReadyAsync(db);
		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", keepRanks: true));

		await store.SaveAsync([Snap(Bob, "Bob", 750, 450)]);

		PlayerRecord bob = (await store.LoadOrCreateAsync(Bob, "Bob", "None", 0))!;
		Assert.Equal((750, 0), (bob.Points, bob.SeasonPoints));
		Assert.Equal(400, Assert.Single(await store.GetPlayerSeasonsAsync(Bob, 5)).Points);
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task Ending_the_season_again_with_a_reset_forgets_that_it_kept_ranks(string kind)
	{
		await using TestDatabase db = Create(kind);
		SqlPlayerStore store = await ReadyAsync(db);
		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", keepRanks: true));
		await db.ExecuteAsync($"UPDATE `{db.Tables.SeasonState}` SET `season` = '{November}' WHERE `id` = 1");

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None"));
		await store.SaveAsync([Snap(Alice, "Alice", 9000, 100)]);

		Assert.False(await store.SeasonKeptRanksAsync(November));
		Assert.Equal(0, (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!.Points);
	}

	// Switching the setting on mid-season: the running season goes on with the points earned in it so far.
	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task Switching_it_on_continues_the_running_season(string kind)
	{
		await using TestDatabase db = Create(kind);
		SqlPlayerStore before = db.CreateStore();
		await before.InitializeAsync();
		await before.EnsureSeasonAsync(November);
		await before.LoadOrCreateAsync(Alice, "Alice", "None", 0);
		await before.SaveAsync([Snap(Alice, "Alice", 300, null)]);

		SqlPlayerStore after = db.CreateStore(seasonScore: true);
		await after.InitializeAsync();
		Assert.Equal(300, (await after.LoadOrCreateAsync(Alice, "Alice", "None", 0))!.SeasonPoints);
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task An_8_2_database_is_upgraded_once_and_later_starts_keep_the_scores(string kind)
	{
		await using TestDatabase db = Create(kind);
		SqlPlayerStore store = await ReadyAsync(db);
		await db.ExecuteAsync(kind == "mysql"
			? $"DROP INDEX `{SqlPlayerStore.IndexName(db.Tables.Ranks, "season_points")}` ON `{db.Tables.Ranks}`"
			: $"DROP INDEX `{SqlPlayerStore.IndexName(db.Tables.Ranks, "season_points")}`");
		await db.ExecuteAsync($"ALTER TABLE `{db.Tables.Ranks}` DROP COLUMN `season_points`");
		await db.ExecuteAsync($"UPDATE `{db.Tables.Schema}` SET `version` = 3");

		await store.InitializeAsync();
		Assert.Equal(9000, (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!.SeasonPoints);
		Assert.Equal(4, await db.ScalarAsync<int>($"SELECT `version` FROM `{db.Tables.Schema}`"));

		await store.SaveAsync([Snap(Alice, "Alice", 9000, 5)]);
		// An 8.2 server on the same database adds a player without a season score.
		await db.ExecuteAsync($"INSERT INTO `{db.Tables.Ranks}` (`name`, `steam_id`, `rank`, `points`, `lastseen`) VALUES ('Dave', '76561198000000004', 'None', 60, CURRENT_TIMESTAMP)");
		await store.InitializeAsync();
		Assert.Equal(5, (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!.SeasonPoints);
		Assert.Equal(60, (await store.LoadOrCreateAsync(76561198000000004, "Dave", "None", 0))!.SeasonPoints);
	}

	// An 8.2 server ended the season after the upgrade: points went to 0, the unused score did not.
	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task The_first_start_takes_the_score_from_the_points_and_later_ones_do_not(string kind)
	{
		await using TestDatabase db = Create(kind);
		SqlPlayerStore points = db.CreateStore();
		await points.InitializeAsync();
		await points.LoadOrCreateAsync(Alice, "Alice", "None", 0);
		await db.ExecuteAsync($"UPDATE `{db.Tables.Ranks}` SET `points` = 10, `season_points` = 800");

		SqlPlayerStore none = db.CreateStore(seasonScore: true);
		await none.InitializeAsync();
		Assert.Equal(10, (await none.LoadOrCreateAsync(Alice, "Alice", "None", 0))!.SeasonPoints);

		// A while with another setting, then back: the score is kept.
		await db.ExecuteAsync($"UPDATE `{db.Tables.Ranks}` SET `points` = 900, `season_points` = 25");
		await points.InitializeAsync();
		await none.InitializeAsync();
		Assert.Equal(25, (await none.LoadOrCreateAsync(Alice, "Alice", "None", 0))!.SeasonPoints);
	}
}
