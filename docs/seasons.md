# Seasons

[Back to the README](../README.md)

By default a season is one month. On the 1st of each month at midnight (in `missions.timezone`), everyone's points go back to `ranks.start-points` and the race starts again. The length and what a season end resets can be changed, see [Season length and resets](#season-length-and-resets). Before that, each player's final points, rank and position are kept, so nothing is lost: players see their past seasons on their [profile](profiles.md), and the Top tab can switch to any finished season's final standings.

Seasons are on by default from 7.0 (`modules.seasons`). They need the ranks module.

## The first season after updating

Updating never resets anyone. The month you install 7.0 in is the first season, and it starts with the points players already have. The first reset happens on the 1st of the next month. Players who still have points from before seasons but do not play that month are kept in that first season's results too, so their old points can always be looked up (and restored, see below).

## What happens when a season ends

| Resets | Stays |
| --- | --- |
| Points, back to `ranks.start-points` | Stats, playtime, achievements and their rewards |
| Rank, back to the starting rank | Missions, the mission streak |
| Rank reward claims, so rewards can be earned again | Weapon kills and the achievements shown on profiles |

That is the default, `"reset": "points"`. With `"reset": "all"`, stats, playtime and weapon kills move to the left column too: they are saved for the season, then start from zero. With `"reset": "none"`, points and ranks stay as well, see [Ranks that last](#ranks-that-last).

In the last 3 days of a season, players are told when it ends as they join. When it ends, everyone online gets a chat line and, with the panel, a pop-up. `!season` shows the current season and how long is left.

Rank rewards can be earned again in every season, so a reward's server command runs again when a player reaches that rank again. Use commands that are safe to run twice, such as giving a VIP flag that already exists.

## Season length and resets

```jsonc
"seasons": {
  "length-days": 0,
  "start-date": "",
  "reset": "points"
}
```

| Setting | What it does |
| --- | --- |
| `length-days` | `0` (the default): a calendar month, from the 1st. Any other number, 1 to 365: each season runs that many days |
| `start-date` | With `length-days`: the day the day seasons start, such as `"2026-12-15"`. Until then the running season simply continues; from then on a new season starts every `length-days` days. Empty: each season runs `length-days` days from the day it started |
| `reset` | `"points"` (the default): points, ranks and rank reward claims start over. `"all"`: stats, playtime and weapon kills start over too. `"none"`: points and ranks stay, and a separate season score starts over |

Examples:

- `"length-days": 7, "start-date": "2026-12-07"`: weekly seasons from Monday to Sunday.
- `"length-days": 14, "start-date": "2026-12-15"`: two-week seasons from the 15th. If today is the 10th, the current season ends on the 15th and the first two-week season starts then.
- `"length-days": 30, "start-date": "2027-01-01"`, set in early December: the December season keeps running until 1 January, then 30-day seasons start.
- `"length-days": 90`: three-month seasons, counted from the day the current season started.

Changing the length takes effect for the season that is running: it ends on the start date if that is still ahead, otherwise on the first new boundary after the day it started (or right away, if that day has passed). A season that runs by days is named by its start date ("15 Dec 2026"), a monthly one by its month ("December 2026"). Once seasons run by days, earlier monthly seasons are also shown by their start date ("1 Nov 2026").

With `"reset": "all"`, each player's stats, playtime and weapon kills are saved for the season before they go back to zero, in `k4seasonstats` (every `k4stats` and `k4times` column) and `k4seasonweapons`. Players are told in chat that their stats and playtime start over too. Achievements, missions and the mission streak are kept in both modes. Progress toward achievements counts all seasons together, so an achievement for 1,000 kills still counts the kills from earlier seasons. Achievements are never unlocked twice, so their rewards are not paid again. With `storage.levelranks.enabled`, the LevelRanks table's kills, deaths, playtime and other counters go back to zero too.

Use the same `seasons` settings on every server sharing a database, and update every server to 8.2.1 or later before the first `"reset": "all"` season ends. A server on an older version would write last season's stats back for its online players.

A `"reset": "all"` season end saves and clears every player's stats in one step, and other servers sharing the database wait for it. On a large database, try it once on a copy first (end a season with `css_k4_season end` on a test server pointed at the copy) to see how long it takes.

To go back to a version before 8.2.0, remove the `seasons` section from `k4-system.jsonc` first. Older versions do not know it and stop tracking until it is removed. The database works with older versions as it is.

## Ranks that last

```jsonc
"seasons": {
  "reset": "none"
}
```

With this, a season end takes nothing away from a player's total. Every player has two numbers:

- **Points**, over all seasons. They decide the rank and its rewards, and never start over.
- **Season score**, the points earned this season. It decides the season leaderboard and goes back to `ranks.start-points` when a new season starts.

Kills, missions, duels and everything else that gives or takes points counts for both. Neither goes below zero. A duel only moves season points the players have: with a season score of 0, a stake counts for the total alone.

| Where | What it shows |
| --- | --- |
| Leaderboard tab | The running season first. One step newer is "All time", one step older the past seasons |
| Home and Profile tabs | The rank and total points, with the season position (`#12`); Home also has the season's top players |
| `!top`, `!top all` | The season, and all time (in chat, when the panel is off) |
| `!rank`, `!profile` in chat | Total points with the all-time position, and the season score with the season position |
| `!rank` with `commands.rank-to-everyone` | Total points and the all-time position |
| Position tags such as `#1` | The season position |

Good to know:

- Turning it on in the middle of a season keeps that season going: the points earned in it so far are its score. Points that earlier season ends already took away are not added back.
- Rank rewards are earned once, because ranks no longer start over.
- `css_givepoints` and `css_removepoints` change both numbers. `css_setpoints` changes only the total, so you can give someone an old rank back without putting them on top of the season. A rank reset clears both.
- Other plugins read and set the total points. A change they make counts for the season too.
- Every server sharing a database needs 8.3.0 or later and the same `seasons` settings. The server that ends the season decides what resets.
- Switching back to `"points"` or `"all"` brings the old behavior back: the next season end resets everyone's points and rank, including those collected over many seasons.

To go back to a version before 8.3.0, set `reset` to `"points"` first. Older versions do not know `"none"`, and their next season end resets points and ranks.

## Commands

```text
!season              the current season and when it ends (everyone)
css_k4_season        the same, for admins and the server console
css_k4_season end    ends the season now and starts a new one today (@k4system/admin)
```

A season ended early with `css_k4_season end` still ends on the 1st of the next month (or, with `length-days`, on the next boundary: `length-days` after today without a `start-date`), so the rhythm stays. Only one season can start per day.

## Several servers on one database

The season is stored in the database, so every server sharing it plays the same season. When it ends, the first server to notice saves its players and ends it; the others pick up the new season within a minute and reset their players. Points earned on the other servers in the last minutes before the end may be missing from the final results, because those servers had not saved them yet.

Use the same `modules.seasons` setting on every server that shares a database. A server with seasons off saves its players' points as before 7.0, so a player who was online there during the reset keeps their old points.

## Turning seasons off

Set `modules.seasons` to `false`. Points then keep growing as before 7.0. With `"reset": "none"`, the leaderboard shows total points while seasons are off. Finished seasons stay in the database. Turning seasons on again later ends the stored season at once if its month is over.

## Undoing a reset

Every season's final points are in the `k4seasons` table (with your table prefix). To put a season's final points back, for example after a mistaken `css_k4_season end`, stop every server using the database, then run:

```sql
UPDATE `k4ranks` SET
  `points` = (SELECT s.`points` FROM `k4seasons` s WHERE s.`season` = '2026-11-01' AND s.`steam_id` = `k4ranks`.`steam_id`),
  `season_points` = (SELECT s.`points` FROM `k4seasons` s WHERE s.`season` = '2026-11-01' AND s.`steam_id` = `k4ranks`.`steam_id`),
  `rank` = (SELECT s.`rank` FROM `k4seasons` s WHERE s.`season` = '2026-11-01' AND s.`steam_id` = `k4ranks`.`steam_id`)
WHERE `steam_id` IN (SELECT `steam_id` FROM `k4seasons` WHERE `season` = '2026-11-01');

-- Make it the running season again, so it is not also listed as finished.
UPDATE `k4seasons` SET `points` = NULL, `rank` = NULL WHERE `season` = '2026-11-01';
UPDATE `k4seasonstate` SET `season` = '2026-11-01' WHERE `id` = 1;
```

Replace `2026-11-01` with the season you want back (its start date; `!season` and the Top tab show the month). Points earned after the reset are lost by this. If the season ended with `"reset": "none"`, points and ranks were never taken away: leave out the `points` and `rank` lines of the first statement, so only `season_points` is put back. Rank reward claims are not restored; rewards are earned again as players reach their ranks.

With `"reset": "all"`, the season's stats and playtime are in `k4seasonstats` and its weapon kills in `k4seasonweapons`. Undoing such a season end needs these steps too, in the same stop of the servers, right after the ones above. Stats earned after the reset are lost by this, like points.

```sql
UPDATE `k4stats` SET
  `kills` = (SELECT a.`kills` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `firstblood` = (SELECT a.`firstblood` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `deaths` = (SELECT a.`deaths` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `assists` = (SELECT a.`assists` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `shoots` = (SELECT a.`shoots` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `hits_taken` = (SELECT a.`hits_taken` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `hits_given` = (SELECT a.`hits_given` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `headshots` = (SELECT a.`headshots` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `chest_hits` = (SELECT a.`chest_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `stomach_hits` = (SELECT a.`stomach_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `left_arm_hits` = (SELECT a.`left_arm_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `right_arm_hits` = (SELECT a.`right_arm_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `left_leg_hits` = (SELECT a.`left_leg_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `right_leg_hits` = (SELECT a.`right_leg_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `neck_hits` = (SELECT a.`neck_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `unused_hits` = (SELECT a.`unused_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `gear_hits` = (SELECT a.`gear_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `special_hits` = (SELECT a.`special_hits` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `grenades` = (SELECT a.`grenades` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `mvp` = (SELECT a.`mvp` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `round_win` = (SELECT a.`round_win` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `round_lose` = (SELECT a.`round_lose` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `game_win` = (SELECT a.`game_win` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `game_lose` = (SELECT a.`game_lose` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `rounds_overall` = (SELECT a.`rounds_overall` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `rounds_ct` = (SELECT a.`rounds_ct` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `rounds_t` = (SELECT a.`rounds_t` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `bomb_planted` = (SELECT a.`bomb_planted` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `bomb_defused` = (SELECT a.`bomb_defused` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `hostage_rescued` = (SELECT a.`hostage_rescued` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `hostage_killed` = (SELECT a.`hostage_killed` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `noscope_kill` = (SELECT a.`noscope_kill` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `penetrated_kill` = (SELECT a.`penetrated_kill` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `thrusmoke_kill` = (SELECT a.`thrusmoke_kill` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `flashed_kill` = (SELECT a.`flashed_kill` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `dominated_kill` = (SELECT a.`dominated_kill` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `revenge_kill` = (SELECT a.`revenge_kill` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`),
  `assist_flash` = (SELECT a.`assist_flash` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4stats`.`steam_id`)
WHERE `steam_id` IN (SELECT `steam_id` FROM `k4seasonstats` WHERE `season` = '2026-11-01');

UPDATE `k4times` SET
  `all` = (SELECT a.`all` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4times`.`steam_id`),
  `ct` = (SELECT a.`ct` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4times`.`steam_id`),
  `t` = (SELECT a.`t` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4times`.`steam_id`),
  `spec` = (SELECT a.`spec` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4times`.`steam_id`),
  `alive` = (SELECT a.`alive` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4times`.`steam_id`),
  `dead` = (SELECT a.`dead` FROM `k4seasonstats` a WHERE a.`season` = '2026-11-01' AND a.`steam_id` = `k4times`.`steam_id`)
WHERE `steam_id` IN (SELECT `steam_id` FROM `k4seasonstats` WHERE `season` = '2026-11-01');

DELETE FROM `k4weaponkills` WHERE `steam_id` IN (SELECT `steam_id` FROM `k4seasonstats` WHERE `season` = '2026-11-01');
INSERT INTO `k4weaponkills` (`steam_id`, `weapon`, `kills`)
  SELECT `steam_id`, `weapon`, `kills` FROM `k4seasonweapons` WHERE `season` = '2026-11-01';

-- Last: the season is running again, so its archive copy goes.
DELETE FROM `k4seasonstats` WHERE `season` = '2026-11-01';
DELETE FROM `k4seasonweapons` WHERE `season` = '2026-11-01';
```

## Tables

| Table | Holds |
| --- | --- |
| `k4ranks` | `points`: the total that decides the rank. `season_points`: the season score (the same number unless `"reset": "none"`) |
| `k4seasonskept` | The seasons that ended with `"reset": "none"` |
| `k4seasonstate` | The current season (one row) |
| `k4seasons` | One row per player and season: best points, and once the season ends, the final points and rank |
| `k4seasonstats` | With `"reset": "all"`: one row per player and finished season, with every stats and playtime column as the season ended |
| `k4seasonweapons` | With `"reset": "all"`: each player's kills per weapon in each finished season |

Season results are kept when inactive players are purged, so past leaderboards stay complete.
