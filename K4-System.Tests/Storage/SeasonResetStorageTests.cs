namespace K4System.Tests.Storage;

using K4System.Players;
using K4System.Storage;

/// <summary>seasons.reset: the default keeps stats; "all" saves them per season and starts them over.</summary>
public sealed class SeasonResetStorageTests
{
	private const ulong Alice = 76561198000000001;
	private const string November = "2026-11-01";
	private const string December = "2026-12-01";

	private static TestDatabase Create(string kind) => kind == "mysql" ? new MySqlTestDatabase() : new SqliteTestDatabase();

	private static int[] Stats(int kills)
	{
		int[] stats = new int[StatColumns.Names.Count];
		stats[(int)StatField.Kills] = kills;
		return stats;
	}

	private static int[] Playtime(int seconds)
	{
		int[] playtime = new int[PlaytimeColumns.Names.Count];
		playtime[(int)PlaytimeField.All] = seconds;
		return playtime;
	}

	private static PlayerSnapshot Snap(string season, int kills, int seconds, int awpKills)
		=> new(Alice, "Alice", "Silver I", 0, 500, Stats(kills), Playtime(seconds), null, Season: season,
			WeaponKills: new Dictionary<string, int> { ["awp"] = awpKills });

	// Since 8.2.2 the store has no reset setting of its own: the database decides. The flag only names the scenario.
	private static async Task<(SqlPlayerStore Store, TestDatabase Db)> ReadyAsync(TestDatabase db, bool resetsStats)
	{
		_ = resetsStats;
		SqlPlayerStore store = Store(db);
		await store.InitializeAsync();
		await store.EnsureSeasonAsync(November);
		await store.LoadOrCreateAsync(Alice, "Alice", "None", 0);
		await store.SaveAsync([Snap(November, 40, 3600, 12)]);
		return (store, db);
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task The_default_reset_keeps_stats_playtime_and_weapons(string kind)
	{
		await using TestDatabase db = Create(kind);
		(SqlPlayerStore store, _) = await ReadyAsync(db, resetsStats: false);

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None"));
		// A server that had not seen the new season yet still saves its stats, as before 8.2.
		await store.SaveAsync([Snap(November, 41, 3700, 13)]);

		PlayerRecord record = (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!;
		Assert.Equal(0, record.Points);
		Assert.Equal(41, record.Stats[(int)StatField.Kills]);
		Assert.Equal(3700, record.Playtime[(int)PlaytimeField.All]);
		Assert.Equal(13, record.WeaponKills!["awp"]);
		Assert.Equal(0L, await db.ScalarAsync<long>($"SELECT COUNT(*) FROM `{db.Tables.SeasonStats}`"));
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task Reset_all_saves_the_season_then_starts_everything_over(string kind)
	{
		await using TestDatabase db = Create(kind);
		(SqlPlayerStore store, _) = await ReadyAsync(db, resetsStats: true);

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", resetStats: true));
		// A late snapshot from the ended season must not write its old numbers over the reset.
		await store.SaveAsync([Snap(November, 41, 3700, 13)]);

		PlayerRecord record = (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!;
		Assert.Equal(0, record.Points);
		Assert.All(record.Stats, value => Assert.Equal(0, value));
		Assert.All(record.Playtime, value => Assert.Equal(0, value));
		Assert.Empty(record.WeaponKills!);

		Assert.Equal(40L, await db.ScalarAsync<long>($"SELECT `kills` FROM `{db.Tables.SeasonStats}` WHERE `season` = '{November}'"));
		Assert.Equal(3600L, await db.ScalarAsync<long>($"SELECT `all` FROM `{db.Tables.SeasonStats}` WHERE `season` = '{November}'"));
		Assert.Equal(12L, await db.ScalarAsync<long>($"SELECT `kills` FROM `{db.Tables.SeasonWeapons}` WHERE `season` = '{November}' AND `weapon` = 'awp'"));

		// The new season's own numbers save normally.
		await store.SaveAsync([Snap(December, 2, 60, 1)]);
		record = (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!;
		Assert.Equal(2, record.Stats[(int)StatField.Kills]);
		Assert.Equal(1, record.WeaponKills!["awp"]);
	}

	private static SqlPlayerStore Store(TestDatabase db)
		=> new(db.Dialect, db.Tables, false, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

	// Council 1-01 / 2-3: the database decides, not each server's own setting.
	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task A_points_server_cannot_write_stats_back_after_another_server_reset_all(string kind)
	{
		await using TestDatabase db = Create(kind);
		(SqlPlayerStore resetter, _) = await ReadyAsync(db, resetsStats: true);
		SqlPlayerStore pointsServer = Store(db);

		Assert.True(await resetter.EndSeasonAsync(November, December, 0, "None", resetStats: true));
		await pointsServer.SaveAsync([Snap(November, 41, 3700, 13)]);

		PlayerRecord record = (await pointsServer.LoadOrCreateAsync(Alice, "Alice", "None", 0))!;
		Assert.Equal(0, record.Stats[(int)StatField.Kills]);
		Assert.Equal(0, record.Playtime[(int)PlaytimeField.All]);
		Assert.Empty(record.WeaponKills!);
		Assert.True(await pointsServer.IsSeasonArchivedAsync(November));
		Assert.False(await pointsServer.IsSeasonArchivedAsync(December));
	}

	// Council 1-02: end, undo (the documented SQL), play, end again: the newer numbers are archived, nothing is lost.
	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task Ending_the_same_season_again_archives_the_newer_numbers(string kind)
	{
		await using TestDatabase db = Create(kind);
		(SqlPlayerStore store, _) = await ReadyAsync(db, resetsStats: true);

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", resetStats: true));
		await db.ExecuteAsync($"UPDATE `{db.Tables.SeasonState}` SET `season` = '{November}' WHERE `id` = 1");
		await store.SaveAsync([Snap(November, 7, 600, 2)]);

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", resetStats: true));

		Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT COUNT(*) FROM `{db.Tables.SeasonStats}` WHERE `season` = '{November}'"));
		Assert.Equal(7L, await db.ScalarAsync<long>($"SELECT `kills` FROM `{db.Tables.SeasonStats}` WHERE `season` = '{November}'"));
		Assert.Equal(2L, await db.ScalarAsync<long>($"SELECT `kills` FROM `{db.Tables.SeasonWeapons}` WHERE `season` = '{November}' AND `weapon` = 'awp'"));
	}

	// Council 5-1: achievements count all-time totals, so loading adds up every archived season.
	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task Loading_adds_up_the_archived_seasons(string kind)
	{
		await using TestDatabase db = Create(kind);
		(SqlPlayerStore store, _) = await ReadyAsync(db, resetsStats: true);

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", resetStats: true));
		await store.SaveAsync([Snap(December, 10, 100, 1)]);
		Assert.True(await store.EndSeasonAsync(December, "2026-12-15", 0, "None", resetStats: true));

		int[] archived = (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!.ArchivedCounters!;
		Assert.Equal(50, archived[(int)StatField.Kills]);
		Assert.Equal(3700, archived[StatColumns.Names.Count + (int)PlaytimeField.All]);
	}

	// 8.2.2: a server set to "all" must not drop stats after another server ended the season with "points".
	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task An_all_server_keeps_stats_after_a_points_end(string kind)
	{
		await using TestDatabase db = Create(kind);
		(SqlPlayerStore pointsServer, _) = await ReadyAsync(db, resetsStats: false);
		SqlPlayerStore allServer = Store(db);

		Assert.True(await pointsServer.EndSeasonAsync(November, December, 0, "None"));
		Assert.False(await allServer.IsSeasonArchivedAsync(November));

		// The "all" server's late snapshot from the ended season, then its next save in the new season.
		await allServer.SaveAsync([Snap(November, 41, 3700, 13)]);
		await allServer.SaveAsync([Snap(December, 42, 3800, 14)]);

		PlayerRecord record = (await allServer.LoadOrCreateAsync(Alice, "Alice", "None", 0))!;
		Assert.Equal(42, record.Stats[(int)StatField.Kills]);
		Assert.Equal(3800, record.Playtime[(int)PlaytimeField.All]);
		Assert.Equal(14, record.WeaponKills!["awp"]);
		// Nothing was archived, so nothing is added on top for achievements.
		Assert.All(record.ArchivedCounters ?? [], value => Assert.Equal(0, value));
	}

	// 8.2.2: after the documented undo, the season that is live again is not also counted in the archived totals.
	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task An_undone_season_is_not_counted_twice(string kind)
	{
		await using TestDatabase db = Create(kind);
		(SqlPlayerStore store, _) = await ReadyAsync(db, resetsStats: true);

		Assert.True(await store.EndSeasonAsync(November, December, 0, "None", resetStats: true));
		// The undo: November is the running season again and its stats are copied back.
		await db.ExecuteAsync($"UPDATE `{db.Tables.SeasonState}` SET `season` = '{November}' WHERE `id` = 1");
		await store.SaveAsync([Snap(November, 40, 3600, 12)]);

		PlayerRecord record = (await store.LoadOrCreateAsync(Alice, "Alice", "None", 0))!;
		Assert.Equal(40, record.Stats[(int)StatField.Kills]);
		Assert.Equal(0, record.ArchivedCounters![(int)StatField.Kills]);
	}

	[Theory, MemberData(nameof(SqlPlayerStoreTests.Databases), MemberType = typeof(SqlPlayerStoreTests))]
	public async Task The_season_stats_table_has_a_player_index(string kind)
	{
		await using TestDatabase db = Create(kind);
		await ReadyAsync(db, resetsStats: false);
		string index = SqlPlayerStore.IndexName(db.Tables.SeasonStats, "steam_id");
		await using System.Data.Common.DbConnection connection = await db.OpenAsync();
		Assert.True(await db.Dialect.IndexExistsAsync(connection, db.Tables.SeasonStats, index));
	}
}
