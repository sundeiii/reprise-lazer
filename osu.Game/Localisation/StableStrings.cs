// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;

namespace osu.Game.Localisation
{
    /// <summary>
    /// Reprise: the text of the osu!stable-style screens (song select, the F9 chat, the results, the beatmap page). Its translations are
    /// osu.Game's own (Localisation/Reprise/Stable.*.resx), those osu! has the same text for copied from osu!'s.
    /// </summary>
    public static class StableStrings
    {
        private const string prefix = @"osu.Game.Localisation.Reprise.Stable";

        // ---- Song select: grouping and sorting ----

        public static LocalisableString NoGrouping => get(@"no_grouping", @"No Grouping");
        public static LocalisableString ByDifficulty => get(@"by_difficulty", @"By Difficulty");
        public static LocalisableString ByArtist => get(@"by_artist", @"By Artist");
        public static LocalisableString RecentlyPlayed => get(@"recently_played", @"Recently Played");
        public static LocalisableString Collections => get(@"collections", @"Collections");
        public static LocalisableString ByDateAdded => get(@"by_date_added", @"By Date Added");
        public static LocalisableString ByBPM => get(@"by_bpm", @"By BPM");
        public static LocalisableString ByCreator => get(@"by_creator", @"By Creator");
        public static LocalisableString ByLength => get(@"by_length", @"By Length");
        public static LocalisableString ByTitle => get(@"by_title", @"By Title");
        public static LocalisableString ByRankAchieved => get(@"by_rank_achieved", @"By Rank Achieved");
        public static LocalisableString BySource => get(@"by_source", @"By Source");
        public static LocalisableString ByRankedStatus => get(@"by_ranked_status", @"By Ranked Status");
        public static LocalisableString Favourites => get(@"favourites", @"Favourites");
        public static LocalisableString MyMaps => get(@"my_maps", @"My Maps");
        public static LocalisableString ByLastPlayed => get(@"by_last_played", @"By Last Played");
        public static LocalisableString ByDateRanked => get(@"by_date_ranked", @"By Date Ranked");
        public static LocalisableString ByDateSubmitted => get(@"by_date_submitted", @"By Date Submitted");
        public static LocalisableString Group => get(@"group", @"Group");
        public static LocalisableString Sort => get(@"sort", @"Sort");
        public static LocalisableString Search => get(@"search", @"Search:");
        public static LocalisableString TypeToSearch => get(@"type_to_search", @"Type to search!");

        // ---- Song select: the beatmap ----

        /// <summary>"Mapped by {0}"</summary>
        public static LocalisableString MappedBy(string mapper) => get(@"mapped_by", @"Mapped by {0}", mapper);

        /// <summary>"Length: {0} BPM: {1} Objects: {2}"</summary>
        public static LocalisableString LengthLine(string length, string bpm, string objects) => get(@"length_line", @"Length: {0} BPM: {1} Objects: {2}", length, bpm, objects);

        /// <summary>A carousel group's "{0} (1 map)"</summary>
        public static LocalisableString GroupOneMap(LocalisableString group) => get(@"group_one_map", @"{0} (1 map)", group);

        /// <summary>A carousel group's "{0} ({1} maps)"</summary>
        public static LocalisableString GroupMaps(LocalisableString group, string count) => get(@"group_maps", @"{0} ({1} maps)", group, count);

        // ---- Song select: the leaderboard ----

        public static LocalisableString LocalRanking => get(@"local_ranking", @"Local Ranking");
        public static LocalisableString CountryRanking => get(@"country_ranking", @"Country Ranking");
        public static LocalisableString GlobalRanking => get(@"global_ranking", @"Global Ranking");
        public static LocalisableString GlobalRankingSelectedMods => get(@"global_ranking_selected_mods", @"Global Ranking (Selected Mods)");
        public static LocalisableString FriendRanking => get(@"friend_ranking", @"Friend Ranking");
        public static LocalisableString PersonalBest => get(@"personal_best", @"Personal Best");
        public static LocalisableString NoPersonalRecord => get(@"no_personal_record", @"No personal record set");
        public static LocalisableString NoRecords => get(@"no_records", @"No records set!");
        public static LocalisableString SignInForRankings => get(@"sign_in_for_rankings", @"Please sign in to view online rankings!");
        public static LocalisableString NeedSupporter => get(@"need_supporter", @"You need to be a supporter to use this ranking.");
        public static LocalisableString NeedTeam => get(@"need_team", @"You need to be in a team to use this ranking.");
        public static LocalisableString CouldNotGetRankings => get(@"could_not_get_rankings", @"Couldn't get the rankings.");
        public static LocalisableString NoOnlineRankings => get(@"no_online_rankings", @"No online rankings for this beatmap.");

