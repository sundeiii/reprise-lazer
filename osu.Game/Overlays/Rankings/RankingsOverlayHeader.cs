// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics;
using osu.Game.Localisation;
using osu.Game.Resources.Localisation.Web;
using osu.Game.Rulesets;
using osu.Game.Users;

namespace osu.Game.Overlays.Rankings
{
    public partial class RankingsOverlayHeader : TabControlOverlayHeader<RankingsScope>
    {
        public Bindable<RulesetInfo> Ruleset => rulesetSelector.Current;

        /// <summary>Reprise: Vanilla, Relax or Autopilot (the performance and score rankings).</summary>
        public Bindable<osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant> Variant => variantSelector.Current;

        private RankingsVariantSelector variantSelector = null!;

        public Bindable<CountryCode> Country => countryFilter.Current;

        private OverlayRulesetSelector rulesetSelector = null!;
        private CountryFilter countryFilter = null!;

        protected override OverlayTitle CreateTitle() => new RankingsTitle();

        // Reprise: Vanilla, Relax and Autopilot pills before the ruleset icons, as the profile has them.
        protected override Drawable CreateTabControlContent() => new FillFlowContainer
        {
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new osuTK.Vector2(16, 0),
            Children = new Drawable[]
            {
                variantSelector = new RankingsVariantSelector
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                },
                rulesetSelector = new OverlayRulesetSelector
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                },
            }
        };

        protected override Drawable CreateContent() => countryFilter = new CountryFilter();

        protected override Drawable CreateBackground() => new OverlayHeaderBackground("Headers/rankings");

        private partial class RankingsTitle : OverlayTitle
        {
            public RankingsTitle()
            {
                Title = PageTitleStrings.MainRankingControllerDefault;
                Description = NamedOverlayComponentStrings.RankingsDescription;
                Icon = OsuIcon.Ranking;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            variantSelector.Ruleset.BindTo(rulesetSelector.Current);

            Current.BindValueChanged(scope =>
            {
                rulesetSelector.FadeTo(showRulesetSelector(scope.NewValue) ? 1 : 0, 200, Easing.OutQuint);
                // Relax and Autopilot have performance and score rankings only.
                variantSelector.FadeTo(scope.NewValue is RankingsScope.Performance or RankingsScope.Score ? 1 : 0, 200, Easing.OutQuint);
            }, true);

            bool showRulesetSelector(RankingsScope scope)
            {
                switch (scope)
                {
                    case RankingsScope.Performance:
                    case RankingsScope.Score:
                    case RankingsScope.Country:
                    case RankingsScope.Playlists:
                        return true;

                    default:
                        return false;
                }
            }
        }
    }
}
