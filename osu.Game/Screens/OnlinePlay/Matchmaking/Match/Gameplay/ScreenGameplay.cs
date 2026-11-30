// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading.Tasks;
using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Game.Online.Multiplayer;
using osu.Game.Online.Rooms;
using osu.Game.Scoring;
using osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Components;
using osu.Game.Screens.OnlinePlay.Multiplayer;

namespace osu.Game.Screens.OnlinePlay.Matchmaking.Match.Gameplay
{
    public partial class ScreenGameplay : MultiplayerPlayer
    {
        public ScreenGameplay(Room room, PlaylistItem playlistItem, MultiplayerRoomUser[] users)
            : base(room, playlistItem, users, showFailingOverlay: false)
        {
        }

        /// <summary>
        /// Reprise: the server took the player out of the map (ranked play). When it's because the opponent's game dropped (their leaving
        /// arrives just after), that's said over the map for a few seconds before <paramref name="leave"/>; otherwise it leaves at once.
        /// </summary>
        public void TakenOut(int opponentId, Func<bool> opponentDropped, Action leave)
        {
            Scheduler.AddDelayed(() =>
            {
                if (!opponentDropped())
                {
                    leave();
                    return;
                }

                ShowOpponentLostConnection(opponentId);
                Scheduler.AddDelayed(leave, 3000);
            }, 300);
        }

        /// <summary>
        /// Reprise: ranked play's opponent lost connection, and the server called the round off: said over the map (before the game goes
        /// back to the match, where it's said again until they're back), instead of the map just vanishing.
        /// </summary>
        public void ShowOpponentLostConnection(int userId)
        {
            var banner = new OpponentDisconnectedBanner
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                Margin = new MarginPadding { Top = 90 },
            };

            banner.OnLoadComplete += _ => banner.ShowFor(userId);
            AddInternal(banner);
        }

        protected override async Task PrepareScoreForResultsAsync(Score score)
        {
            await base.PrepareScoreForResultsAsync(score).ConfigureAwait(false);

            Scheduler.Add(() =>
            {
                if (this.IsCurrentScreen())
                    this.Exit();
            });
        }
    }
}