        /// <summary>"#{0} of {1}"</summary>
        public static LocalisableString PlaceOf(string place, string total) => get(@"place_of", @"#{0} of {1}", place, total);

        /// <summary>"Score: {0} ({1}x)"</summary>
        public static LocalisableString ScoreLine(string score, string combo) => get(@"score_line", @"Score: {0} ({1}x)", score, combo);

        /// <summary>"Achieved on {0}"</summary>
        public static LocalisableString AchievedOn(string date) => get(@"achieved_on", @"Achieved on {0}", date);

        /// <summary>"Accuracy:{0}%"</summary>
        public static LocalisableString AccuracyLine(string accuracy) => get(@"accuracy_line", @"Accuracy:{0}%", accuracy);

        /// <summary>"Mods:{0}"</summary>
        public static LocalisableString ModsLine(LocalisableString mods) => get(@"mods_line", @"Mods:{0}", mods);

        public static LocalisableString NoMods => get(@"no_mods", @"None");

        // ---- Song select: mods ----

        public static LocalisableString DifficultyReduction => get(@"difficulty_reduction", @"Difficulty Reduction");
        public static LocalisableString DifficultyIncrease => get(@"difficulty_increase", @"Difficulty Increase");
        public static LocalisableString Special => get(@"special", @"Special");

        /// <summary>"Score Multiplier: {0}x"</summary>
        public static LocalisableString ScoreMultiplier(string multiplier) => get(@"score_multiplier", @"Score Multiplier: {0}x", multiplier);

        // ---- Players (the user panels) ----

        /// <summary>"Performance:{0}pp"</summary>
        public static LocalisableString PerformanceLine(string pp) => get(@"performance_line", @"Performance:{0}pp", pp);

        /// <summary>"Play Count: {0} (Lv{1})"</summary>
        public static LocalisableString PlayCountLine(string count, string level) => get(@"play_count_line", @"Play Count: {0} (Lv{1})", count, level);

        public static LocalisableString StatusIdle => get(@"status_idle", @"Idle");
        public static LocalisableString StatusAfk => get(@"status_afk", @"Afk");
        public static LocalisableString StatusPlaying => get(@"status_playing", @"Playing");
        public static LocalisableString StatusEditing => get(@"status_editing", @"Editing");
        public static LocalisableString StatusModding => get(@"status_modding", @"Modding");
        public static LocalisableString StatusMultiplayer => get(@"status_multiplayer", @"Multiplayer");
        public static LocalisableString StatusWatching => get(@"status_watching", @"Watching");
        public static LocalisableString StatusUnknown => get(@"status_unknown", @"Unknown");
        public static LocalisableString StatusTesting => get(@"status_testing", @"Testing");
        public static LocalisableString StatusSubmitting => get(@"status_submitting", @"Submitting");
        public static LocalisableString StatusPaused => get(@"status_paused", @"Paused");
        public static LocalisableString StatusLobby => get(@"status_lobby", @"Lobby");
        public static LocalisableString StatusMultiplaying => get(@"status_multiplaying", @"Multiplaying");
        public static LocalisableString StatusOsuDirect => get(@"status_osu_direct", @"OsuDirect");

        // ---- The F9 chat ----

