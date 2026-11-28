// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osuTK.Graphics;
using osu.Game.Skinning;
using osu.Game.Skinning.Settings;

namespace osu.Game.Overlays.Settings
{
    public sealed partial class SettingsNote : CompositeDrawable
    {
        public readonly Bindable<Data?> Current = new Bindable<Data?>();

        private Box background = null!;
        private OsuTextFlowContainer text = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved]
        private OverlayColourProvider colourProvider { get; set; } = null!;

        [Resolved(canBeNull: true)]
        private LegacySettingsStyle? stableStyle { get; set; }

        [BackgroundDependencyLoader]
        private void load()
        {
            AutoSizeDuration = 300;
            AutoSizeEasing = Easing.OutQuint;

            InternalChild = new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Padding = new MarginPadding { Top = SettingsSection.ITEM_SPACING_V2 },
                Child = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    CornerRadius = 5,
                    CornerExponent = 2.5f,
                    Masking = true,
                    Children = new Drawable[]
                    {
                        background = new Box
                        {
                            Colour = Color4.Black,
                            RelativeSizeAxes = Axes.Both,
                        },
                        text = new OsuTextFlowContainer(s => s.Font = stableStyle != null ? StableFont.Get(12) : OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold))
                        {
                            Padding = new MarginPadding(8),
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                        },
                    }
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Current.BindValueChanged(_ => updateDisplay(), true);
            FinishTransforms(true);
        }

        private void updateDisplay()
        {
            // Explicitly use ClearTransforms to clear any existing auto-size transform before modifying size / flag.
            // TODO: This is dodgy as hell and needs to go.
            ClearTransforms(false, @"baseSize");
            ClearTransforms(false, nameof(Height));

            if (Current.Value == null)
            {
                AutoSizeAxes = Axes.None;
                this.ResizeHeightTo(0, 300, Easing.OutQuint);
                this.FadeOut(250, Easing.OutQuint);
                return;
            }

            AutoSizeAxes = Axes.Y;
            this.FadeIn(250, Easing.OutQuint);

            switch (Current.Value.Type)
            {
                case Type.Informational:
                    background.Colour = colourProvider.Dark2;
                    text.Colour = colourProvider.Content2;
                    break;

                case Type.Warning:
                    background.Colour = colours.Orange1;
                    text.Colour = colourProvider.Background5;
                    break;

                case Type.Critical:
                    background.Colour = colours.Red1;
                    text.Colour = colourProvider.Background5;
                    break;
            }

            // Reprise: in osu!stable's panel, plain text at 12 (stable had no notes): grey, yellow for a warning, red when critical.
            if (stableStyle != null)
            {
                background.Alpha = 0;
                text.Padding = new MarginPadding();
                text.Colour = Current.Value.Type switch
                {
                    Type.Warning => new Color4(255, 204, 34, 255),
                    Type.Critical => new Color4(255, 80, 80, 255),
                    _ => new Color4(180, 180, 180, 255),
                };
            }

            text.Text = Current.Value.Text;
        }

        public record Data(LocalisableString Text, Type Type);

        public enum Type
        {
            Informational,
            Warning,
            Critical,
        }
    }
}
