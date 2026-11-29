// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osuTK;

namespace osu.Game.Overlays.Rankings
{
    /// <summary>
    /// Reprise: the rankings' pages (first, previous, next, last), so the whole ranking can be browsed (the Bancho rankings are osu!'s
    /// top 10,000 with ours in it, and more).
    /// </summary>
    public partial class RankingsPager : FillFlowContainer
    {
        public RankingsPager(int page, int pages, Action<int> goTo)
        {
            AutoSizeAxes = Axes.Both;
            Direction = FillDirection.Horizontal;
            Spacing = new Vector2(10, 0);

            Children = new Drawable[]
            {
                button(@"«", 1, page > 1, goTo),
                button(@"‹ Previous", page - 1, page > 1, goTo),
                new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = $@"Page {page.ToLocalisableString(@"N0")} of {pages.ToLocalisableString(@"N0")}",
                    Font = OsuFont.GetFont(size: 14, weight: FontWeight.SemiBold),
                    Margin = new MarginPadding { Horizontal = 10 },
                },
                button(@"Next ›", page + 1, page < pages, goTo),
                button(@"»", pages, page < pages, goTo),
            };
        }

        private static RoundedButton button(string text, int target, bool enabled, Action<int> goTo)
        {
            var button = new RoundedButton
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Width = text.Length > 2 ? 110 : 40,
                Height = 30,
                Text = text,
                Action = () => goTo(target),
            };
            button.Enabled.Value = enabled;
            return button;
        }
    }
}
