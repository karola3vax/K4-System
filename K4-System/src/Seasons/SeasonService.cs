namespace K4System.Seasons;

using CounterStrikeSharp.API.Core.Translations;
using K4System.Config;
using K4System.Hud;
using K4System.Players;
using K4System.Services;
using K4System.Storage;
using Microsoft.Extensions.Logging;

/// <summary>
/// Seasons, monthly or every seasons.length-days days. The database holds the current season; when its month is over, one server saves everyone, then
/// ends it in one transaction (final points kept in k4seasons, all points back to the start). Every server notices
/// the new season on its next check and resets its online players in memory. Points captured in an older season are
/// never written over the reset (see <see cref="SqlPlayerStore.SaveAsync"/>). Game thread only, except the database work.
/// </summary>
internal sealed class SeasonService(
	PluginConfig config,
	PlayerRegistry players,
	RankService ranks,
	SqlPlayerStore store,
	Func<Task<bool>> saveAll,
	TimeZoneInfo zone,
	GameThread gameThread,
	BackgroundWork background,
	Chat chat,
	HudBridge hud,
	ILogger logger)
{
	/// <summary>Seconds between checks; a season ends at most this late.</summary>
	public const float CheckSeconds = 60f;

	private bool busy;

	// Ended seasons whose stats were archived ("reset all", on whichever server ended them).
	private readonly HashSet<string> statsReset = new(StringComparer.Ordinal);

	// Ended seasons that kept points and ranks ("reset none", on whichever server ended them).
	private readonly HashSet<string> ranksKept = new(StringComparer.Ordinal);

	/// <summary>The season this server plays in; null until the database answered.</summary>
	public string? Current { get; private set; }

	public TimeZoneInfo Zone => zone;

	/// <summary>How long a season runs (seasons.length-days and start-date).</summary>
	public SeasonLength Length => config.Seasons.Length;

	/// <summary>Reads (or writes, on the very first start) the stored season. Starting never ends a season.</summary>
	public void Start(Task storageReady)
	{
		background.Run(async () =>
		{
			await storageReady;
			string season = await store.EnsureSeasonAsync(SeasonClock.CurrentId(DateTime.UtcNow, zone, Length));
			// A player who loaded just before another server ended a season must not lose points that season kept.
			List<string> kept = await store.GetKeptSeasonsAsync();
			gameThread.Post(() =>
			{
				ranksKept.UnionWith(kept);
				Adopt(season, announce: false);
			});
		}, "Reading the current season");
	}

	/// <summary>The repeating check: ends a finished season, or picks up one another server started.</summary>
	public void Tick()
	{
		if (Current is not string current || busy)
			return;

		DateTime now = DateTime.UtcNow;
		if (SeasonClock.IsOver(current, now, zone, Length))
		{
			End(current, SeasonClock.CurrentId(now, zone, Length, current), Length.IsMonthly ? "the month ended" : "its days ran out");
			return;
		}

		busy = true;
		background.Run(async () =>
		{
			try
			{
				string? stored = await store.GetSeasonAsync();
				if (stored is not null && stored != current)
				{
					bool archived = await store.IsSeasonArchivedAsync(current);
					bool kept = await store.SeasonKeptRanksAsync(current);
					gameThread.Post(() => Adopt(stored, announce: true, archived ? current : null, kept ? current : null));
				}
			}
			finally
			{
				gameThread.Post(() => busy = false);
			}
		}, "Checking the season");
	}

	/// <summary>Ends the season now, for css_k4_season end. Returns false when one already started today.</summary>
	public bool EndNow(string actor)
	{
		if (Current is not string current || busy)
			return false;

		string next = SeasonClock.TodayId(DateTime.UtcNow, zone);
		if (next == current)
			return false;

		End(current, next, $"{actor} ended it");
		return true;
	}

	private void End(string from, string to, string why)
	{
		busy = true;
		Task<bool> saved = saveAll();

		background.Run(async () =>
		{
			try
			{
				// Everyone's latest points first, so the stored final results are complete.
				if (!await saved)
					logger.LogWarning("Some players could not be saved before season {Season} ended; their final points may be a few minutes old.", from);

				bool ended = await store.EndSeasonAsync(from, to, config.Ranks.StartPoints, ranks.Ladder.None.Name, config.Seasons.ResetsStats, config.Seasons.KeepsRanks);
				if (ended && config.Seasons.KeepsRanks)
					logger.LogInformation("Season {Season} ended ({Reason}). Season {Next} started: the season leaderboard starts over; points and ranks stay.", from, why, to);
				else if (ended)
				{
					logger.LogInformation("Season {Season} ended ({Reason}). Season {Next} started and all points are back to {Start}{Stats}.", from, why, to, config.Ranks.StartPoints,
						config.Seasons.ResetsStats ? "; stats, playtime and weapon kills are back to zero (the old ones are in k4seasonstats)" : "");
				}

				string season = await store.GetSeasonAsync() ?? to;
				bool archived = await store.IsSeasonArchivedAsync(from);
				bool kept = await store.SeasonKeptRanksAsync(from);
				gameThread.Post(() => Adopt(season, announce: true, archived ? from : null, kept ? from : null));
			}
			finally
			{
				gameThread.Post(() => busy = false);
			}
		}, $"Ending season {from}");
	}

	private void Adopt(string season, bool announce, string? archivedSeason = null, string? keptSeason = null)
	{
		bool changed = Current is not null && Current != season;
		Current = season;
		if (archivedSeason is not null)
			statsReset.Add(archivedSeason);
		if (keptSeason is not null)
			ranksKept.Add(keptSeason);

		foreach (K4Player player in players.All.ToArray())
			Join(player);

		if (!changed || !announce)
			return;

		foreach (K4Player player in players.ValidHumans)
		{
			string name = SeasonClock.Name(season, player.Controller.GetLanguage(), Length);
			string kind = keptSeason is not null ? "-keep" : archivedSeason is not null ? "-all" : "";
			chat.Tell(player.Controller, "season.started" + kind, name, config.Ranks.StartPoints);
			hud.Hud?.Toast(player, new Toast(chat.For(player.Controller, "hud.toast.season"), chat.For(player.Controller, "hud.toast.season-text" + kind, name),
				"", "ic-trophy", ToastColor.Gold, ToastLength.Long));
		}

		ranks.RefreshPlacements();
		hud.Hud?.SeasonChanged();
	}

	/// <summary>
	/// Puts a loaded player into the current season. A player whose points were loaded in an earlier season (they
	/// joined while it ended) starts the new one from the start points, like everyone else. A player already in a
	/// newer season (another server ended this one first) keeps their points; this server adopts it on its next check.
	/// </summary>
	public void Join(K4Player player)
	{
		if (Current is not string current || !player.IsHuman || player.Rank is null || player.Season == current)
			return;

		if (player.Season is not null && !IsOlder(player.Season, current))
			return;

		string? ended = player.Season;
		bool reset = ended is not null;
		player.Season = current;
		if (!reset)
			return;

		player.Rank.SeasonPoints = config.Ranks.StartPoints;
		// The database decides here too: points and ranks go on when the season ended with "reset none".
		if (ranksKept.Contains(ended!))
			return;

		player.Rank.Points = config.Ranks.StartPoints;
		player.Rank.RoundPoints = 0;
		player.Rank.RoundReasons.Clear();
		// The database decides, both ways: another server may have ended it with "reset all" while this one says "points",
		// or with "points" while this one says "all". Only a season whose stats were archived resets them.
		if (statsReset.Contains(ended!))
			player.ArchiveAndResetCounters(DateTime.UtcNow);
		if (player.IsValid)
			ranks.RefreshRank(player, announce: false, allowRewards: false);
	}

	/// <summary>True when season id <paramref name="season"/> started before <paramref name="current"/>. Ids are yyyy-MM-dd, so ordinal order is date order.</summary>
	internal static bool IsOlder(string season, string current) => string.CompareOrdinal(season, current) < 0;

	/// <summary>Reminds a joining player in the season's last days.</summary>
	public void Greet(K4Player player)
	{
		if (Current is not string current || !SeasonClock.EndsSoon(current, DateTime.UtcNow, zone, Length) || !player.IsValid)
			return;

		string name = SeasonClock.Name(current, player.Controller.GetLanguage(), Length);
		string left = TimeLeft(player.Controller, current);
		chat.Tell(player.Controller, config.Seasons.KeepsRanks ? "season.ending-keep" : config.Seasons.ResetsStats ? "season.ending-all" : "season.ending", name, left);

		int placement = player.Rank?.TopPlacement ?? 0;
		hud.Hud?.Toast(player, new Toast(chat.For(player.Controller, "toast.season-ending"), chat.For(player.Controller, "toast.season-ending-text", name, left),
			placement > 0 ? $"#{placement}" : "", "ic-clock", ToastColor.Gold));
	}

	/// <summary>"2d, 4h" until the season ends, with the reader's unit names.</summary>
	public string TimeLeft(CounterStrikeSharp.API.Core.CCSPlayerController? reader, string season)
		=> PlaytimeCounters.Format((int)Math.Min(SeasonClock.Left(season, DateTime.UtcNow, zone, Length).TotalSeconds, int.MaxValue),
			unit => chat.For(reader, $"unit.{unit}"), 2);
}
