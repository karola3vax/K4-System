namespace K4System.Players;

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using K4System.Missions;
using K4System.Ranks;

public sealed class RankState
{
	public RankState(int points, RankDefinition rank, int topPlacement)
	{
		Points = points;
		Rank = rank;
		TopPlacement = topPlacement;
	}

	public int Points { get; set; }

	/// <summary>Points earned this season. Only used with seasons.reset "none", where <see cref="Points"/> never start over.</summary>
	public int SeasonPoints { get; set; }

	/// <summary>Adds to the points and the season score. Each stops at zero on its own.</summary>
	internal void AddPoints(int amount)
	{
		Points = Domain.PointMath.AddToStored(Points, amount);
		SeasonPoints = Domain.PointMath.AddToStored(SeasonPoints, amount);
	}

	/// <summary>Takes a stake. Returns the part the season score was too low to pay.</summary>
	internal int PayStake(int amount)
	{
		int unpaid = Math.Max(0, amount - SeasonPoints);
		AddPoints(-amount);
		return unpaid;
	}

	/// <summary>Adds held points; <paramref name="notForSeason"/> is the part the season score never paid and does not get back.</summary>
	internal void Receive(int amount, int notForSeason)
	{
		Points = Domain.PointMath.AddToStored(Points, amount);
		SeasonPoints = Domain.PointMath.AddToStored(SeasonPoints, Math.Max(0, amount - notForSeason));
	}

	public RankDefinition Rank { get; set; }

	/// <summary>Set at round start; round win and loss points need a full round on one team.</summary>
	public bool PlayedRound { get; set; }

	/// <summary>The team a player left during this round after starting it there; its loss still counts.</summary>
	public int LeftTeam { get; set; }

	public int RoundPoints { get; set; }

	/// <summary>This round's points by reason key, in the order they first happened, for the round summary.</summary>
	public Dictionary<string, (int Count, int Points)> RoundReasons { get; } = new(StringComparer.Ordinal);

	public bool HideAdminTag { get; set; }

	public bool MuteMessages { get; set; }

	public int TopPlacement { get; set; }
}

/// <summary>
/// One connected player. Only touched on the game thread; background work receives snapshots instead.
/// </summary>
public sealed class K4Player
{
	public K4Player(CCSPlayerController controller)
	{
		Controller = controller;
		Slot = controller.Slot;
		SteamId = controller.SteamID;
		Name = controller.PlayerName;
		IsBot = controller.IsBot;
		IsHltv = controller.IsHLTV;
		LastActivityUtc = DateTime.UtcNow;
		LastPlaytimeRewardUtc = LastActivityUtc;
	}

	public CCSPlayerController Controller { get; }

	public int Slot { get; }

	public ulong SteamId { get; }

	public string Name { get; private set; }

	public bool IsBot { get; }

	public bool IsHltv { get; }

	/// <summary>A real person, not a bot or SourceTV.</summary>
	public bool IsHuman => !IsBot && !IsHltv;

	public bool HasController => Controller.IsValid;

	public bool HasPawn => Controller.PlayerPawn.IsValid;

	public bool IsValid => HasController && HasPawn && Controller.Connected == PlayerConnectedState.Connected;

	public RankState? Rank { get; set; }

	public StatCounters? Stats { get; set; }

	public PlaytimeCounters? Playtime { get; set; }

	/// <summary>
	/// Stats then playtime of earlier seasons that ended with "reset all" (k4stats then k4times column order), so
	/// achievements count all-time totals. Null when there are none.
	/// </summary>
	internal int[]? ArchivedCounters { get; set; }

	/// <summary>Moves the live stats, playtime and weapon kills into the archived totals, then starts them from zero.</summary>
	internal void ArchiveAndResetCounters(DateTime nowUtc)
	{
		int[] archived = ArchivedCounters ?? new int[StatColumns.Names.Count + PlaytimeColumns.Names.Count];
		int[] live = [.. Stats?.ToArray() ?? new int[StatColumns.Names.Count], .. Playtime?.ToArray() ?? new int[PlaytimeColumns.Names.Count]];
		for (int i = 0; i < archived.Length; i++)
			archived[i] = Domain.PointMath.AddClamped(archived[i], live[i]);
		ArchivedCounters = archived;

		Stats?.Reset();
		Playtime?.Reset(nowUtc);
		Profile?.ResetKills();
	}

	public PlayerMissions? Missions { get; set; }

	/// <summary>Null while achievements are off or not loaded yet.</summary>
	public Achievements.PlayerAchievements? Achievements { get; set; }

	/// <summary>Weapon kills and the achievement showcase. Null until loaded.</summary>
	public PlayerProfile? Profile { get; set; }

	/// <summary>How the player gets K4's messages while the panel is on: their own choice or the server's (panorama.toasts).</summary>
	public Config.ToastMode ToastMode { get; set; }

	/// <summary>No panel pop-ups: the player gets chat lines instead.</summary>
	public bool ToastsOff => ToastMode == Config.ToastMode.Chat;

	/// <summary>The player gets the chat line for a message, alone (chat) or with its pop-up (both).</summary>
	public bool WantsChat => ToastMode != Config.ToastMode.Panel;

	/// <summary>Settings changed since the last save, handed to that save; null when unchanged. Toasts is the stored mode number.</summary>
	internal int? UnsavedToasts { get; set; }

	internal bool? UnsavedPointMessages { get; set; }

	/// <summary>One-time toasts already shown in this connection, such as "hold:&lt;rank key&gt;" or "ach90:&lt;id&gt;".</summary>
	internal HashSet<string> ToastsShown { get; } = new(StringComparer.Ordinal);

	/// <summary>The season the player's points belong to. Null while seasons are off.</summary>
	public string? Season { get; set; }

	public int KillStreak { get; set; }

	public DateTime LastKillUtc { get; set; } = DateTime.MinValue;

	public int MatchKills { get; set; }

	/// <summary>Kills on real players since the last death in this map, for the bounty.</summary>
	public int LifeKills { get; set; }

	public DateTime LastActivityUtc { get; set; }

	/// <summary>When the player first joined a team in the current match; null while they have not.</summary>
	public DateTime? MatchJoinedUtc { get; set; }

	public DateTime LastPlaytimeRewardUtc { get; set; }

	public DateTime? LastExpensiveCommandUtc { get; set; }

	public DateTime? LastPersonalResetCommandUtc { get; set; }

	public DateTime? LastPersonalRankResetUtc { get; set; }

	/// <summary>Permissions K4 granted for the current rank. Only these are ever removed again.</summary>
	public HashSet<string> OwnedPermissions { get; } = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Increases on every personal rank reset, so reward claims started before it are discarded.</summary>
	public int RewardResetVersion { get; set; }

	/// <summary>Reward commands waiting to run, by reward id.</summary>
	internal Dictionary<string, RewardCommand> PendingRewards { get; } = new(StringComparer.Ordinal);

	/// <summary>The clan tag K4 last applied, so K4 only clears its own tag.</summary>
	public string? AppliedClanTag { get; set; }

	/// <summary>Increases on every tag decision so late country lookups cannot overwrite a newer tag.</summary>
	public int ClanTagVersion { get; set; }

	public bool Matches(CCSPlayerController? controller)
		=> controller is not null && controller == Controller && (!controller.IsValid || controller.SteamID == SteamId);

	public void RefreshName()
	{
		if (HasController)
			Name = Controller.PlayerName;
	}

	public string ClanTag
	{
		get => Controller.Clan;
		set
		{
			Controller.Clan = value;
			Utilities.SetStateChanged(Controller, "CCSPlayerController", "m_szClan");
		}
	}
}
