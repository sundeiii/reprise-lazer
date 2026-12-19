// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Localisation;
using osu.Game.Localisation;
using osu.Game.Users;
using osuTK.Graphics;

namespace osu.Game.Skinning.Select
{
    /// <summary>
    /// Reprise: what a player's doing as osu!stable's online users list knows it (its bStatus, the map's name, the mode), with their clock's
    /// offset from UTC and where they are when known (a stable player's, from their login). A lazer player's comes from their presence.
    /// </summary>
    public record LegacyUserStatus(int Action, string? Beatmap = null, int? Mode = null, int? UtcOffset = null, float? Latitude = null, float? Longitude = null)
    {
        // Stable's bStatus.
        public const int IDLE = 0;
        public const int AFK = 1;
        public const int PLAYING = 2;
        public const int EDITING = 3;
        public const int MODDING = 4;
        public const int MULTIPLAYER = 5;
        public const int WATCHING = 6;
        public const int TESTING = 8;
        public const int SUBMITTING = 9;
        public const int PAUSED = 10;
        public const int LOBBY = 11;
        public const int MULTIPLAYING = 12;
        public const int OSU_DIRECT = 13;

        private static readonly string[] words =
        {
            "Idle", "Afk", "Playing", "Editing", "Modding", "Multiplayer", "Watching", "Unknown", "Testing", "Submitting", "Paused", "Lobby",
            "Multiplaying", "OsuDirect",
        };

        /// <summary>Stable's word for it (the status's name, as its list writes it).</summary>
        public string Word => Action >= 0 && Action < words.Length ? words[Action] : "Idle";

        private static readonly LocalisableString[] shown_words =
        {
            StableStrings.StatusIdle, StableStrings.StatusAfk, StableStrings.StatusPlaying, StableStrings.StatusEditing, StableStrings.StatusModding,
            StableStrings.StatusMultiplayer, StableStrings.StatusWatching, StableStrings.StatusUnknown, StableStrings.StatusTesting,
            StableStrings.StatusSubmitting, StableStrings.StatusPaused, StableStrings.StatusLobby, StableStrings.StatusMultiplaying,
            StableStrings.StatusOsuDirect,
        };

        /// <summary><see cref="Word"/> as shown, in the game's language.</summary>
        public LocalisableString ShownWord => Action >= 0 && Action < shown_words.Length ? shown_words[Action] : StableStrings.StatusIdle;

        /// <summary>Stable's panel colour for it (User.UpdateStatus).</summary>
        public Color4 Colour => Action switch
        {
            PLAYING or PAUSED => new Color4(140, 160, 160, 255),
            EDITING => new Color4(160, 60, 60, 255),
            MODDING => new Color4(60, 160, 60, 255),
            WATCHING => new Color4(60, 60, 160, 255),
            TESTING => new Color4(160, 60, 160, 255),
            MULTIPLAYER or LOBBY => new Color4(164, 108, 28, 255),
            MULTIPLAYING => new Color4(221, 190, 0, 255),
            SUBMITTING => new Color4(139, 238, 180, 255),
            AFK => new Color4(10, 10, 10, 255),
            _ => new Color4(10, 29, 75, 255),
        };

        /// <summary>Whether stable shows a map with it (only while doing something with one).</summary>
        public bool ShowsBeatmap => Action is PLAYING or PAUSED or EDITING or MODDING or WATCHING or TESTING or MULTIPLAYING or SUBMITTING;

        /// <summary>Where they are on the world map, when known (stable sends 0, 0 for a player who hides it).</summary>
        public bool HasLocation => Latitude is float lat && Longitude is float lon && (lat != 0 || lon != 0);

        /// <summary>A lazer player's, from their presence.</summary>
        public static LegacyUserStatus FromPresence(UserPresence? presence)
        {
            switch (presence?.Activity)
            {
                case UserActivity.InMultiplayerGame game:
                    return new LegacyUserStatus(MULTIPLAYING, game.BeatmapDisplayTitle, game.RulesetID);

                case UserActivity.SpectatingMultiplayerGame game:
                    return new LegacyUserStatus(WATCHING, game.BeatmapDisplayTitle, game.RulesetID);

                case UserActivity.InGame game:
                    return new LegacyUserStatus(PLAYING, game.BeatmapDisplayTitle, game.RulesetID);

                case UserActivity.TestingBeatmap edit:
                    return new LegacyUserStatus(TESTING, edit.BeatmapDisplayTitle);

                case UserActivity.ModdingBeatmap edit:
                    return new LegacyUserStatus(MODDING, edit.BeatmapDisplayTitle);

                case UserActivity.EditingBeatmap edit:
                    return new LegacyUserStatus(EDITING, edit.BeatmapDisplayTitle);

                case UserActivity.WatchingReplay watching:
                    return new LegacyUserStatus(WATCHING, watching.BeatmapDisplayTitle);

                case UserActivity.InLobby:
                case UserActivity.SearchingForLobby:
                case UserActivity.InDailyChallengeLobby:
                    return new LegacyUserStatus(MULTIPLAYER);
            }

            return new LegacyUserStatus(presence?.Status == UserStatus.DoNotDisturb ? AFK : IDLE);
        }
    }
}