        public static LocalisableString Filter => get(@"filter", @"Filter:");
        public static LocalisableString LockPanels => get(@"lock_panels", @"Lock Panels");
        public static LocalisableString FilterAll => get(@"filter_all", @"All");
        public static LocalisableString FilterFriends => get(@"filter_friends", @"Friends");
        public static LocalisableString FilterCountry => get(@"filter_country", @"Country");
        public static LocalisableString SortName => get(@"sort_name", @"Name");
        public static LocalisableString SortRank => get(@"sort_rank", @"Rank");
        public static LocalisableString SortLocation => get(@"sort_location", @"Location");
        public static LocalisableString SortTimeZone => get(@"sort_time_zone", @"Time Zone");
        public static LocalisableString SortWorldMap => get(@"sort_world_map", @"World Map");
        public static LocalisableString HideChat => get(@"hide_chat", @"Hide the chat (F8)");
        public static LocalisableString OnlineUsers => get(@"online_users", @"Online users (Ctrl+F8)");
        public static LocalisableString AutoHideChat => get(@"auto_hide_chat", @"Hide the chat while playing and bring it back after");
        public static LocalisableString ChatTicker => get(@"chat_ticker", @"Show new messages along the bottom while the chat is hidden");
        public static LocalisableString Connecting => get(@"connecting", @"Connecting...");
        public static LocalisableString AttemptingToJoin => get(@"attempting_to_join", @"Attempting to join channel...");

        /// <summary>"Welcome to osu!Bancho, {0}!"</summary>
        public static LocalisableString Welcome(string username) => get(@"welcome", @"Welcome to osu!Bancho, {0}!", username);

        public static LocalisableString CommandHelp => get(@"command_help", @"For command help, type !help for server-side commands, /help for client-side commands.");
        public static LocalisableString ReportHelp => get(@"report_help", @"If you see any bad behaviour (spamming/insulting/abuse), use !report <username> <reason> to contact an admin.");

        /// <summary>"Joined {0}!"</summary>
        public static LocalisableString Joined(string channel) => get(@"joined", @"Joined {0}!", channel);

        public static LocalisableString SelectChannel => get(@"select_channel", @"Select any channel you wish to join!");
        public static LocalisableString Close => get(@"close", @"Close");
        public static LocalisableString JoinChannel => get(@"join_channel", @"Join a channel");
        public static LocalisableString NoDescription => get(@"no_description", @"No description available.");

        /// <summary>"{0} ({1} users)"</summary>
        public static LocalisableString ChannelUsers(LocalisableString topic, string users) => get(@"channel_users", @"{0} ({1} users)", topic, users);

        /// <summary>"{0} Users Connected"</summary>
        public static LocalisableString UsersConnected(LocalisableString count) => get(@"users_connected", @"{0} Users Connected", count);

        public static LocalisableString NotConnected => get(@"not_connected", @"Not connected");
        public static LocalisableString ViewProfile => get(@"view_profile", @"View Profile");
        public static LocalisableString StartChat => get(@"start_chat", @"Start Chat");
        public static LocalisableString NoPlayersFound => get(@"no_players_found", @"No players found.");
        public static LocalisableString Spectate => get(@"spectate", @"Spectate");
        public static LocalisableString Cancel => get(@"cancel", @"Cancel");

        // ---- osu!stable's results ----

        /// <summary>" by {0}" (after the beatmap's title and difficulty)</summary>
        public static LocalisableString ByMapper(string mapper) => get(@"by_mapper", @" by {0}", mapper);

        /// <summary>"{0} plays"</summary>
        public static LocalisableString Plays(string count) => get(@"plays", @"{0} plays", count);

        /// <summary>" since {0}"</summary>
        public static LocalisableString Since(string date) => get(@"since", @" since {0}", date);

        /// <summary>" | {0}% pass rate"</summary>
        public static LocalisableString PassRate(string rate) => get(@"pass_rate", @" | {0}% pass rate", rate);

        /// <summary>"Beatmap by {0}"</summary>
        public static LocalisableString BeatmapBy(string mapper) => get(@"beatmap_by", @"Beatmap by {0}", mapper);

        /// <summary>"Played by {0} on {1}."</summary>
        public static LocalisableString PlayedByOn(string player, string date) => get(@"played_by_on", @"Played by {0} on {1}.", player, date);

        /// <summary>"You achieved the #{0} score on local rankings!"</summary>
        public static LocalisableString LocalRank(string rank) => get(@"local_rank", @"You achieved the #{0} score on local rankings!", rank);

