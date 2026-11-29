// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Overlays.Profile.Header.Components;
using osu.Game.Rulesets;
using osuTK;
using Variant = osu.Game.Overlays.Profile.Header.Components.ProfileVariantSelector.Variant;

namespace osu.Game.Overlays.Rankings
{
    /// <summary>
    /// Reprise: Vanilla, Relax and Autopilot pills for the rankings (as the profile's): the shown ruleset's own modes (Relax for osu!, taiko
    /// and catch, Autopilot for osu! only; none for mania), the one shown lit.
    /// </summary>
    public partial class RankingsVariantSelector : CompositeDrawable
    {
        public readonly Bindable<Variant> Current = new Bindable<Variant>();

        /// <summary>The shown (base) ruleset.</summary>
        public readonly Bindable<RulesetInfo> Ruleset = new Bindable<RulesetInfo>();

        [Resolved]
        private RulesetStore rulesets { get; set; } = null!;

        private ProfileVariantSelector.Pill vanilla = null!;
        private ProfileVariantSelector.Pill relax = null!;
        private ProfileVariantSelector.Pill autopilot = null!;

        public RankingsVariantSelector()
        {
            AutoSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4, 0),
                Children = new Drawable[]
                {
                    vanilla = new ProfileVariantSelector.Pill("Vanilla") { Action = () => Current.Value = Variant.Vanilla },
                    relax = new ProfileVariantSelector.Pill("Relax") { Action = () => Current.Value = Variant.Relax },
                    autopilot = new ProfileVariantSelector.Pill("Autopilot") { Action = () => Current.Value = Variant.Autopilot },
                }
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Current.BindValueChanged(_ => updateState());
            Ruleset.BindValueChanged(_ => updateState(), true);
        }

        /// <summary>The ruleset the rankings ask for: the shown one in the chosen mode (or as it is, where it has no such mode).</summary>
        public static RulesetInfo? RulesetFor(RulesetStore rulesets, RulesetInfo? baseRuleset, Variant variant)
            => baseRuleset == null ? null : ProfileVariantSelector.RulesetFor(rulesets, baseRuleset.ShortName, variant) ?? baseRuleset;

        private void updateState()
        {
            string? baseName = Ruleset.Value?.ShortName;
            bool hasRelax = baseName != null && ProfileVariantSelector.RulesetFor(rulesets, baseName, Variant.Relax) != null;
            bool hasAutopilot = baseName != null && ProfileVariantSelector.RulesetFor(rulesets, baseName, Variant.Autopilot) != null;

            // Mania has neither: no pills at all.
            this.FadeTo(hasRelax || hasAutopilot ? 1 : 0, 200, Easing.OutQuint);
            relax.Alpha = hasRelax ? 1 : 0;
            autopilot.Alpha = hasAutopilot ? 1 : 0;

            var shown = Current.Value switch
            {
                Variant.Relax when hasRelax => Variant.Relax,
                Variant.Autopilot when hasAutopilot => Variant.Autopilot,
                _ => Variant.Vanilla,
            };

            vanilla.Active = shown == Variant.Vanilla;
            relax.Active = shown == Variant.Relax;
            autopilot.Active = shown == Variant.Autopilot;
        }
    }
}
