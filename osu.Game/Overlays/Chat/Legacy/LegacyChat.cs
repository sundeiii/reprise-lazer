// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Audio;
using osu.Game.Database;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Online.Metadata;
using osu.Game.Skinning;
using osu.Game.Skinning.Select;
using osuTK;
using osuTK.Graphics;
using M = osu.Game.Overlays.Settings.Rendering.Stable.StableOptionsMetrics;

namespace osu.Game.Overlays.Chat.Legacy
{
    /// <summary>
    /// Reprise: osu!stable's chat (its ChatEngine), in place of the game's chat overlay (<see cref="Configuration.OsuSetting.StableChat"/>):
    /// 160 high along the bottom, the channels as blue tabs along its top, the messages ("12:34 name:" in the sender's colour, the
    /// text after), the line being typed at the bottom, and its buttons on the right. With its online users (stable's F9) the screen
    /// above it lists the players online as stable's user panels. In a layout 768 high (stable's 480 units times 1.6).
    /// </summary>
    public partial class LegacyChat : CompositeDrawable
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        /// <summary>Stable's CHATAREA_HEIGHT.</summary>
        private const float chat_height = 160;

        private const float chat_top = 480 - chat_height;
        private const float font_size = 12;
        private const int message_limit = 500;

        /// <summary>Stable's channel tab colour (51, 71, 157), the alerting one 1.8 times it.</summary>
        private static readonly Color4 tab_colour = new Color4(51, 71, 157, 255);

        private static readonly Color4 tab_colour_alert = new Color4(92, 128, 255, 255);