        public static LocalisableString LocalPlayerName => get(@"local_player_name", @"Local player name:");
        public static LocalisableString ExportReplay => get(@"export_replay", @"Export replay as .osr");
        public static LocalisableString OnlineFavourite => get(@"online_favourite", @"Online Favourite");
        public static LocalisableString Overall => get(@"overall", @"Overall");
        public static LocalisableString Accuracy => get(@"accuracy", @"Accuracy");
        public static LocalisableString MaxCombo => get(@"max_combo", @"Max Combo");
        public static LocalisableString RankedScore => get(@"ranked_score", @"Ranked Score");
        public static LocalisableString TotalScore => get(@"total_score", @"Total Score");
        public static LocalisableString Performance => get(@"performance", @"Performance");
        public static LocalisableString LoadingResults => get(@"loading_results", @"Loading results...");
        public static LocalisableString OverallRanking => get(@"overall_ranking", @"Overall Ranking");
        public static LocalisableString BeatmapRanking => get(@"beatmap_ranking", @"Beatmap Ranking");
        public static LocalisableString New => get(@"new", @"new!");

        /// <summary>"your best: {0}"</summary>
        public static LocalisableString YourBest(string best) => get(@"your_best", @"your best: {0}", best);

        public static LocalisableString RatingUnavailable => get(@"rating_unavailable", @"Rating is not available for this beatmap.");
        public static LocalisableString PleaseRate => get(@"please_rate", @"Please take a second to rate this beatmap by clicking a star below!");
        public static LocalisableString SendingRating => get(@"sending_rating", @"Sending your rating...");
        public static LocalisableString RatingNotSent => get(@"rating_not_sent", @"Your rating couldn't be sent.");

        /// <summary>"Thanks for rating! (you gave {0}) This beatmap's rating is now {1}."</summary>
        public static LocalisableString ThanksForRating(string vote, string total) => get(@"thanks_for_rating", @"Thanks for rating! (you gave {0}) This beatmap's rating is now {1}.", vote, total);

        public static LocalisableString OnlineRanking => get(@"online_ranking", @"▼ Online Ranking ▼");

        // ---- The redesigned results ----

        public static LocalisableString Circles => get(@"circles", @"Circles");
        public static LocalisableString SlidersAndSpinners => get(@"sliders_and_spinners", @"Sliders & Spinners");
        public static LocalisableString CircleSize => get(@"circle_size", @"Circle Size");
        public static LocalisableString ApproachRate => get(@"approach_rate", @"Approach Rate");
        public static LocalisableString OverallDifficulty => get(@"overall_difficulty", @"Accuracy");
        public static LocalisableString HPDrain => get(@"hp_drain", @"HP Drain");
        public static LocalisableString MappedByLower => get(@"mapped_by_lower", @"mapped by");
        public static LocalisableString PlayedBy => get(@"played_by", @"played by");
        public static LocalisableString TagTheBeatmap => get(@"tag_the_beatmap", @"Tag the beatmap");
        public static LocalisableString SaveReplay => get(@"save_replay", @"Save Replay");
        public static LocalisableString GlobalRank => get(@"global_rank", @"Global rank");
        public static LocalisableString ScopeGlobal => get(@"scope_global", @"Global");
        public static LocalisableString ScopeCountry => get(@"scope_country", @"Country");
        public static LocalisableString ScopeTeam => get(@"scope_team", @"Team");
        public static LocalisableString ScopeFriends => get(@"scope_friends", @"Friends");
        public static LocalisableString ScopeLocal => get(@"scope_local", @"Local");
        public static LocalisableString Loading => get(@"loading", @"Loading...");
        public static LocalisableString SignInForLeaderboard => get(@"sign_in_for_leaderboard", @"Sign in to see the leaderboard.");
        public static LocalisableString LeaderboardNotOpen => get(@"leaderboard_not_open", @"This leaderboard isn't open to you.");
        public static LocalisableString NotInTeam => get(@"not_in_team", @"You aren't in a team.");
        public static LocalisableString NoLeaderboard => get(@"no_leaderboard", @"This beatmap has no leaderboard.");
        public static LocalisableString LeaderboardFailed => get(@"leaderboard_failed", @"The leaderboard couldn't be loaded.");
        public static LocalisableString NoScoresYet => get(@"no_scores_yet", @"No scores yet.");
        public static LocalisableString Score => get(@"score", @"Score");
        public static LocalisableString Player => get(@"player", @"Player");
        public static LocalisableString Time => get(@"time", @"Time");
        public static LocalisableString Great => get(@"great", @"Great");
        public static LocalisableString Ok => get(@"ok", @"Ok");
        public static LocalisableString Meh => get(@"meh", @"Meh");
        public static LocalisableString Miss => get(@"miss", @"Miss");
        public static LocalisableString MapRank => get(@"map_rank", @"Map rank");
        public static LocalisableString CountryMapRank => get(@"country_map_rank", @"Country map rank");
        public static LocalisableString ProfileUpdate => get(@"profile_update", @"Profile update");
        public static LocalisableString Waiting => get(@"waiting", @"waiting...");
        public static LocalisableString Updated => get(@"updated", @"updated");

