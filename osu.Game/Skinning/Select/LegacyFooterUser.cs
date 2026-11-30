// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Game.Users;
using osu.Framework.Extensions;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Audio;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Users.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Skinning.Select
{
    public partial class LegacyFooterUser : CompositeDrawable
    {
        private Sprite background = null!;
        private OsuSpriteText usernameText = null!;
        private OsuTextFlowContainer infoText = null!;
        private OsuSpriteText rankText = null!;
        private Sprite rulesetIcon = null!;
        private Sprite levelBar = null!;
        private UpdateableAvatar avatar = null!;
        private SkinnableSound hoverSound = null!;

        [Resolved]
        private LocalUserStatisticsProvider? userStatisticsProvider { get; set; }

        /// <summary>
        /// Statistics to show instead of the logged-in player's for the current ruleset (a ranking screen's, for its score).
        /// </summary>
        public IBindable<Users.UserStatistics?>? Statistics { get; init; }

        /// <summary>
        /// The player to show when <see cref="Statistics"/> come without one.
        /// </summary>
        public APIUser? User { get; init; }

        /// <summary>
        /// The ruleset to show the icon of, instead of the current one.
        /// </summary>
        public RulesetInfo? Ruleset { get; init; }

        /// <summary>
        /// Reprise: stable's user list panel (its F9, <c>User.DrawAt</c> extended): in its status's colour with its border, "Play Count: N (LvN)"
        /// for the level, the rank lower, no level bar; where they are and what they're doing instead of the numbers while hovered, and for
        /// a few seconds when it changes.
        /// </summary>
        public bool Extended { get; init; }

        /// <summary>What the player's doing (the user list's colour and status line).</summary>
        public IBindable<UserPresence?>? Presence { get; init; }

        /// <summary>
        /// Reprise: when <see cref="Statistics"/> change to the player's new ones, show what changed as stable's panel does (User.UpdateStats):
        /// the ranked score's and accuracy's changes sliding off the numbers and fading, the rank's change rising off it.
        /// </summary>
        public bool ShowChanges { get; init; }

        private Sprite? border;
        private OsuTextFlowContainer? statusText;
        private Color4 statusColour = new Color4(10, 29, 75, 255);
        private string? shownStatus;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private OsuGame? game { get; set; }

        // Who's shown: clicking opens their profile, like stable's.
        private APIUser? shownUser;

        // Statistics don't always come with their user (not from every server): the logged-in user then.
        private APIUser userOf(Users.UserStatistics statistics) => statistics.User ?? User ?? api.LocalUser.Value;

        [BackgroundDependencyLoader]
        private void load()
        {
            AutoSizeAxes = Axes.Both;

            // reference: https://github.com/peppy/osu-stable-reference/blob/c34a74fb61c17c5667486a12548485d1f03baa2e/osu!/Online/Drawable/User.cs#L622
            // with minor adjustments to position/size specifications to better match visually (besides multiplying by 1.6)
            InternalChildren = new Drawable[]
            {
                usernameText = new OsuSpriteText
                {
                    Position = new Vector2(50.5f, -2f) * 1.6f,
                    Font = StableFont.Like(OsuFont.Default.With(size: 14 * 1.6f)),
                },
                infoText = new OsuTextFlowContainer(t => t.Font = StableFont.Like(OsuFont.Default.With(size: 10 * 1.6f)))
                {
                    Position = new Vector2(50f, 11.5f) * 1.6f,
                    // As wide as its text (stable's changes slide from its middle to just past it).
                    AutoSizeAxes = Axes.Both,
                },
                rulesetIcon = new Sprite
                {
                    Position = new Vector2(176, 0) * 1.6f,
                    Colour = Color4.White.Opacity(70),
                },
                rankText = new OsuSpriteText
                {
                    Position = new Vector2(200, 9) * 1.6f,
                    Font = StableFont.Like(OsuFont.Default.With(size: 36 * 1.6f * 0.9f)),
                    Origin = Anchor.TopRight,
                },
                levelBar = new Sprite
                {
                    Texture = skins.DefaultClassicSkin.GetTexture("levelbar"),
                    // fixing the texture rectangle allows us to crop the texture by the drawable width.
                    TextureRelativeSizeAxes = Axes.Y,
                    TextureRectangle = new RectangleF(0, 0, 200, 1),
                    OriginPosition = new Vector2(-120, -62),
                    Colour = new Color4(252, 184, 6, 255),
                    Alpha = 0.7f,
                },
                new Sprite
                {
                    Texture = skins.DefaultClassicSkin.GetTexture("levelbar-bg"),
                    OriginPosition = new Vector2(-120, -62),
                    Alpha = 0.4f,
                },
                background = new Sprite
                {
                    Texture = skins.DefaultClassicSkin.GetTexture("user-bg"),
                    // https://github.com/peppy/osu-stable-reference/blob/c34a74fb61c17c5667486a12548485d1f03baa2e/osu!/Online/Drawable/User.cs#L520-L521
                    Colour = new Color4(1, 1, 1, 255),
                    Blending = BlendingParameters.Additive,
                    Position = new Vector2(-4) * 1.6f,
                },
                avatar = new UpdateableAvatar(isInteractive: false, showUserPanelOnHover: false)
                {
                    Size = new Vector2(74),
                    Position = new Vector2(23.5f) * 1.6f,
                    Origin = Anchor.Centre,
                },
                hoverSound = new SkinnableSound(new SampleInfo("click-short")),
            };

            if (Extended)
            {
                // Stable's user-bg in the status's colour (alpha 200), user-border over it, no level bar.
                background.Blending = BlendingParameters.Inherit;
                background.Colour = statusColour.Opacity(200 / 255f);
                levelBar.Alpha = 0;
                InternalChildren.OfType<Sprite>().Where(sp => sp != background && sp != levelBar && sp != rulesetIcon).ForEach(sp => sp.Alpha = 0);

                AddInternal(border = new Sprite
                {
                    Texture = skins.DefaultClassicSkin.GetTexture("user-border"),
                    Position = background.Position,
                    Colour = darken(statusColour),
                });

                // Under the name and numbers, as stable draws them (on top, at 200 alpha, they greyed the text).
                ChangeInternalChildDepth(background, 2);
                ChangeInternalChildDepth(border, 1);

                rankText.Y = 16 * 1.6f;

                AddInternal(statusText = new OsuTextFlowContainer(t => t.Font = StableFont.Like(OsuFont.Default.With(size: 10 * 1.6f)))
                {
                    Position = infoText.Position,
                    Width = 150 * 1.6f,
                    AutoSizeAxes = Axes.Y,
                    // Its two lines one under the other, as the numbers' (a new line here is a paragraph, half a line apart).
                    ParagraphSpacing = 0,
                    Alpha = 0,
                });
            }
        }

        private static Color4 darken(Color4 c) => new Color4(c.R * 0.8f, c.G * 0.8f, c.B * 0.8f, 1);

        private static Color4 lighten(Color4 c) => new Color4(Math.Min(1, c.R + 40 / 255f), Math.Min(1, c.G + 40 / 255f), Math.Min(1, c.B + 40 / 255f), c.A);

        // Stable's colours for what a player's doing (User.UpdateStatus), with the word it writes.
        private static (Color4 Colour, string Status, string? Beatmap) stableStatus(UserPresence? presence)
        {
            switch (presence?.Activity)
            {
                case UserActivity.InMultiplayerGame game:
                    return (new Color4(221, 190, 0, 255), "Multiplaying", game.BeatmapDisplayTitle);

                case UserActivity.SpectatingMultiplayerGame game:
                    return (new Color4(60, 60, 160, 255), "Watching", game.BeatmapDisplayTitle);

                case UserActivity.InGame game:
                    return (new Color4(140, 160, 160, 255), "Playing", game.BeatmapDisplayTitle);

                case UserActivity.TestingBeatmap edit:
                    return (new Color4(160, 60, 160, 255), "Testing", edit.BeatmapDisplayTitle);

                case UserActivity.ModdingBeatmap edit:
                    return (new Color4(60, 160, 60, 255), "Modding", edit.BeatmapDisplayTitle);

                case UserActivity.EditingBeatmap edit:
                    return (new Color4(160, 60, 60, 255), "Editing", edit.BeatmapDisplayTitle);

                case UserActivity.WatchingReplay watching:
                    return (new Color4(60, 60, 160, 255), "Watching", watching.BeatmapDisplayTitle);

                case UserActivity.InLobby:
                case UserActivity.SearchingForLobby:
                case UserActivity.InDailyChallengeLobby:
                    return (new Color4(164, 108, 28, 255), "Multiplayer", null);
            }

            if (presence?.Status == UserStatus.DoNotDisturb)
                return (new Color4(10, 10, 10, 255), "Afk", null);

            return (new Color4(10, 29, 75, 255), "Idle", null);
        }

        private void updatePresence(bool showChange)
        {
            if (statusText == null)
                return;

            var (colour, status, beatmap) = stableStatus(Presence?.Value);
            statusColour = colour;

            // Stable's "{time} @ {location}\n{status} {beatmap}", the time theirs (their country's, see CountryTimeZones).
            var user = User;
            string location = user != null && user.CountryCode != CountryCode.Unknown ? user.CountryCode.GetDescription() : string.Empty;
            var time = user != null && location.Length > 0 ? CountryTimeZones.Now(user.CountryCode) : null;
            string doing = $"{status}{(string.IsNullOrEmpty(beatmap) ? string.Empty : $" {beatmap}")}";
            // (Only what they're doing changing counts, not the clock.)
            bool changed = shownStatus != doing;
            shownStatus = doing;
            statusText.Text = $"{(location.Length > 0 ? $"{(time != null ? time.Value.ToString(@"HH:mm ", CultureInfo.InvariantCulture) : string.Empty)}@ {location}" : string.Empty)}\n{doing}";

            background.FadeColour((IsHovered ? lighten(statusColour) : statusColour).Opacity(200 / 255f), 300);
            border?.FadeColour(IsHovered ? Color4.White : darken(statusColour), 300);

            // ShowStatusTemporarily: four seconds, then back to the numbers over one.
            if (showChange && changed && !IsHovered)
            {
                infoText.FadeOut(100).Then().Delay(3900).FadeIn(1000);
                statusText.FadeIn(100).Then().Delay(3900).FadeOut(1000);
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (Statistics != null)
            {
                Statistics.BindValueChanged(e =>
                {
                    if (ShowChanges && e.OldValue != null && e.NewValue != null)
                        showChanges(e.OldValue, e.NewValue);

                    updateDisplay();
                }, true);
                Presence?.BindValueChanged(_ => updatePresence(true));
                updatePresence(false);

                // Their clock keeps going.
                if (Extended)
                    Scheduler.AddDelayed(() => updatePresence(false), 10000, true);
                return;
            }

            if (userStatisticsProvider != null)
                userStatisticsProvider.StatisticsUpdated += onStatisticsUpdated;

            ruleset.BindValueChanged(_ => updateDisplay(), true);
            selectedMods?.BindValueChanged(_ => updateDisplay());
        }

        // Reprise: with Relax or Autopilot on, the rank and pp shown are that mode's.
        [Resolved(CanBeNull = true)]
        private IBindable<IReadOnlyList<Mod>>? selectedMods { get; set; }

        private RulesetInfo currentRuleset => Ruleset ?? ruleset.Value.ForMods(selectedMods?.Value ?? Array.Empty<Mod>());

        private void onStatisticsUpdated(UserStatisticsUpdate statistics)
        {
            if (currentRuleset.ShortName == statistics.Ruleset.ShortName)
                updateDisplay();
        }

        // Stable's (User.UpdateStats): the ranked score's change (yellow-green, "0,0") and the accuracy's (yellow-green or orange-red, a line
        // under) from the middle of the numbers to just past their right over a second, fading over six; the rank's change ("+82", white,
        // large) at the rank, rising 19 over a second and fading over four.
        private void showChanges(Users.UserStatistics before, Users.UserStatistics after)
        {
            // Stable draws these 55 of its units above the panel's own numbers (as all its screenshots show: the rank's change up by the
            // top bar, the others over the band's title).
            const float above = 55 * 1.6f;
            var numbers = new Vector2(infoText.X + infoText.DrawWidth / 2, infoText.Y - above);
            var pastNumbers = new Vector2(infoText.X + infoText.DrawWidth + 2 * 1.6f, infoText.Y - above);

            if (after.RankedScore != before.RankedScore)
            {
                long change = after.RankedScore - before.RankedScore;
                slideOff((change > 0 ? "+" : string.Empty) + change.ToString(@"0,0", CultureInfo.InvariantCulture), new Color4(154, 205, 50, 255), 0);
            }

            double accuracyChange = Math.Round(after.Accuracy - before.Accuracy, 2);

            if (after.Accuracy != before.Accuracy)
                // A line under the score's.
                slideOff((accuracyChange > 0 ? "+" : string.Empty) + accuracyChange.ToString(@"N2", CultureInfo.InvariantCulture) + "%",
                    accuracyChange > 0 ? new Color4(154, 205, 50, 255) : new Color4(255, 69, 0, 255), 10 * 1.6f);

            if (after.GlobalRank is int rankAfter && before.GlobalRank is int rankBefore && rankAfter != rankBefore)
            {
                int gained = rankBefore - rankAfter;

                var rank = new OsuSpriteText
                {
                    Text = (gained > 0 ? "+" : string.Empty) + gained.ToString(CultureInfo.InvariantCulture),
                    Font = StableFont.Like(OsuFont.Default.With(size: 30 * 1.6f)),
                    Origin = Anchor.TopRight,
                    Position = rankText.Position - new Vector2(0, above),
                    BypassAutoSizeAxes = Axes.Both,
                };

                AddInternal(rank);
                rank.MoveToOffset(new Vector2(0, -19 * 1.6f), 1000, Easing.Out);
                rank.FadeOut(4000).Expire();
            }

            void slideOff(string text, Color4 colour, float line)
            {
                var popup = new OsuSpriteText
                {
                    Font = StableFont.Like(OsuFont.Default.With(size: 10 * 1.6f)),
                    Shadow = true,
                    Position = numbers + new Vector2(0, line),
                    Colour = colour,
                    Text = text,
                    BypassAutoSizeAxes = Axes.Both,
                };

                AddInternal(popup);
                popup.MoveTo(pastNumbers + new Vector2(0, line), 1000, Easing.Out);
                popup.FadeOut(6000).Expire();
            }
        }

        private void updateDisplay()
        {
            var shownRuleset = currentRuleset;
            var statistics = Statistics != null ? Statistics.Value : userStatisticsProvider?.GetStatisticsFor(shownRuleset);

            if (statistics == null)
            {
                // Before they come (a given player still shows).
                usernameText.Text = User?.Username ?? string.Empty;
                avatar.User = shownUser = User;
                infoText.Text = string.Empty;
                rankText.Text = string.Empty;
                rulesetIcon.Hide();
            }
            else
            {
                usernameText.Text = userOf(statistics).Username;
                infoText.Clear();
                // As stable writes them (whatever the system's number format): "1,292pp", "94.24%".
                infoText.AddText(string.Create(CultureInfo.InvariantCulture, $"Performance:{statistics.PP ?? 0:N0}pp"));
                infoText.NewLine();
                infoText.AddText(string.Create(CultureInfo.InvariantCulture, $"Accuracy:{statistics.Accuracy:0.00}%"));
                infoText.NewLine();
                // The user list's: "Play Count: 173752 (Lv104)".
                infoText.AddText(Extended
                    ? string.Create(CultureInfo.InvariantCulture, $"Play Count: {statistics.PlayCount} (Lv{statistics.Level.Current})")
                    : $"Lv{statistics.Level.Current}");

                if (!statistics.GlobalRank.HasValue)
                    rankText.Hide();
                else
                {
                    int rank = statistics.GlobalRank.Value;

                    rankText.Text = $"#{rank}";

                    if (rank > 100000)
                        rankText.Colour = new Color4(255, 255, 255, 40);
                    else if (rank > 50000)
                        rankText.Colour = new Color4(255, 255, 255, 60);
                    else if (rank > 1000)
                        rankText.Colour = new Color4(255, 255, 255, 80);
                    else if (rank > 10)
                        rankText.Colour = new Color4(255, 255, 255, 100);
                    else if (rank > 1)
                        rankText.Colour = new Color4(244, 218, 73, 120);
                    else
                        rankText.Colour = new Color4(88, 171, 248, 120);
                }

                rulesetIcon.Alpha = 70 / 255f;
                rulesetIcon.Texture = skins.DefaultClassicSkin.GetTexture($"mode-{shownRuleset.ShortName}-small");

                if (statistics.Level.Progress == 0 || Extended)
                    levelBar.Hide();
                else
                {
                    levelBar.Width = 198 * statistics.Level.Progress / 100f;
                    levelBar.Show();
                }

                avatar.User = shownUser = userOf(statistics);
            }
        }

        protected override bool OnHover(HoverEvent e)
        {
            hoverSound.Play();

            if (Extended)
            {
                // Stable's: lighter, a white border, and where they are and what they're doing instead of the numbers.
                background.FadeColour(lighten(statusColour).Opacity(200 / 255f), 200);
                border?.FadeColour(Color4.White, 200);
                infoText.ClearTransforms();
                infoText.FadeOut(100);
                statusText?.ClearTransforms();
                statusText?.FadeIn(100);
                return true;
            }

            background.FadeColour(new Color4(41, 41, 41, 255), 200);
            return true;
        }

        protected override bool OnClick(ClickEvent e)
        {
            var user = shownUser ?? api.LocalUser.Value;

            if (user.OnlineID <= 1)
                return false;

            game?.ShowUser(user);
            return true;
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            if (Extended)
            {
                background.FadeColour(statusColour.Opacity(200 / 255f), 200);
                border?.FadeColour(darken(statusColour), 200);
                infoText.FadeIn(100);
                statusText?.FadeOut(100);
                base.OnHoverLost(e);
                return;
            }

            background.FadeColour(new Color4(1, 1, 1, 255), 200);
            base.OnHoverLost(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (userStatisticsProvider.IsNotNull())
                userStatisticsProvider!.StatisticsUpdated -= onStatisticsUpdated;

            base.Dispose(isDisposing);
        }
    }
}
