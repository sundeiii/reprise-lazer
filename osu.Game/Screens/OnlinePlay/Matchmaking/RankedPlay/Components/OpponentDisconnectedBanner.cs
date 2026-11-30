// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Threading;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.Multiplayer;
using osu.Game.Online.Multiplayer.MatchTypes.RankedPlay;
using osuTK;

namespace osu.Game.Screens.OnlinePlay.Matchmaking.RankedPlay.Components
{
    /// <summary>
    /// Reprise: tells the player who stayed that their opponent's game dropped mid-match (a crash): the match waits for them to rejoin
    /// until the warmup's countdown runs out, and the round is played again. Gone once they're back or the match ends (leaving on purpose
    /// ends it at once, so it shows only after a moment).
    /// </summary>
    public partial class OpponentDisconnectedBanner : CompositeDrawable
    {
        private const double show_delay = 1500;

        [Resolved]
        private MultiplayerClient client { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        // Absent over gameplay (another screen), where it's shown for a user by ShowFor and hears nothing itself.
        [Resolved(canBeNull: true)]
        private RankedPlayMatchInfo? matchInfo { get; set; }

        [Resolved]
        private UserLookupCache users { get; set; } = null!;

        private readonly IBindable<RankedPlayStage> stage = new Bindable<RankedPlayStage>();

        private OsuSpriteText text = null!;
        private ScheduledDelegate? pendingShow;
        private int? absentUserId;

        public OpponentDisconnectedBanner()
        {
            AutoSizeAxes = Axes.Both;
            Alpha = 0;
            // Hidden, it still hears who leaves and joins (a drawable that isn't present doesn't run what it schedules).
            AlwaysPresent = true;
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            InternalChild = new Container
            {
                AutoSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 10,
                Children = new Drawable[]
                {
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colours.Gray1.Opacity(0.9f),
                    },
                    new Box
                    {
                        RelativeSizeAxes = Axes.Y,
                        Width = 5,
                        Colour = colours.Yellow,
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(12),
                        Padding = new MarginPadding { Vertical = 12, Left = 20, Right = 18 },
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Icon = FontAwesome.Solid.Unlink,
                                Size = new Vector2(22),
                                Colour = colours.Yellow,
                            },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Vertical,
                                Children = new Drawable[]
                                {
                                    text = new OsuSpriteText
                                    {
                                        Font = OsuFont.Style.Body.With(weight: FontWeight.Bold),
                                    },
                                    new OsuSpriteText
                                    {
                                        Text = "They can rejoin until the warmup ends, and the round will be played again.",
                                        Font = OsuFont.Style.Caption1,
                                        Colour = OsuColour.Gray(0.8f),
                                    },
                                }
                            },
                        }
                    },
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            client.UserJoined += onUserJoined;

            if (matchInfo == null)
                return;

            client.UserLeft += onUserLeft;

            stage.BindTo(matchInfo.Stage);
            stage.BindValueChanged(s =>
            {
                if (s.NewValue == RankedPlayStage.Ended)
                    hide();
            });
        }

        private void onUserLeft(MultiplayerRoomUser user) => Schedule(() =>
        {
            if (user.UserID == api.LocalUser.Value.OnlineID || !inMatch)
                return;

            pendingShow?.Cancel();
            pendingShow = Scheduler.AddDelayed(() =>
            {
                // Left on purpose (a forfeit, the match over), or already back.
                if (!inMatch || client.Room?.Users.Any(u => u.UserID == user.UserID) == true)
                    return;

                ShowFor(user.UserID);
            }, show_delay);
        });

        /// <summary>Shows that the user's game dropped (at once: over gameplay, which the server just called off).</summary>
        public void ShowFor(int userId)
        {
            absentUserId = userId;
            text.Text = "Your opponent lost connection.";
            this.FadeIn(300, Easing.OutQuint);

            // The server says only who it was (their id).
            users.GetUserAsync(userId).ContinueWith(t => Schedule(() =>
            {
                if (absentUserId == userId && t.IsCompletedSuccessfully && t.GetResultSafely() is { } found)
                    text.Text = $"{found.Username} lost connection.";
            }));
        }

        private void onUserJoined(MultiplayerRoomUser user) => Schedule(() =>
        {
            if (user.UserID == absentUserId || absentUserId == null)
                hide();
        });

        private bool inMatch => stage.Value is not (RankedPlayStage.WaitForJoin or RankedPlayStage.Ended);

        private void hide()
        {
            pendingShow?.Cancel();
            pendingShow = null;
            absentUserId = null;
            this.FadeOut(300, Easing.OutQuint);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (client.IsNotNull())
            {
                client.UserLeft -= onUserLeft;
                client.UserJoined -= onUserJoined;
            }
        }
    }
}
