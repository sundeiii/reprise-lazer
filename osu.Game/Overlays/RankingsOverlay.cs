// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osuTK;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Game.Overlays.Rankings;
using osu.Game.Users;
using osu.Game.Rulesets;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Rankings.Tables;

namespace osu.Game.Overlays
{
    public partial class RankingsOverlay : TabbableOnlineOverlay<RankingsOverlayHeader, RankingsScope>
    {
        protected Bindable<CountryCode> Country => Header.Country;

        private APIRequest lastRequest;

        [Resolved]
        private IAPIProvider api { get; set; }

        [Resolved]
        private IBindable<RulesetInfo> parentRuleset { get; set; }

        [Cached]
        private readonly Bindable<RulesetInfo> ruleset = new Bindable<RulesetInfo>();

        // Reprise: Relax and Autopilot (the toolbar's mode, or the account's default mode).
        [Resolved]
        private RulesetStore rulesets { get; set; }

        [Resolved]
        private Bindable<System.Collections.Generic.IReadOnlyList<osu.Game.Rulesets.Mods.Mod>> selectedMods { get; set; }

        private Bindable<osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant> variant => Header.Variant;

        public RankingsOverlay()
            : base(OverlayColourScheme.Green)
        {
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Header.Ruleset.BindTo(ruleset);

            Country.BindValueChanged(_ =>
            {
                page = 1;

                // if a country is requested, force performance scope.
                if (!Country.IsDefault)
                    Header.Current.Value = RankingsScope.Performance;

                Scheduler.AddOnce(triggerTabChanged);
            });

            // Reprise: another mode (the pills, or the toolbar's RX / AP).
            variant.BindValueChanged(_ =>
            {
                page = 1;

                if (Header.Current.Value is RankingsScope.Performance or RankingsScope.Score)
                    Scheduler.AddOnce(triggerTabChanged);
            });

            selectedMods.BindValueChanged(mods =>
            {
                if (variantOfMods(mods.OldValue) != variantOfMods(mods.NewValue))
                    variant.Value = variantOfMods(mods.NewValue);
            });

            ruleset.BindValueChanged(_ =>
            {
                page = 1;

                if (Header.Current.Value == RankingsScope.Playlists)
                    return;

                Scheduler.AddOnce(triggerTabChanged);
            });
        }

        private bool requiresRulesetUpdate = true;

        protected override void PopIn()
        {
            if (requiresRulesetUpdate)
            {
                ruleset.Value = parentRuleset.Value;
                variant.Value = initialVariant();
                requiresRulesetUpdate = false;
            }

            base.PopIn();
        }

        // Reprise: the rankings' page (50 a page), back to the first on another tab, ruleset or country.
        private int page = 1;

        private Drawable withPager(Drawable table, int shownPage, int pages) => new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 10),
            Children = new[]
            {
                table,
                new RankingsPager(shownPage, pages, goToPage)
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Margin = new MarginPadding { Bottom = 20 },
                },
            },
        };

        private void goToPage(int newPage)
        {
            page = newPage;
            Scheduler.AddOnce(triggerTabChanged);
        }

        protected override void OnTabChanged(RankingsScope tab)
        {
            page = 1;

            // country filtering is only valid for performance scope.
            if (Header.Current.Value != RankingsScope.Performance)
                Country.SetDefault();

            Scheduler.AddOnce(triggerTabChanged);
        }

        private void triggerTabChanged() => base.OnTabChanged(Header.Current.Value);

        /// <summary>
        /// Reprise: the mode the rankings open in: the toolbar's (Relax or Autopilot picked), else the account's default mode (Relax as
        /// the default: the Relax rankings, as on the website), else vanilla.
        /// </summary>
        private osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant initialVariant()
        {
            var fromMods = variantOfMods(selectedMods.Value);
            if (fromMods != osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant.Vanilla)
                return fromMods;

            if (api.LocalUser.Value is { } user && UserProfileOverlay.DefaultVariant(rulesets, user) is { } defaultVariant)
            {
                var (baseName, defaultMode) = osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Split(defaultVariant.ShortName);
                if (baseName == ruleset.Value?.ShortName)
                    return defaultMode;
            }

            return osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant.Vanilla;
        }

        private static osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant variantOfMods(System.Collections.Generic.IReadOnlyList<osu.Game.Rulesets.Mods.Mod> mods)
        {
            if (mods == null)
                return osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant.Vanilla;

            foreach (var mod in mods)
            {
                if (mod.Acronym == "RX")
                    return osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant.Relax;
                if (mod.Acronym == "AP")
                    return osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant.Autopilot;
            }

            return osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant.Vanilla;
        }

        // The ruleset the performance and score rankings ask for (osurx for Relax, ...).
        private RulesetInfo requestRuleset => RankingsVariantSelector.RulesetFor(rulesets, ruleset.Value, variant.Value);

        protected override RankingsOverlayHeader CreateHeader() => new RankingsOverlayHeader();

        public void ShowCountry(CountryCode requested)
        {
            if (requested == default)
                return;

            Show();

            Country.Value = requested;
        }

        protected override void CreateDisplayToLoad(RankingsScope tab)
        {
            lastRequest?.Cancel();

            if (Header.Current.Value == RankingsScope.Playlists)
            {
                LoadDisplay(new SpotlightsLayout
                {
                    Ruleset = { BindTarget = ruleset }
                });
                return;
            }

            var request = createScopedRequest();
            lastRequest = request;

            if (request == null)
            {
                LoadDisplay(Empty());
                return;
            }

            request.Success += () => Schedule(() => LoadDisplay(createTableFromResponse(request)));
            request.Failure += _ => Schedule(() => LoadDisplay(Empty()));

            api.Queue(request);
        }

        private APIRequest createScopedRequest()
        {
            switch (Header.Current.Value)
            {
                case RankingsScope.Performance:
                    return new GetUserRankingsRequest(requestRuleset, page: page, countryCode: Country.Value);

                case RankingsScope.Country:
                    return new GetCountryRankingsRequest(ruleset.Value);

                case RankingsScope.Score:
                    return new GetUserRankingsRequest(requestRuleset, UserRankingsType.Score, page);

                case RankingsScope.Kudosu:
                    return new GetKudosuRankingsRequest();
            }

            return null;
        }

        private Drawable createTableFromResponse(APIRequest request)
        {
            switch (request)
            {
                case GetUserRankingsRequest userRequest:
                    if (userRequest.Response == null)
                        return null;

                    int shownPage = userRequest.Response.Page ?? page;
                    int pages = Math.Max(1, (int)Math.Ceiling(userRequest.Response.Total / 50.0));

                    switch (userRequest.Type)
                    {
                        case UserRankingsType.Performance:
                            return withPager(new PerformanceTable(shownPage, userRequest.Response.Users), shownPage, pages);

                        case UserRankingsType.Score:
                            return withPager(new ScoresTable(shownPage, userRequest.Response.Users), shownPage, pages);
                    }

                    return null;

                case GetCountryRankingsRequest countryRequest:
                {
                    if (countryRequest.Response == null)
                        return null;

                    return new CountriesTable(1, countryRequest.Response.Countries);
                }

                case GetKudosuRankingsRequest kudosuRequest:
                    if (kudosuRequest.Response == null)
                        return null;

                    return new KudosuTable(1, kudosuRequest.Response.Users);
            }

            return null;
        }

        protected override void Dispose(bool isDisposing)
        {
            lastRequest?.Cancel();
            base.Dispose(isDisposing);
        }
    }
}
