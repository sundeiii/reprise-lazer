// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online;
using osu.Game.Configuration;
using osu.Game.Localisation.SkinComponents;
using osu.Game.Overlays;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Screens.Ranking.Modern
{
    /// <summary>
    /// Reprise: what a play did to the player's global rank and total pp, next to the player on the results screen: each counting from
    /// before to after, with how much it went up (or down). Shows once the server's update for the play is in (<see cref="Show(ScoreBasedUserStatisticsUpdate)"/>),
    /// a moment into the reveal. A piece of the results screen's skin layout (<see cref="GlobalSkinnableContainers.ModernResults"/>), so it can be moved.
    /// </summary>
    public partial class RankChangePanel : CompositeDrawable, ISerialisableDrawable, IAnimatableSkinnable
    {
        public const float WIDTH = 360;
        // A little shorter than the player panel beside it, clear of the personal best badge below.
        private const float height = 52;
        private const double count_duration = 1500;

        // How long into the reveal it comes in (once the wedges are in), if the server's update is in by then.
        private const double reveal_delay = 800;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        // The play's update, from our results screen (none elsewhere, or for a score looked at later).
        [Resolved(canBeNull: true)]
        private ModernResultsDetails? details { get; set; }

        // Shown, with nothing in it, while the skin editor is open: else it can't be seen to be moved.
        [Resolved(canBeNull: true)]
        private SkinEditorOverlay? skinEditor { get; set; }

        private IBindable<ScoreBasedUserStatisticsUpdate?>? statisticsUpdate;
        private IBindable<Visibility>? skinEditorState;

        // Whether the reveal has got far enough for it (no reveal: at once).
        private bool ready = true;
        private bool animationStarted;

        private Container content = null!;
        private OsuSpriteText rankText = null!;
        private OsuSpriteText rankChangeText = null!;
        private OsuSpriteText ppText = null!;
        private OsuSpriteText ppChangeText = null!;

        private double shownRank;
        private double shownPP;

        /// <summary>The global rank as it counts (rounded to show).</summary>
        public double ShownRank
        {
            get => shownRank;
            set
            {
                shownRank = value;
                rankText.Text = $"#{((long)Math.Round(value)).ToLocalisableString(@"N0")}";
            }
        }

        /// <summary>The total pp as it counts (rounded to show).</summary>
        public double ShownPP
        {
            get => shownPP;
            set
            {
                shownPP = value;
                ppText.Text = $"{Math.Round(value).ToLocalisableString(@"N0")}pp";
            }
        }

        /// <summary>Whether a change is shown (the server's update had one).</summary>
        public bool HasChange { get; private set; }

        public RankChangePanel()
        {
            // (In the constructor, so the skin's size for it isn't overridden.)
            Width = WIDTH;
            Height = height;

            // Hidden until the server's update, but still updated: its timer for the reveal runs while it's unseen.
            AlwaysPresent = true;
        }

        [BackgroundDependencyLoader]
        private void load(OverlayColourProvider colourProvider)
        {
            Alpha = 0;

            InternalChild = content = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Shear = OsuGame.SHEAR,
                CornerRadius = ShearedButton.CORNER_RADIUS,
                EdgeEffect = ArgonBeatmapInfoPanel.CreateShadowEdgeEffect(),
                Masking = true,
                Children =
                [
                    new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colourProvider.Background4,
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Shear = -OsuGame.SHEAR,
                        Padding = new MarginPadding { Horizontal = 20 },
                        ColumnDimensions = [new Dimension(), new Dimension()],
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                createStat(StableStrings.GlobalRank, out rankText, out rankChangeText, colourProvider),
                                createStat(StableStrings.Performance, out ppText, out ppChangeText, colourProvider),
                            }
                        },
                    },
                ],
            };
        }

        private static Drawable createStat(LocalisableString label, out OsuSpriteText value, out OsuSpriteText change, OverlayColourProvider colourProvider) =>
            new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Direction = FillDirection.Vertical,
                Children =
                [
                    new OsuSpriteText
                    {
                        Text = label,
                        Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                        Colour = colourProvider.Content2,
                    },
                    new FillFlowContainer
                    {
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(6, 0),
                        Children =
                        [
                            value = new OsuSpriteText
                            {
                                Font = OsuFont.Style.Heading2.With(size: 22),
                            },
                            change = new OsuSpriteText
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                Margin = new MarginPadding { Bottom = 2 },
                                Font = OsuFont.Style.Body.With(size: 15, weight: FontWeight.Bold),
                            },
                        ],
                    },
                ],
            };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            statisticsUpdate = details?.StatisticsUpdate?.GetBoundCopy();
            statisticsUpdate?.BindValueChanged(_ => showIfReady(), true);

            skinEditorState = skinEditor?.State.GetBoundCopy();
            skinEditorState?.BindValueChanged(_ => updateEditorPreview(), true);
        }

        private void showIfReady()
        {
            if (ready && statisticsUpdate?.Value is ScoreBasedUserStatisticsUpdate update)
                Show(update);
        }

        private bool showingPreview;

        private void updateEditorPreview()
        {
            bool preview = skinEditorState?.Value == Visibility.Visible && !HasChange;

            if (preview == showingPreview)
                return;

            showingPreview = preview;

            if (preview)
            {
                rankText.Text = "#-";
                ppText.Text = "-pp";
                rankChangeText.Alpha = ppChangeText.Alpha = 0;
                this.FadeTo(0.5f, 200);
            }
            else if (!HasChange)
                this.FadeOut(200);
        }

        #region ISerialisableDrawable

        public bool UsesFixedAnchor { get; set; }

        #endregion

        #region IAnimatableSkinnable

        [SettingSource(typeof(SkinnableComponentStrings), nameof(SkinnableComponentStrings.ScreenAnimationGroup), nameof(SkinnableComponentStrings.ScreenAnimationGroupDescription))]
        public BindableInt GroupNumber { get; } = new BindableInt(1)
        {
            MinValue = 0,
            MaxValue = 10,
        };

        int IAnimatableSkinnable.GroupNumber => GroupNumber.Value;

        public double StartAnimating(double startTime)
        {
            animationStarted = true;
            ready = false;

            Scheduler.AddDelayed(() =>
            {
                ready = true;
                showIfReady();
            }, Math.Max(0, startTime + reveal_delay - Time.Current));

            return startTime;
        }

        public void FinishAnimating()
        {
            if (!animationStarted || ready)
                return;

            ready = true;
            showIfReady();
            FinishTransforms(true);
        }

        #endregion

        /// <summary>
        /// Shows what the play did (counting from before to after), if it changed the rank or pp; otherwise stays hidden.
        /// </summary>
        public void Show(ScoreBasedUserStatisticsUpdate update)
        {
            ClearTransforms(false, nameof(ShownRank));
            ClearTransforms(false, nameof(ShownPP));

            int? rankBefore = update.Before.GlobalRank, rankAfter = update.After.GlobalRank;
            double ppBefore = (double)(update.Before.PP ?? 0), ppAfter = (double)(update.After.PP ?? 0);

            HasChange = rankAfter != null && (rankAfter != rankBefore || Math.Round(ppAfter) != Math.Round(ppBefore));

            showingPreview = false;

            if (!HasChange)
            {
                this.FadeOut(200);
                updateEditorPreview();
                return;
            }

            // Up the rankings is a smaller number. Without a rank before (the first ranked play), it counts from the after.
            int rankGain = rankBefore != null ? rankBefore.Value - rankAfter!.Value : 0;
            setChange(rankChangeText, rankGain, $"{(rankGain > 0 ? "▲" : "▼")}{Math.Abs(rankGain).ToLocalisableString(@"N0")}");

            double ppGain = Math.Round(ppAfter) - Math.Round(ppBefore);
            setChange(ppChangeText, ppGain, $"{(ppGain > 0 ? "+" : "−")}{Math.Abs(ppGain).ToLocalisableString(@"N0")}");

            ShownRank = rankBefore ?? rankAfter!.Value;
            ShownPP = ppBefore;

            this.FadeIn(300, Easing.OutQuint);
            content.MoveToX(-20).MoveToX(0, 500, Easing.OutQuint);

            this.TransformTo(nameof(ShownRank), (double)rankAfter!.Value, count_duration, Easing.OutQuint);
            this.TransformTo(nameof(ShownPP), ppAfter, count_duration, Easing.OutQuint);

            rankChangeText.FadeOut().Delay(count_duration * 0.6).FadeIn(300);
            ppChangeText.FadeOut().Delay(count_duration * 0.6).FadeIn(300);
        }

        private void setChange(OsuSpriteText text, double gain, string formatted)
        {
            text.Alpha = gain == 0 ? 0 : 1;
            text.Text = gain == 0 ? string.Empty : formatted;
            text.Colour = gain > 0 ? colours.Lime1 : colours.Red1;
        }
    }
}