        // ---- The beatmap page ----

        public static LocalisableString CreatedBy => get(@"created_by", @"created by");
        public static LocalisableString NominatedBy => get(@"nominated_by", @"Nominated by");
        public static LocalisableString SubmittedOn => get(@"submitted_on", @"Submitted on");

        /// <summary>"{0} on" (its status: "Ranked on", "Loved on"...)</summary>
        public static LocalisableString StatusOn(LocalisableString status) => get(@"status_on", @"{0} on", status);

        public static LocalisableString UpdatedOn => get(@"updated_on", @"Updated on");
        public static LocalisableString Source => get(@"source", @"Source");
        public static LocalisableString Genre => get(@"genre", @"Genre");
        public static LocalisableString Language => get(@"language", @"Language");
        public static LocalisableString Tag => get(@"tag", @"Tag");

        /// <summary>"+{0} more"</summary>
        public static LocalisableString MoreTags(string count) => get(@"more_tags", @"+{0} more", count);

        public static LocalisableString ShowLess => get(@"show_less", @"show less");
        public static LocalisableString CircleCount => get(@"circle_count", @"Circle Count");
        public static LocalisableString SliderCount => get(@"slider_count", @"Slider Count");
        public static LocalisableString SpinnerCount => get(@"spinner_count", @"Spinner Count");

        /// <summary>"{0} passes of {1} plays"</summary>
        public static LocalisableString PassesOf(string passes, string plays) => get(@"passes_of", @"{0} passes of {1} plays", passes, plays);

        public static LocalisableString StillCalculating => get(@"still_calculating", @"Data still being calculated...");
        public static LocalisableString TotalPlayCount => get(@"total_play_count", @"Total Play Count");
        public static LocalisableString DifficultyPlayCount => get(@"difficulty_play_count", @"Difficulty Play Count");
        public static LocalisableString NoFavourites => get(@"no_favourites", @"No favourites yet");
        public static LocalisableString GoToBeatmap => get(@"go_to_beatmap", @"Go to beatmap");
        public static LocalisableString TabComments => get(@"tab_comments", @"comments");
        public static LocalisableString TabDiscussion => get(@"tab_discussion", @"discussion");
        public static LocalisableString Length => get(@"length", @"Length");

        /// <summary>"Length (Drain length: {0})"</summary>
        public static LocalisableString LengthWithDrain(string drain) => get(@"length_with_drain", @"Length (Drain length: {0})", drain);

        // ---- Song select: stable's option dialogs (F1 mods, F3 beatmap options) ----

        public static LocalisableString ModsIntro => get(@"mods_intro", @"Mods provide different ways to enjoy gameplay. Some have an effect on the score you can achieve during ranked play. Others are just for fun.");
        public static LocalisableString ResetAllMods => get(@"reset_all_mods", @"Reset all mods");
        public static LocalisableString ModSettings => get(@"mod_settings", @"Mod settings");
        public static LocalisableString ManageCollections => get(@"manage_collections", @"Manage collections");
        public static LocalisableString Delete => get(@"delete", @"Delete...");
        public static LocalisableString MarkAsPlayed => get(@"mark_as_played", @"Mark as played");
        public static LocalisableString RemoveFromUnplayed => get(@"remove_from_unplayed", @"Remove from Unplayed");
        public static LocalisableString ClearLocalScores => get(@"clear_local_scores", @"Clear local scores");
        public static LocalisableString Edit => get(@"edit", @"Edit");
        public static LocalisableString ViewBeatmap => get(@"view_beatmap", @"View beatmap");
        public static LocalisableString CopyLink => get(@"copy_link", @"Copy link");

        /// <summary>"This beatmap: {0}"</summary>
        public static LocalisableString ThisBeatmap(LocalisableString title) => get(@"this_beatmap", @"This beatmap: {0}", title);

        private static LocalisableString get(string key, string english, params object?[] args) => new TranslatableString($@"{prefix}:{key}", english, args);
    }
}
