// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.ObjectExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Overlays
{
    /// <summary>
    /// Reprise: the console, as CS's: down from the top (shift+`), what's printed above, a line to type commands into.
    /// Up and down go through what was typed, Tab finishes a name.
    /// </summary>
    public partial class ConsoleOverlay : OsuFocusedOverlayContainer
    {
        private const int max_lines = 300;

        [Resolved]
        private ConfigConsole console { get; set; } = null!;

        private FillFlowContainer<TruncatingSpriteText> lines = null!;
        private OsuScrollContainer scroll = null!;
        private ConsoleTextBox input = null!;

        private readonly List<string> history = new List<string>();
        private int historyIndex;

        protected override bool DimMainContent => false;

        public ConsoleOverlay()
        {
            RelativeSizeAxes = Axes.Both;
            Height = 0.45f;
            RelativePositionAxes = Axes.Y;
            Y = -1;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black,
                    Alpha = 0.88f,
                },
                new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Height = 2,
                    Colour = new Color4(255, 102, 170, 255),
                },
                new GridContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 12, Top = 8, Bottom = 10 },
                    RowDimensions = new[] { new Dimension(), new Dimension(GridSizeMode.AutoSize) },
                    Content = new[]
                    {
                        new Drawable[]
                        {
                            scroll = new OsuScrollContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                Child = lines = new FillFlowContainer<TruncatingSpriteText>
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Padding = new MarginPadding { Bottom = 6 },
                                },
                            },
                        },
                        new Drawable[]
                        {
                            input = new ConsoleTextBox
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 34,
                                PlaceholderText = @"help, find <text>, dim_level 1, bind osu left_button z, exec relax, share ...",
                                HoldFocus = true,
                                Navigate = navigate,
                                Complete = complete,
                            },
                        },
                    },
                },
            };

            input.OnCommit += (_, _) => submit();
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (console.Log.Count == 0)
                console.Print(@"Reprise Lazer console. ""help"" for what there is; Tab finishes a name.", ConsoleLineType.Hint);

            foreach (var line in console.Log.TakeLast(max_lines))
                add(line);

            console.Printed += printed;
            console.Cleared += cleared;
        }

        private void printed(ConsoleLine line) => Schedule(() =>
        {
            add(line);
            scroll.ScrollToEnd();
        });

        private void cleared() => Schedule(() => lines.Clear());

        private void add(ConsoleLine line)
        {
            lines.Add(new TruncatingSpriteText
            {
                Text = line.Text,
                Font = OsuFont.GetFont(size: 15, weight: line.Type == ConsoleLineType.Input ? FontWeight.SemiBold : FontWeight.Regular),
                Colour = colourFor(line.Type),
                RelativeSizeAxes = Axes.X,
            });

            if (lines.Count > max_lines)
                lines.Remove(lines[0], true);
        }

        private static Color4 colourFor(ConsoleLineType type)
        {
            switch (type)
            {
                case ConsoleLineType.Input:
                    return new Color4(170, 170, 170, 255);

                case ConsoleLineType.Hint:
                    return new Color4(140, 160, 190, 255);

                case ConsoleLineType.Success:
                    return new Color4(140, 230, 140, 255);

                case ConsoleLineType.Error:
                    return new Color4(255, 110, 110, 255);

                default:
                    return Color4.White;
            }
        }

        private void submit()
        {
            string text = input.Text.Trim();
            input.Text = string.Empty;

            if (text.Length == 0)
                return;

            if (history.Count == 0 || history[^1] != text)
                history.Add(text);

            historyIndex = history.Count;

            console.Execute(text);
        }

        private void navigate(int direction)
        {
            if (history.Count == 0)
                return;

            historyIndex = System.Math.Clamp(historyIndex + direction, 0, history.Count);
            input.Text = historyIndex < history.Count ? history[historyIndex] : string.Empty;
        }

        private void complete()
        {
            string text = input.Text;
            var options = console.Complete(text).ToList();

            if (options.Count == 0)
                return;

            int wordStart = text.EndsWith(' ') ? text.Length : text.LastIndexOf(' ') + 1;
            string word = text[wordStart..];

            if (options.Count == 1)
            {
                input.Text = text[..wordStart] + options[0] + @" ";
                return;
            }

            // Several: as far as they all agree, and the choices shown.
            string common = options.Aggregate((a, b) => new string(a.Zip(b).TakeWhile(p => char.ToLowerInvariant(p.First) == char.ToLowerInvariant(p.Second)).Select(p => p.First).ToArray()));

            if (common.Length > word.Length)
            {
                input.Text = text[..wordStart] + common;
            }

            console.Print(string.Join(@"  ", options.Take(40)) + (options.Count > 40 ? $@"  ... ({options.Count})" : string.Empty), ConsoleLineType.Hint);
        }

        protected override void PopIn()
        {

            this.MoveToY(0, 250, Easing.OutQuint).FadeIn(150);
            scroll.ScrollToEnd(false);
            Schedule(() => GetContainingFocusManager()?.ChangeFocus(input));
        }

        protected override void PopOut()
        {

            this.MoveToY(-1, 250, Easing.OutQuint).FadeOut(250);
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);

            if (console.IsNotNull())
            {
                console.Printed -= printed;
                console.Cleared -= cleared;
            }
        }

        private partial class ConsoleTextBox : FocusedTextBox
        {
            public System.Action<int>? Navigate;
            public System.Action? Complete;

            // Leaving the text on Escape (it closes the console).
            protected override bool ClearTextOnBackKey => false;

            protected override bool OnKeyDown(KeyDownEvent e)
            {
                switch (e.Key)
                {
                    case Key.Up:
                        Navigate?.Invoke(-1);
                        return true;

                    case Key.Down:
                        Navigate?.Invoke(1);
                        return true;

                    case Key.Tab:
                        Complete?.Invoke();
                        return true;
                }

                return base.OnKeyDown(e);
            }
        }
    }
}
