// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Framework.Allocation;
using osu.Game.Skinning;
using osu.Game.Skinning.Settings;

namespace osu.Game.Overlays.Settings
{
    public partial class SettingsButtonV2 : RoundedButton, IConditionalFilterable
    {
        public SettingsButtonV2()
        {
            RelativeSizeAxes = Axes.X;
            Padding = SettingsPanel.CONTENT_PADDING;
        }

        [Resolved(canBeNull: true)]
        private LegacySettingsStyle? stableStyle { get; set; }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Reprise: osu!stable's button row in its options panel (Torii's StableButton), in place of this one's look.
            if (stableStyle == null)
                return;

            bool dangerous = this is DangerousSettingsButtonV2;

            // One of several sharing a row (SettingsButtonRow): only stable's button, the row is drawn once around them all.
            var row = RelativeSizeAxes.HasFlag(Axes.X) && Width < 1
                ? LegacySettingsControls.BareButton(Text, dangerous, () => TriggerClick(), Enabled)
                : LegacySettingsControls.Button(Text, dangerous, () => TriggerClick(), Enabled).Row;

            Padding = new MarginPadding();
            Content.Alpha = 0;
            AddInternal(stableRow = row);
        }

        private Drawable? stableRow;

        protected override void Update()
        {
            base.Update();

            if (stableRow != null)
                Height = stableRow.DrawHeight;
        }

        // A stable row's own button takes the click; the row around it is not this button.
        protected override bool OnClick(osu.Framework.Input.Events.ClickEvent e) => stableRow == null && base.OnClick(e);

        public IEnumerable<string> Keywords { get; set; } = Array.Empty<string>();

        public BindableBool CanBeShown { get; } = new BindableBool(true);
        IBindable<bool> IConditionalFilterable.CanBeShown => CanBeShown;

        public override IEnumerable<LocalisableString> FilterTerms
        {
            get
            {
                if (TooltipText != default)
                    yield return TooltipText;

                foreach (string s in Keywords)
                    yield return s;

                foreach (LocalisableString s in base.FilterTerms)
                    yield return s;
            }
        }
    }
}