        [Resolved]
        private ChannelManager channelManager { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private MetadataClient? metadataClient { get; set; }

        [Resolved]
        private UserLookupCache? userLookupCache { get; set; }

        [Resolved]
        private TextureStore textures { get; set; } = null!;

        private readonly Container layout;
        private Container chat = null!;
        private Container tabs = null!;
        private OsuScrollContainer messageScroll = null!;
        private FillFlowContainer<ChatLine> messages = null!;
        private LegacyChatTextBox textBox = null!;
        private Container users = null!;
        private OsuSpriteText usersStatus = null!;
        private OsuTextBox userSearch = null!;
        private Container<LegacyFooterUser> userPanels = null!;

        private readonly IBindableList<Channel> joinedChannels = new BindableList<Channel>();
        private readonly Bindable<Channel?> currentChannel = new Bindable<Channel?>();
        private readonly HashSet<Channel> alerting = new HashSet<Channel>();
        private Channel? shownChannel;

        private IDisposable? presenceWatch;
        private readonly IBindableDictionary<int, Users.UserPresence> presences = new BindableDictionary<int, Users.UserPresence>();
        private readonly Dictionary<int, APIUser> onlineUsers = new Dictionary<int, APIUser>();

        /// <summary>Whether the online users are shown above the chat (stable's F9).</summary>
        public bool ShowingUsers { get; private set; }

        /// <summary>Asks for the chat to close (its "hide" button).</summary>
        public Action? RequestHide { get; init; }

        public LegacyChat()
        {
            RelativeSizeAxes = Axes.Both;
            InternalChild = layout = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Height = layout_height,
            };
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            layout.AddRange(new Drawable[]
            {
                users = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = chat_top * u,
                    Alpha = 0,
                    Children = new Drawable[]
                    {
                        new InputBlockingBox
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(0, 0, 0, 210),
                        },
                        text("osu!Bancho", 30, new Vector2(0, 0)),
                        usersStatus = text(string.Empty, 16, new Vector2(4, 26)),
                        text("Search:", 12, new Vector2(220, 25), bold: true).With(t => t.Origin = Anchor.TopRight),
                        userSearch = new LegacyChatTextBox
                        {
                            Position = new Vector2(225, 25) * u,
                            Size = new Vector2(100, 14) * u,
                        },
                        new OsuScrollContainer
                        {
                            Position = new Vector2(10, 60) * u,
                            RelativeSizeAxes = Axes.X,
                            Height = 259 * u,
                            Padding = new MarginPadding { Right = 15 * u },
                            Child = userPanels = new Container<LegacyFooterUser>
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                            },
                        },
                    },
                },
                chat = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Y = chat_top * u,
                    Height = chat_height * u,
                    Alpha = 0,
                    Children = new Drawable[]
                    {
                        new InputBlockingBox
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(0, 0, 0, 210),
                        },
                        // The strip behind the tabs.
                        new Box
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 22,
                            Colour = new Color4(200, 200, 200, 50),
                        },
                        tabs = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        messageScroll = new OsuScrollContainer
                        {
                            Position = new Vector2(2, 14) * u,
                            RelativeSizeAxes = Axes.X,
                            Height = (chat_height - 29) * u,
                            Padding = new MarginPadding { Right = 4 * u },
                            Child = messages = new FillFlowContainer<ChatLine>
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                            },
                        },
                        textBox = new LegacyChatTextBox
                        {
                            Position = new Vector2(1, 465 - chat_top - 1) * u,
                            RelativeSizeAxes = Axes.X,
                            Width = 0.8f,
                            Height = 16 * u,
                            ReleaseFocusOnCommit = false,
                            HoldFocus = true,
                        },
                        button("overlay-show", 30, "Hide the chat (F8)", () => RequestHide?.Invoke()),
                        button("overlay-online", 90, "Show online users (Ctrl+F9)", () => SetShowingUsers(!ShowingUsers)),
                    },
                },
            });

            textBox.OnCommit += (_, _) => send();
            userSearch.Current.BindValueChanged(_ => layoutUsers());
        }

        private static OsuSpriteText text(LocalisableString content, float size, Vector2 position, bool bold = false) => new OsuSpriteText
        {
            Text = content,
            Font = M.Font(M.Text(size), bold ? FontWeight.Bold : FontWeight.Regular),
            Position = position * u,
            Shadow = true,
        };

        // Stable's buttons along the bottom right, their centres this far from the right and 474 down; pink when hovered.
        private Drawable button(string texture, float fromRight, LocalisableString tooltip, Action action) => new LegacyChatButton(textures.Get($@"Stable/{texture}@2x"), tooltip, action)
        {
            Anchor = Anchor.TopRight,
            Origin = Anchor.Centre,
            Position = new Vector2(-fromRight, 474 - chat_top) * u,
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            joinedChannels.BindTo(channelManager.JoinedChannels);
            joinedChannels.BindCollectionChanged((_, _) => updateTabs(), true);

            currentChannel.BindTo(channelManager.CurrentChannel);
            currentChannel.BindValueChanged(c => showChannel(c.NewValue), true);

            if (metadataClient != null)
            {
                presences.BindTo(metadataClient.UserPresences);
                presences.BindCollectionChanged((_, _) => Scheduler.AddOnce(updateOnlineUsers));
            }
        }

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Width = DrawWidth / unit;
        }

        /// <summary>Whether the chat (or its online users) takes the mouse there, the rest of the screen left to what's under it.</summary>
        public bool TakesMouseAt(Vector2 screenSpacePosition) =>
            (chat.Alpha > 0 && chat.ReceivePositionalInputAt(screenSpacePosition)) || (users.Alpha > 0 && users.ReceivePositionalInputAt(screenSpacePosition));

        // Stable's: up from 80 lower, fading in (FADE_DURATION 400); back down as it goes.
        public void ShowChat()
        {
            chat.ClearTransforms();
            chat.MoveToY((chat_top + 80) * u).MoveToY(chat_top * u, 400, Easing.OutSine);
            chat.FadeIn(300);
            scrollToEnd();
            FocusTextBox();
        }

        public void HideChat()
        {
            chat.MoveToY((chat_top + 80) * u, 400, Easing.InSine);
            chat.FadeOut(300);
            SetShowingUsers(false);
            textBox.KillFocus();
        }

        // Once it's showing (nothing hidden takes focus).
        public void FocusTextBox() => Schedule(() => Schedule(textBox.TakeFocus));

        public void KillFocus() => textBox.KillFocus();

        /// <summary>Stable's extended chat: the online users above it.</summary>
        public void SetShowingUsers(bool show)
        {
            if (ShowingUsers == show)
                return;

            ShowingUsers = show;

            if (show)
            {
                presenceWatch ??= metadataClient?.BeginWatchingUserPresence();
                users.FadeIn(400);
                updateOnlineUsers();
            }
            else
            {
                presenceWatch?.Dispose();
                presenceWatch = null;
                users.FadeOut(400);
            }
        }

        private void send()
        {
            string message = textBox.Text.Trim();
            textBox.Text = string.Empty;

            if (string.IsNullOrEmpty(message) || currentChannel.Value == null)
                return;

            if (message[0] == '/')
                channelManager.PostCommand(message.Substring(1));
            else
                channelManager.PostMessage(message);
        }

        #region Channels

        private IEnumerable<Channel> tabChannels => joinedChannels.Where(c => c.Type != ChannelType.Multiplayer && c.Type != ChannelType.Spectator && c.Type != ChannelType.Team);

        private void updateTabs()
        {
            foreach (var channel in joinedChannels)
            {
                channel.NewMessagesArrived -= onNewMessages;
                channel.NewMessagesArrived += onNewMessages;
            }

            tabs.Clear();

            int i = 0;

            foreach (var channel in tabChannels)
            {
                // pChannelTabCollection: 74 apart from 46, on the strip (the tabs overlap at their slanted edges).
                tabs.Add(new ChannelTab(channel, textures.Get(@"Stable/selection-tab@2x"))
                {
                    Position = new Vector2(46 + i * 74, 6) * u,
                    Selected = channel == currentChannel.Value,
                    Alerting = alerting.Contains(channel),
                    Action = () => channelManager.CurrentChannel.Value = channel,
                    Depth = channel == currentChannel.Value ? -1 : i,
                });
                i++;
            }
        }

        private void onNewMessages(IEnumerable<Message> newMessages) => Schedule(() =>
        {
            var list = newMessages.ToList();
            if (list.Count == 0)
                return;

            var channel = joinedChannels.FirstOrDefault(c => c.Messages.Contains(list[0]));

            if (channel == null)
                return;

            if (channel == shownChannel)
            {
                bool atEnd = messageScroll.IsScrolledToEnd(10);

                foreach (var m in list)
                    messages.Add(new ChatLine(m, api.LocalUser.Value, channel));

                while (messages.Count > message_limit)
                    messages.Remove(messages[0], true);

                if (atEnd)
                    scrollToEnd();
            }
            else if (alerting.Add(channel))
                updateTabs();
        });

        private void showChannel(Channel? channel)
        {
            shownChannel = channel;
            messages.Clear();

            if (channel != null)
            {
                alerting.Remove(channel);

                foreach (var m in channel.Messages.TakeLast(message_limit))
                    messages.Add(new ChatLine(m, api.LocalUser.Value, channel));
            }

            updateTabs();
            scrollToEnd();
        }

        private void scrollToEnd() => Schedule(() => messageScroll.ScrollToEnd(false));

        #endregion

        #region Online users

        private void updateOnlineUsers()
        {
            if (!ShowingUsers)
                return;

            bool connected = metadataClient?.IsConnected.Value == true;
            int[] ids = presences.Keys.ToArray();
            usersStatus.Text = connected ? $"{ids.Length:N0} users online" : "Not connected";

            foreach (int id in ids.Where(id => !onlineUsers.ContainsKey(id)))
            {
                userLookupCache?.GetUserAsync(id).ContinueWith(t => Schedule(() =>
                {
                    if (t.IsCompletedSuccessfully && t.GetResultSafely() is APIUser user && presences.ContainsKey(id))
                    {
                        onlineUsers[id] = user;
                        Scheduler.AddOnce(layoutUsers);
                    }
                }));
            }

            foreach (int gone in onlineUsers.Keys.Where(id => !presences.ContainsKey(id)).ToArray())
                onlineUsers.Remove(gone);

            Scheduler.AddOnce(layoutUsers);
        }

        // Stable's: user panels 205 across and 52 down, as many across as fit, sorted by name.
        private void layoutUsers()
        {
            string search = userSearch.Text.Trim();
            var shown = onlineUsers.Values
                                   .Where(user => search.Length == 0 || user.Username.Contains(search, StringComparison.OrdinalIgnoreCase))
                                   .OrderBy(user => user.Username, StringComparer.OrdinalIgnoreCase)
                                   .ToList();

            var existing = userPanels.ToDictionary(p => p.User!.Id);
            userPanels.RemoveAll(p => !shown.Contains(p.User!), true);

            int columns = Math.Max(1, (int)((layout.Width / u - 25) / 205));

            for (int i = 0; i < shown.Count; i++)
            {
                if (!existing.TryGetValue(shown[i].Id, out var panel))
                {
                    userPanels.Add(panel = new LegacyFooterUser
                    {
                        User = shown[i],
                        Statistics = new Bindable<Users.UserStatistics?>(shown[i].Statistics),
                    });
                }

                // Its user-bg sits 4 up and left of the panel's place.
                panel.Position = new Vector2(i % columns * 205 + 4, i / columns * 52 + 4) * u;
            }
        }

        #endregion

        protected override void Dispose(bool isDisposing)
        {
            presenceWatch?.Dispose();

            foreach (var channel in joinedChannels)
                channel.NewMessagesArrived -= onNewMessages;

            base.Dispose(isDisposing);
        }

        /// <summary>A background that takes the mouse (what's under it gets none).</summary>
        private partial class InputBlockingBox : Box
        {
            public override bool HandlePositionalInput => true;

            protected override bool OnMouseDown(MouseDownEvent e) => true;

            protected override bool OnClick(ClickEvent e) => true;

            protected override bool OnHover(HoverEvent e) => true;
        }

        /// <summary>Stable's pTab in a chat: <c>selection-tab</c> in the tab colour (white when selected, its name black), its name bold.</summary>
        private partial class ChannelTab : OsuClickableContainer
        {
            public bool Selected { get; init; }

            public bool Alerting { get; init; }

            private readonly Sprite background;
            private readonly OsuSpriteText label;

            public ChannelTab(Channel channel, Texture? texture)
            {
                // selection-tab is 143 by 24, its origin 70, 12.
                Size = new Vector2(143, 24);
                OriginPosition = new Vector2(70, 12);

                string name = channel.Type == ChannelType.PM ? channel.Users.FirstOrDefault()?.Username ?? channel.Name : channel.Name;
                if (name.Length > 13)
                    name = name.Remove(13) + "..";

                Children = new Drawable[]
                {
                    background = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Texture = texture,
                    },
                    label = new OsuSpriteText
                    {
                        // Its text's centre at the tab's position.
                        Position = new Vector2(70, 12),
                        Origin = Anchor.Centre,
                        Text = name,
                        Font = M.Font(M.Text(font_size), FontWeight.Bold),
                    },
                };
            }

            private Color4 restColour => Selected ? Color4.White : Alerting ? tab_colour_alert : tab_colour;

            protected override void LoadComplete()
            {
                base.LoadComplete();
                background.Colour = restColour;
                // The selected one's name black on white (set here: Selected comes after the constructor).
                label.Colour = Selected ? Color4.Black : Color4.White;
                label.Shadow = !Selected;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                AddInternal(hover = new SkinnableSound(new SampleInfo(@"click-short")));
            }

            private SkinnableSound hover = null!;

            protected override bool OnHover(HoverEvent e)
            {
                hover.Play();

                if (!Selected)
                {
                    var c = restColour;
                    background.FadeColour(new Color4(Math.Min(1, c.R + 20 / 255f), Math.Min(1, c.G + 50 / 255f), Math.Min(1, c.B + 50 / 255f), 1), 80);
                }

                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                background.FadeColour(restColour, 80);
                base.OnHoverLost(e);
            }
        }

        /// <summary>One of stable's buttons along the chat's bottom right: pink when hovered, with stable's hover click.</summary>
        private partial class LegacyChatButton : OsuClickableContainer, IHasTooltip
        {
            private readonly Sprite sprite;
            private SkinnableSound hover = null!;

            public LocalisableString TooltipText { get; }

            public LegacyChatButton(Texture? texture, LocalisableString tooltip, Action action)
            {
                TooltipText = tooltip;
                Action = action;
                // At @2x, 178 by 50.
                Size = new Vector2(89, 25);
                Child = sprite = new Sprite { RelativeSizeAxes = Axes.Both, Texture = texture };
            }

            [BackgroundDependencyLoader]
            private void load() => AddInternal(hover = new SkinnableSound(new SampleInfo(@"click-short")));

            protected override bool OnHover(HoverEvent e)
            {
                hover.Play();
                sprite.FadeColour(Color4.Pink, 100);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                sprite.FadeColour(Color4.White, 100);
                base.OnHoverLost(e);
            }
        }

        /// <summary>
        /// A message as stable's ChatLine: "12:34 name:" in the sender's colour, the message after it from at least 50 in (wrapping
        /// under itself); an action as "12:34 *name message" in white.
        /// </summary>
        private partial class ChatLine : CompositeDrawable
        {
            private readonly OsuSpriteText name;
            private readonly OsuTextFlowContainer content;

            public ChatLine(Message message, APIUser localUser, Channel channel)
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;

                string time = message.Timestamp.ToLocalTime().ToString(@"HH:mm");
                var font = M.Font(M.Text(font_size));

                InternalChildren = new Drawable[]
                {
                    name = new OsuSpriteText
                    {
                        Text = message.IsAction ? $"{time} *{message.Sender.Username}" : $"{time} {message.Sender.Username}:",
                        Font = font,
                        Colour = message.IsAction ? Color4.White : colourFor(message, localUser, channel),
                    },
                    content = new OsuTextFlowContainer(t => t.Font = font)
                    {
                        AutoSizeAxes = Axes.Y,
                        Text = message.Content,
                    },
                };
            }

            // Stable's (ChatEngine.HandleMessage): the player's own white, a mention yellow-green, BanchoBot pink, a private one blue,
            // supporters gold, the rest pale yellow.
            private static Color4 colourFor(Message message, APIUser localUser, Channel channel)
            {
                if (message.Sender.Id == localUser.Id)
                    return Color4.White;
                if (message.Content.Contains(localUser.Username, StringComparison.OrdinalIgnoreCase))
                    return Color4.YellowGreen;
                if (message.Sender.Username == @"BanchoBot")
                    return new Color4(250, 129, 198, 255);
                if (channel.Type == ChannelType.PM)
                    return new Color4(89, 116, 255, 255);
                if (message.Sender.IsSupporter)
                    return new Color4(255, 223, 46, 255);

                return new Color4(255, 240, 154, 255);
            }

            protected override void Update()
            {
                base.Update();

                float x = Math.Max(50 * u, name.DrawWidth + 4);
                content.X = x;
                content.Width = DrawWidth - x;
            }
        }

        /// <summary>The line being typed: no box, stable's font, white.</summary>
        private partial class LegacyChatTextBox : HistoryTextBox
        {
            protected override FontUsage Font => M.Font(M.Text(font_size));

            protected override bool ClearTextOnBackKey => false;

            protected override void LoadComplete()
            {
                base.LoadComplete();
                BackgroundUnfocused = BackgroundFocused = BackgroundCommit = Color4.Black.Opacity(0);
                CornerRadius = 0;
                PlaceholderText = string.Empty;
            }

            protected override void Update()
            {
                base.Update();
                BorderThickness = 0;
            }
        }
    }
}
