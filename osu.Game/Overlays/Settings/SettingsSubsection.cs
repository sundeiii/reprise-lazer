// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osuTK;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Skinning;
using osu.Game.Skinning.Settings;
using osu.Framework.Graphics.Shapes;
using osuTK.Graphics;
using osu.Game.Overlays.Settings.Rendering.Stable;

namespace osu.Game.Overlays.Settings
{
    public abstract partial class SettingsSubsection : FillFlowContainer, IFilterable
    {
        public const float VERTICAL_PADDING = (header_height - header_font_size) * 0.5f;

        protected override Container<Drawable> Content => FlowContent;

        protected readonly FillFlowContainer FlowContent;

        protected abstract LocalisableString Header { get; }

        public virtual IEnumerable<LocalisableString> FilterTerms => new[] { Header };

        public bool MatchingFilter
        {
            set => this.FadeTo(value ? 1 : 0);
        }

        public bool FilteringActive { get; set; }

        protected SettingsSubsection()
        {
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Direction = FillDirection.Vertical;

            FlowContent = new FillFlowContainer
            {
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, SettingsSection.ITEM_SPACING_V2),
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
            };
        }

        private const int header_height = 43;
        private const int header_font_size = 20;

        [Resolved(canBeNull: true)]
        private LegacySettingsStyle? stableStyle { get; set; }

        [BackgroundDependencyLoader]
        private void load()
        {
            // Reprise: osu!stable's section header (Torii's StableSubsectionHeader: capitals at 12, the guide line's start), or the
            // subsection's own (an input device's, with its toggle; a ruleset's, empty).
            if (stableStyle != null)
            {
                bool hasOwnHeader = GetType().GetMethod(nameof(CreateHeader), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.DeclaringType != typeof(SettingsSubsection);

                AddRangeInternal(new[]
                {
                    hasOwnHeader ? CreateHeader() : new StableSubsectionHeader(Header),
                    new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Margin = new MarginPadding { Top = SettingsSection.ITEM_SPACING_V2 },
                        Child = FlowContent
                    },
                });
                return;
            }

            AddRangeInternal(new[]
            {
                CreateHeader(),
                // Separate container to ensure margin remains even if FlowContent is hidden.
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Margin = new MarginPadding { Top = SettingsSection.ITEM_SPACING_V2 },
                    Child = FlowContent
                },
            });
        }

        protected virtual Drawable CreateHeader()
        {
            return new OsuSpriteText
            {
                Text = Header,
                Font = OsuFont.GetFont(size: header_font_size),
                Margin = new MarginPadding { Vertical = VERTICAL_PADDING, Horizontal = 5 },
                Padding = SettingsPanel.CONTENT_PADDING,
            };
        }
    }
}
