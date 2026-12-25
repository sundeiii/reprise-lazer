// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Audio;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Online.Metadata;
using osu.Game.Overlays.Chat.Listing;
using osu.Game.Overlays.Settings.Rendering.Stable;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osu.Game.Skinning.Select;
using osu.Game.Users;
using osuTK;
using osuTK.Graphics;
using M = osu.Game.Overlays.Settings.Rendering.Stable.StableOptionsMetrics;

namespace osu.Game.Overlays.Chat.Legacy
{
    /// <summary>
    /// Reprise: osu!stable's chat (its ChatEngine), in place of the game's chat overlay (<see cref="OsuSetting.StableChat"/>):
    /// 160 high along the bottom, the channels as blue tabs along its top (more rows above when they don't fit, a yellow "+" for more
    /// channels), the messages ("12:34 name:" in the sender's colour, the text after, a line every 12), "&gt;" and the line being typed,
    /// and its buttons on the right (ticker, auto-hide, online users, hide). With its online users (stable's F9) the screen above it lists
    /// the players online as stable's user panels, sorted, filtered and searchable. In a layout 768 high (stable's 480 units times 1.6).
    /// </summary>
    public partial class LegacyChat : CompositeDrawable
    {
        private const float layout_height = 768;
        private const float u = 1.6f;

        /// <summary>Stable's CHATAREA_HEIGHT.</summary>
        private const float chat_height = 160;

        private const float chat_top = 480 - chat_height;
        private const float font_size = 12;

        /// <summary>Stable's lines: one every 12 (its font size).</summary>
        private const float line_height = 12 * u;

        private const int message_limit = 500;

        /// <summary>pTab.TAB_WIDTH: tabs this far apart.</summary>
        private const float tab_width = 74;

        /// <summary>Stable's channel tab colour (51, 71, 157), the alerting one 1.8 times it; the user list's sorting tabs crimson.</summary>
        private static readonly Color4 tab_colour = new Color4(51, 71, 157, 255);

        private static readonly Color4 tab_colour_alert = new Color4(92, 128, 255, 255);
        private static readonly Color4 sort_tab_colour = new Color4(220, 20, 60, 255);

        [Resolved]
        private ChannelManager channelManager { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private MetadataClient? metadataClient { get; set; }

        [Resolved]
        private TextureStore textures { get; set; } = null!;

        private readonly Container layout;
        private Container chat = null!;
        private Container tabs = null!;
        private MessageScroll messageScroll = null!;
        private FillFlowContainer<ChatLine> messages = null!;
        private LegacyChatTextBox textBox = null!;
        private Container ticker = null!;
        private OsuSpriteText tickerText = null!;
        private LegacyButtonDialog? channelPicker;

        private Container users = null!;
        private OsuSpriteText usersStatus = null!;
        private LegacyChatTextBox userSearch = null!;
        private Container sortTabs = null!;
        private Container<LegacyFooterUser> userPanels = null!;

        private Bindable<bool> showTicker = null!;
        private Bindable<bool> autoHide = null!;
        private Bindable<string> tabOrder = null!;
        private Bindable<bool> stableChat = null!;

        private readonly IBindableList<Channel> joinedChannels = new BindableList<Channel>();
        private readonly Bindable<Channel?> currentChannel = new Bindable<Channel?>();
        private readonly HashSet<Channel> alerting = new HashSet<Channel>();
        private Channel? shownChannel;

        private IDisposable? presenceWatch;
        private readonly IBindableDictionary<int, UserPresence> presences = new BindableDictionary<int, UserPresence>();
        private readonly Dictionary<int, APIUser> onlineUsers = new Dictionary<int, APIUser>();
        private readonly Dictionary<int, Bindable<LegacyUserStatus?>> userStatuses = new Dictionary<int, Bindable<LegacyUserStatus?>>();

        // Reprise: the stable players (the game's presence has only lazer ones), from the game server through the website, every 15 seconds
        // while the list's shown; and how many are in the game on either client.
        private Dictionary<int, GetGamePlayersRequest.StablePlayer> stablePlayers = new Dictionary<int, GetGamePlayersRequest.StablePlayer>();
        private int? connectedCount;
        private osu.Framework.Threading.ScheduledDelegate? gamePlayersPoll;

        // Stable's mode filter next to the search (osu!, taiko, catch, mania): a mode switched off leaves its players out.
        private readonly bool[] modeShown = { true, true, true, true };
        private readonly Sprite[] modeIcons = new Sprite[4];

        private OsuScrollContainer userScroll = null!;
        private Container worldMap = null!;
        private Container worldMapPoints = null!;

        [Resolved]
        private SkinManager skins { get; set; } = null!;
        private readonly Dictionary<int, Bindable<UserStatistics?>> userStatistics = new Dictionary<int, Bindable<UserStatistics?>>();
        private readonly HashSet<int> lookingUp = new HashSet<int>();

        private readonly Dictionary<(int, string), UserStatistics?> modeStatistics = new Dictionary<(int, string), UserStatistics?>();

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private IBindable<IReadOnlyList<Mod>>? selectedMods { get; set; }

        private readonly Bindable<UserFilter> filter = new Bindable<UserFilter>();
        private readonly Bindable<UserSort> sort = new Bindable<UserSort>(UserSort.Rank);
        private readonly Bindable<bool> lockPanels = new Bindable<bool>();
        private List<int> panelOrder = new List<int>();

        /// <summary>Whether the online users are shown above the chat (stable's F9).</summary>
        public bool ShowingUsers { get; private set; }

        /// <summary>Whether the chat itself is out.</summary>
        public bool ChatShown { get; private set; }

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
        private void load(OsuConfigManager config)
        {
            showTicker = config.GetBindable<bool>(OsuSetting.StableChatTicker);
            autoHide = config.GetBindable<bool>(OsuSetting.StableChatAutoHide);
            tabOrder = config.GetBindable<string>(OsuSetting.StableChatTabOrder);
            stableChat = config.GetBindable<bool>(OsuSetting.StableChat);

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
                        // Stable's world map (UserMap): its picture at the top centre, 65 down, and a pink point where players are.
                        worldMap = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                            Children = new Drawable[]
                            {
                                new Sprite
                                {
                                    Anchor = Anchor.TopCentre,
                                    Origin = Anchor.TopCentre,
                                    Y = 65 * u,
                                    // At @2x, 1780 by 734.
                                    Size = new Vector2(890, 367),
                                    Texture = textures.Get(@"Stable/worldmap@2x"),
                                },
                                worldMapPoints = new Container { RelativeSizeAxes = Axes.Both },
                            },
                        },
                        userScroll = new OsuScrollContainer
                        {
                            Position = new Vector2(10, 62) * u,
                            RelativeSizeAxes = Axes.X,
                            Height = (chat_top - 64) * u,
                            Padding = new MarginPadding { Right = 15 * u },
                            Child = userPanels = new Container<LegacyFooterUser>
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                            },
                        },
                        text("osu!Bancho", 30, new Vector2(0, -3)),
                        usersStatus = text(string.Empty, 16, new Vector2(4, 24)),
                        sortTabs = new Container { RelativeSizeAxes = Axes.Both },
                        text(StableStrings.Filter, 12, new Vector2(218, 4)).With(t => t.Origin = Anchor.TopRight),
                        text(StableStrings.Search, 12, new Vector2(218, 24)).With(t => t.Origin = Anchor.TopRight),
                        new Container
                        {
                            // pTextBox: a thin light box.
                            Position = new Vector2(220, 25) * u,
                            Size = new Vector2(100, 14) * u,
                            Masking = true,
                            BorderThickness = 2,
                            BorderColour = new Color4(255, 255, 255, 200),
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black.Opacity(0.5f) },
                                userSearch = new LegacyChatTextBox
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    LengthLimit = 14,
                                },
                            },
                        },
                        modeIcon(0, "osu"),
                        modeIcon(1, "taiko"),
                        modeIcon(2, "fruits"),
                        modeIcon(3, "mania"),
                        new StableCheckboxControl(StableStrings.LockPanels)
                        {
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(330, 13) * u,
                            Current = lockPanels,
                        },
                        // pDropdown: All, Friends, Country (stable's "Near" needs where they are, which isn't known here).
                        new LegacySelectBox<UserFilter>(filter, new (LocalisableString, UserFilter)[] { (StableStrings.FilterAll, UserFilter.All), (StableStrings.FilterFriends, UserFilter.Friends), (StableStrings.FilterCountry, UserFilter.Country) }, 98 * u)
                        {
                            Position = new Vector2(222, 3) * u,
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
                        messageScroll = new MessageScroll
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
                        tabs = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        // Level with what's typed (its middle at the line's), the text a little after it.
                        text(">", font_size, new Vector2(3, 466 - chat_top + 6.5f)).With(t => t.Origin = Anchor.CentreLeft),
                        textBox = new LegacyChatTextBox
                        {
                            Position = new Vector2(9, 465 - chat_top + 1) * u,
                            RelativeSizeAxes = Axes.X,
                            Width = 0.6f,
                            Height = 13 * u,
                            ReleaseFocusOnCommit = false,
                            HoldFocus = true,
                        },
                        button("overlay-hide", 30, StableStrings.HideChat, () => RequestHide?.Invoke()),
                        button("overlay-online", 90, StableStrings.OnlineUsers, () => SetShowingUsers(!ShowingUsers)),
                        toggle("overlay-hidemode2", "overlay-hidemode", 150, StableStrings.AutoHideChat, autoHide),
                        toggle("overlay-ticker2", "overlay-ticker", 210, StableStrings.ChatTicker, showTicker),
                    },
                },
                // Stable's ticker: the newest message along the bottom while the chat's hidden.
                ticker = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Y = 467 * u,
                    Height = 13.5f * u,
                    Alpha = 0,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black },
                        tickerText = new OsuSpriteText { Font = M.Font(M.Text(font_size)), X = 2 },
                    },
                },
            });

            textBox.OnCommit += (_, _) => send();
            userSearch.Current.BindValueChanged(_ => Scheduler.AddOnce(layoutUsers));
            filter.BindValueChanged(_ => Scheduler.AddOnce(layoutUsers));
            sort.BindValueChanged(_ =>
            {
                updateSortTabs();
                Scheduler.AddOnce(layoutUsers);
            }, true);
            lockPanels.BindValueChanged(_ => Scheduler.AddOnce(layoutUsers));
        }

        // Stable's mode filter icons (mode-*-small, centred 340 to 430 across, 32 down): click to leave that mode's players out.
        private Drawable modeIcon(int mode, string name) => new OsuClickableContainer
        {
            Origin = Anchor.Centre,
            Position = new Vector2(340 + mode * 30, 32) * u,
            AutoSizeAxes = Axes.Both,
            Action = () =>
            {
                modeShown[mode] = !modeShown[mode];
                modeIcons[mode].FadeTo(modeShown[mode] ? 1 : 0.25f, 100);
                Scheduler.AddOnce(layoutUsers);
            },
            Child = modeIcons[mode] = new Sprite
            {
                Texture = skins.DefaultClassicSkin.GetTexture($"mode-{name}-small"),
            },
        };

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

        // One that's on or off: its lit picture when on, the plain one greyed when off.
        private Drawable toggle(string on, string off, float fromRight, LocalisableString tooltip, Bindable<bool> setting)
        {
            var b = new LegacyChatButton(null, tooltip, () => setting.Value = !setting.Value)
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.Centre,
                Position = new Vector2(-fromRight, 474 - chat_top) * u,
            };

            setting.BindValueChanged(v => b.SetPicture(textures.Get($@"Stable/{(v.NewValue ? on : off)}@2x"), v.NewValue ? Color4.White : Color4.Gray), true);
            return b;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            joinedChannels.BindTo(channelManager.JoinedChannels);
            joinedChannels.BindCollectionChanged((_, _) =>
            {
                updateJoinLines();
                updateTabs();
                ensureChannelOpen();
                loadAheadSoon();
            }, true);
            stableChat.BindValueChanged(_ => loadAheadSoon());

            currentChannel.BindTo(channelManager.CurrentChannel);
            currentChannel.BindValueChanged(c => showChannel(c.NewValue), true);

            if (metadataClient != null)
            {
                presences.BindTo(metadataClient.UserPresences);
                presences.BindCollectionChanged((_, _) => Scheduler.AddOnce(updateOnlineUsers));
            }

            ruleset.BindValueChanged(_ => Scheduler.AddOnce(updateStatistics));
            selectedMods?.BindValueChanged(_ => Scheduler.AddOnce(updateStatistics));
        }

        private void updateStatistics()
        {
            foreach (var (id, statistics) in userStatistics)
            {
                if (onlineUsers.TryGetValue(id, out var user))
                    statistics.Value = statisticsOf(user);
            }

            Scheduler.AddOnce(layoutUsers);
        }

        // Stable's chat always has a channel open (#osu first): the game's leaves none, or its channel list, until one's picked.
        private void ensureChannelOpen()
        {
            if (!ChatShown || currentChannel.Value is not (null or ChannelListing.ChannelListingChannel))
                return;

            var channels = tabChannels.ToList();
            var open = channels.FirstOrDefault(c => c.Name == @"#osu") ?? channels.FirstOrDefault();

            if (open != null)
                channelManager.CurrentChannel.Value = open;
        }

        private osu.Framework.Threading.ScheduledDelegate? loadAhead;

        // The tabs' messages before they're opened: asked for only then, a tab was empty until the server answered (a second at times).
        // A moment after the channels are joined, together (joined one by one at login).
        private void loadAheadSoon()
        {
            loadAhead?.Cancel();

            if (!stableChat.Value)
                return;

            loadAhead = Scheduler.AddDelayed(() =>
            {
                foreach (var channel in tabChannels.ToArray())
                    channelManager.LoadMessagesAhead(channel);
            }, 1000);
        }

        private (int Tabs, int Panels) lastFits = (-1, -1);

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Width = DrawWidth / unit;

            addOlderLines();

            // Stable's messages sit at the bottom, just above the line being typed: a few start there, not under the tabs.
            messages.Margin = new MarginPadding { Top = Math.Max(0, messageScroll.DrawHeight - messages.DrawHeight) };

            // Only when what fits changes (tabs in a row, panels across): the width moves a little all the time, and the tabs were built
            // again each time (hundreds of milliseconds, in gameplay too: the chat stays on the screen for its ticker).
            var fits = ((int)((layout.Width / u - 46 - 30) / tab_width), (int)((layout.Width / u - 25) / 205));

            if (fits != lastFits)
            {
                lastFits = fits;
                updateTabs();
                Scheduler.AddOnce(layoutUsers);
            }
        }

        /// <summary>Whether the chat (or its online users) takes the mouse there, the rest of the screen left to what's under it.</summary>
        public bool TakesMouseAt(Vector2 screenSpacePosition) =>
            (ChatShown && (chat.ReceivePositionalInputAt(screenSpacePosition) || tabs.Children.Any(t => t.ReceivePositionalInputAt(screenSpacePosition))))
            || (ShowingUsers && users.ReceivePositionalInputAt(screenSpacePosition))
            || channelPicker != null;

        // Stable's: up from 80 lower, fading in (FADE_DURATION 400); back down as it goes.
        public void ShowChat()
        {
            ChatShown = true;
            ticker.FadeOut(100);
            chat.ClearTransforms();
            chat.MoveToY((chat_top + 80) * u).MoveToY(chat_top * u, 400, Easing.OutSine);
            chat.FadeIn(300);
            ensureChannelOpen();
            scrollToEnd();
            FocusTextBox();
        }

        public void HideChat()
        {
            ChatShown = false;
            chat.MoveToY((chat_top + 80) * u, 400, Easing.InSine);
            chat.FadeOut(300);
            channelPicker?.Close();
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
                fetchGamePlayers();
                gamePlayersPoll = Scheduler.AddDelayed(fetchGamePlayers, 15000, true);
                updateOnlineUsers();
            }
            else
            {
                presenceWatch?.Dispose();
                presenceWatch = null;
                gamePlayersPoll?.Cancel();
                gamePlayersPoll = null;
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

        // #osu first, as stable has it (the rest as they were joined).
        // In the player's order (a tab dragged elsewhere), the rest after: #osu first, then as they were joined.
        private IEnumerable<Channel> tabChannels
        {
            get
            {
                var order = savedTabOrder;

                return joinedChannels.Where(c => c.Type != ChannelType.Multiplayer && c.Type != ChannelType.Spectator && c.Type != ChannelType.Team)
                                     .OrderBy(c => order.IndexOf(c.Name) is int i && i >= 0 ? i : int.MaxValue)
                                     .ThenBy(c => c.Name != @"#osu");
            }
        }

        private List<string> savedTabOrder => tabOrder.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();

        // A tab dropped somewhere: it goes where it was dropped (the nearest place along the rows), the order kept for next time.
        private void dropTab(Channel channel, Vector2 position)
        {
            var channels = tabChannels.ToList();
            int perRow = Math.Max(1, (int)((layout.Width / u - 46 - 30) / tab_width));
            int column = Math.Clamp((int)Math.Round((position.X / u - 46) / tab_width), 0, perRow - 1);
            int row = Math.Max(0, (int)Math.Round((6 - position.Y / u) / 13));
            int index = Math.Clamp(row * perRow + column, 0, channels.Count - 1);

            channels.Remove(channel);
            channels.Insert(index, channel);

            // Keeping the places of channels not joined now too (back where they were when joined again).
            var names = channels.Select(c => c.Name).ToList();
            names.AddRange(savedTabOrder.Where(n => !names.Contains(n)));
            tabOrder.Value = string.Join('\n', names);

            updateTabs();
        }

        private void updateTabs()
        {
            foreach (var channel in joinedChannels)
            {
                channel.NewMessagesArrived -= onNewMessages;
                channel.NewMessagesArrived += onNewMessages;
            }

            tabs.Clear();

            // pTabCollection: as many in a row as fit, 74 apart from 46; the next rows 13 higher (the add tab last).
            var channels = tabChannels.ToList();
            int perRow = Math.Max(1, (int)((layout.Width / u - 46 - 30) / tab_width));

            for (int i = 0; i <= channels.Count; i++)
            {
                var position = new Vector2(46 + i % perRow * tab_width, 6 - 13 * (i / perRow)) * u;

                if (i == channels.Count)
                {
                    tabs.Add(new AddTab(textures.Get(@"Stable/selection-tab-add@2x"))
                    {
                        // Just after the last tab, under its slanted edge.
                        Position = position - new Vector2(tab_width * u, 0) + new Vector2(73 - 21, 0),
                        Action = showChannelPicker,
                        Depth = i,
                    });
                    break;
                }

                var channel = channels[i];

                tabs.Add(new ChannelTab(channel, textures.Get(@"Stable/selection-tab@2x"), textures.Get(@"Stable/selection-tab-close@2x"))
                {
                    Position = position,
                    Closed = () => channelManager.LeaveChannel(channel),
                    Dropped = dropTab,
                    Selected = channel == currentChannel.Value,
                    Alerting = alerting.Contains(channel),
                    Action = () => channelManager.CurrentChannel.Value = channel,
                    // The selected one in front.
                    Depth = channel == currentChannel.Value ? -1 : i,
                });
            }
        }

        private void onNewMessages(IEnumerable<Message> newMessages)
        {
            var list = newMessages.ToList();
            if (list.Count == 0)
                return;

            var channel = joinedChannels.FirstOrDefault(c => c.Messages.Contains(list[0]));

            if (channel == null)
                return;

            // Known only now, not once it's drawn.
            bool history = channel.AddingHistory;
            Schedule(() => showNewMessages(channel, list, history));
        }

        private void showNewMessages(Channel channel, List<Message> list, bool history)
        {
            if (channel == shownChannel)
            {
                // Drawn already if the channel was opened between their arrival and now.
                var undrawn = list.Where(m => !drawn.Contains(m)).ToList();

                // The history arriving after a newer message (one that came before the channel was opened): in its place, not under it.
                if (newestDrawn != null && undrawn.Any(m => m.CompareTo(newestDrawn) < 0))
                    showChannel(channel);
                else
                {
                    foreach (var m in undrawn)
                    {
                        messages.Add(lineFor(m, channel));
                        drawn.Add(m);
                        newestDrawn = m;
                    }
                }

                while (messages.Count > message_limit && messages.FlowingChildren.FirstOrDefault() is ChatLine oldest)
                    messages.Remove(oldest, true);

                // What's said here goes to the end, wherever the chat was scrolled.
                if (list.Any(m => m.SenderId == api.LocalUser.Value.Id))
                    scrollToEnd();
            }
            else if (!history && alerting.Add(channel))
                updateTabs();

            if (!history && !ChatShown && showTicker.Value && tabChannels.Contains(channel))
                showInTicker(list[^1], channel);
        }

        private ChatLine lineFor(Message message, Channel channel) => new ChatLine(message, api.LocalUser.Value, channel) { NameClicked = ShowUserMenu };

        // The ticker: the newest message for five seconds.
        private void showInTicker(Message message, Channel channel)
        {
            string where = channel == currentChannel.Value ? string.Empty : $"{channel.Name} ";
            tickerText.Text = message.IsAction
                ? $"{where}*{message.Sender.Username} {message.Content}"
                : $"{where}{message.Sender.Username}: {message.Content}";

            ticker.ClearTransforms();
            ticker.FadeIn(100).Then().Delay(5000).FadeOut(500);
        }

        private readonly Dictionary<Channel, (DateTimeOffset At, (LocalisableString Text, Color4 Colour)[] Lines)> joinLines =
            new Dictionary<Channel, (DateTimeOffset, (LocalisableString, Color4)[])>();

        private bool welcomed;

        // Stable's lines as a channel's joined (Channel.Join, BanchoClient): "Attempting to join channel..." then "Joined #name!"; #osu,
        // the first, also has "Connecting..." and the welcome before it's joined. A channel left and joined again has them again.
        private void updateJoinLines()
        {
            var publicChannels = joinedChannels.Where(c => c.Type == ChannelType.Public).ToList();

            foreach (var left in joinLines.Keys.Where(c => !publicChannels.Contains(c)).ToArray())
                joinLines.Remove(left);

            foreach (var channel in publicChannels.Where(c => !joinLines.ContainsKey(c)))
            {
                var lines = new List<(LocalisableString, Color4)>();

                if (channel.Name == @"#osu" && !welcomed)
                {
                    welcomed = true;
                    lines.Add((StableStrings.Connecting, new Color4(255, 69, 0, 255)));
                    lines.Add((StableStrings.AttemptingToJoin, new Color4(240, 128, 128, 255)));
                    lines.Add((StableStrings.Welcome(api.LocalUser.Value.Username), Color4.White));
                    lines.Add((StableStrings.CommandHelp, Color4.LightGray));
                    lines.Add((StableStrings.ReportHelp, Color4.LightGray));
                }
                else
                    lines.Add((StableStrings.AttemptingToJoin, new Color4(240, 128, 128, 255)));

                lines.Add((StableStrings.Joined(channel.Name), Color4.YellowGreen));
                joinLines[channel] = (DateTimeOffset.Now, lines.ToArray());
            }
        }

        /// <summary>The lines in view as a channel opens (eleven fit, fewer when they wrap): drawn at once, the older ones over the next frames.</summary>
        private const int lines_at_once = 15;

        /// <summary>How long a frame may spend on the older lines, in milliseconds (one is always drawn).</summary>
        private const double older_lines_budget = 1;

        private readonly HashSet<Message> drawn = new HashSet<Message>();
        private Message? newestDrawn;

        // The older lines still to be drawn, the newest of them on top; each goes above the ones there.
        private readonly Stack<Func<ChatLine>> olderLines = new Stack<Func<ChatLine>>();
        private int olderPosition;

        private void addOlderLines()
        {
            if (olderLines.Count == 0)
                return;

            var time = System.Diagnostics.Stopwatch.StartNew();

            do
                messages.Insert(--olderPosition, olderLines.Pop()());
            while (olderLines.Count > 0 && time.Elapsed.TotalMilliseconds < older_lines_budget);
        }

        [Resolved(CanBeNull = true)]
        private OsuGame? game { get; set; }

        [Resolved(CanBeNull = true)]
        private IPerformFromScreenRunner? performer { get; set; }

        private LegacyButtonDialog? userMenu;

        /// <summary>
        /// Stable's menu for a player (a click on their panel or their name): their profile, a private chat with them, watching them
        /// while they're playing. Only the profile for the player themselves.
        /// </summary>
        public void ShowUserMenu(APIUser user)
        {
            if (userMenu != null || user.OnlineID <= 1)
                return;

            var buttons = new List<LegacyButtonDialog.DialogButton>
            {
                new LegacyButtonDialog.DialogButton(StableStrings.ViewProfile, new Color4(66, 135, 245, 255), () => game?.ShowUser(user)),
            };

            if (user.Id != api.LocalUser.Value.Id)
            {
                buttons.Add(new LegacyButtonDialog.DialogButton(StableStrings.StartChat, new Color4(154, 205, 50, 255), () =>
                {
                    channelManager.OpenPrivateChannel(user);
                    FocusTextBox();
                }));

                if (userStatuses.TryGetValue(user.Id, out var status) && status.Value?.Action is LegacyUserStatus.PLAYING or LegacyUserStatus.PAUSED)
                    buttons.Add(new LegacyButtonDialog.DialogButton(StableStrings.Spectate, new Color4(208, 125, 216, 255),
                        () => performer?.PerformFromScreen(s => s.Push(new SoloSpectatorScreen(user)))));
            }

            buttons.Add(new LegacyButtonDialog.DialogButton(StableStrings.Cancel, new Color4(128, 128, 128, 255), null));

            AddInternal(userMenu = new LegacyButtonDialog(user.Username, buttons)
            {
                Closed = () => userMenu = null,
            });
        }

        // Stable's channel list: its button dialog over the whole screen, with the channels, and Close.
        private void showChannelPicker()
        {
            if (channelPicker != null)
                return;

            LegacyButtonDialog dialog = null!;
            var picker = new ChannelPicker(channelManager, api, () => dialog.Close(), user =>
            {
                channelManager.OpenPrivateChannel(user);
                dialog.Close();
            });

            AddInternal(dialog = new LegacyButtonDialog(StableStrings.SelectChannel, new[]
            {
                new LegacyButtonDialog.DialogButton(StableStrings.Close, new Color4(236, 117, 140, 255), null),
            })
            {
                Content = picker,
                ButtonsTop = 400 * u,
                Closed = () =>
                {
                    channelPicker = null;
                    FocusTextBox();
                },
            });

            channelPicker = dialog;
            // Typing searches (its box takes the keys, as stable's).
            Schedule(() => Schedule(() => picker.Search.TakeFocus()));
        }

        private void showChannel(Channel? channel)
        {
            shownChannel = channel;
            messages.Clear();
            drawn.Clear();
            newestDrawn = null;
            olderLines.Clear();
            olderPosition = 0;

            if (channel != null)
            {
                var lines = new List<Func<ChatLine>>();

                alerting.Remove(channel);

                bool joinShown = !joinLines.TryGetValue(channel, out var join);

                foreach (var m in channel.Messages.TakeLast(message_limit))
                {
                    // Its join lines where it was joined: after the backlog from before, before what's come since.
                    if (!joinShown && m.Timestamp > join.At)
                    {
                        addJoinLines();
                        joinShown = true;
                    }

                    lines.Add(() => lineFor(m, channel));
                    drawn.Add(m);
                    newestDrawn = m;
                }

                if (!joinShown)
                    addJoinLines();

                // Hundreds of lines at once held the game up as the channel opened.
                int older = Math.Max(0, lines.Count - lines_at_once);

                foreach (var line in lines.Take(older))
                    olderLines.Push(line);
                foreach (var line in lines.Skip(older))
                    messages.Add(line());

                void addJoinLines()
                {
                    foreach (var (text, colour) in join.Lines)
                        lines.Add(() => new ChatLine(text, colour));
                }
            }

            updateTabs();
            scrollToEnd();
        }

        // Back to the newest, staying there as the lines are laid out (scrolled once, the lines' heights not known yet, it stopped short of
        // the end: the messages seemed to jump up).
        private void scrollToEnd() => messageScroll.Follow();

        /// <summary>
        /// The messages' scroll: kept at the newest message while it's at the end (as stable's chat), whatever the lines' heights turn out to be.
        /// Scrolled up, new lines don't move it; back at the end (by the wheel, a drag or the scrollbar), it follows again.
        /// </summary>
        private partial class MessageScroll : OsuScrollContainer
        {
            private bool following = true;
            private bool forced;
            private double lastExtent;

            /// <summary>Go to the end and stay there (until scrolled away from it).</summary>
            public void Follow() => following = forced = true;

            protected override void UpdateAfterChildren()
            {
                base.UpdateAfterChildren();

                // Grown (a new line, or a line's height known): it follows if it was at the end. Otherwise it follows while it's at the end, however
                // it got there (the scrollbar dragged back down took no scroll event: it stayed put as new messages came, until the chat was reopened).
                bool grown = ScrollableExtent != lastExtent;
                lastExtent = ScrollableExtent;

                if (!grown && !forced)
                    following = IsScrolledToEnd(10);

                if (following && !IsScrolledToEnd(1))
                    ScrollToEnd(false);

                forced = false;
            }
        }

        #endregion

        #region Online users

        private enum UserFilter
        {
            All,
            Friends,
            Country,
        }

        private enum UserSort
        {
            [LocalisableDescription(typeof(StableStrings), nameof(StableStrings.SortName))]
            Name,

            [LocalisableDescription(typeof(StableStrings), nameof(StableStrings.SortRank))]
            Rank,

            [LocalisableDescription(typeof(StableStrings), nameof(StableStrings.SortLocation))]
            Location,

            [LocalisableDescription(typeof(StableStrings), nameof(StableStrings.SortTimeZone))]
            TimeZone,

            [LocalisableDescription(typeof(StableStrings), nameof(StableStrings.SortWorldMap))]
            WorldMap,
        }

        private void updateSortTabs()
        {
            sortTabs.Clear();

            // Its sorting tabs (pTabCollection at 50, 60, in crimson): Name, Rank, Location, Time Zone, World Map.
            var sorts = Enum.GetValues<UserSort>();

            for (int i = 0; i < sorts.Length; i++)
            {
                var s = sorts[i];

                sortTabs.Add(new Tab(s.GetLocalisableDescription(), textures.Get(@"Stable/selection-tab@2x"), sort_tab_colour)
                {
                    Position = new Vector2(50 + i * tab_width, 52) * u,
                    Selected = sort.Value == s,
                    Action = () => sort.Value = s,
                    Depth = sort.Value == s ? -1 : i,
                });
            }
        }

        private void updateOnlineUsers()
        {
            if (!ShowingUsers)
                return;

            bool connected = metadataClient?.IsConnected.Value == true || stablePlayers.Count > 0;
            int[] ids = presences.Keys.Union(stablePlayers.Keys).ToArray();
            usersStatus.Text = connected ? StableStrings.UsersConnected((connectedCount ?? ids.Length).ToLocalisableString(@"N0")) : StableStrings.NotConnected;

            foreach (int id in ids)
            {
                if (!userStatuses.TryGetValue(id, out var status))
                    userStatuses[id] = status = new Bindable<LegacyUserStatus?>();

                // A stable player's from the game server (with their clock and where they are), a lazer player's from their presence.
                status.Value = stablePlayers.TryGetValue(id, out var stable)
                    ? new LegacyUserStatus(stable.Action, stable.ActionInfo, stable.Mode, stable.UtcOffset, stable.Latitude, stable.Longitude)
                    : LegacyUserStatus.FromPresence(presences.TryGetValue(id, out var p) ? p : null);
            }

            // Looked up with their statistics in every mode (a plain lookup has none: every panel said 0pp, 0.00%, Lv0).
            int[] wanted = ids.Where(id => !onlineUsers.ContainsKey(id) && !lookingUp.Contains(id)).ToArray();

            foreach (int[] batch in wanted.Chunk(GetUsersRequest.MAX_IDS_PER_REQUEST))
            {
                lookingUp.UnionWith(batch);

                var request = new GetUsersRequest(batch);
                request.Success += response => Schedule(() =>
                {
                    lookingUp.ExceptWith(batch);

                    foreach (var user in response.Users.Where(user => isOnline(user.Id)))
                        onlineUsers[user.Id] = user;

                    Scheduler.AddOnce(layoutUsers);
                });
                request.Failure += _ => Schedule(() => lookingUp.ExceptWith(batch));
                api.Queue(request);
            }

            foreach (int gone in onlineUsers.Keys.Where(id => !isOnline(id)).ToArray())
            {
                onlineUsers.Remove(gone);
                userStatuses.Remove(gone);
                userStatistics.Remove(gone);
            }

            Scheduler.AddOnce(layoutUsers);
        }

        private bool isOnline(int id) => presences.ContainsKey(id) || stablePlayers.ContainsKey(id);

        private void fetchGamePlayers()
        {
            if (!ShowingUsers || !api.IsLoggedIn)
                return;

            var request = new GetGamePlayersRequest();
            request.Success += response => Schedule(() =>
            {
                stablePlayers = response.Stable.ToDictionary(player => player.UserId);
                connectedCount = response.Connected;
                Scheduler.AddOnce(updateOnlineUsers);
            });
            api.Queue(request);
        }

        private LegacyUserStatus? statusOf(int id) => userStatuses.GetValueOrDefault(id)?.Value;

        // The mode they're in: what they're playing, else their profile's.
        private int modeOf(APIUser user) => statusOf(user.Id)?.Mode ?? user.PlayMode switch
        {
            "taiko" => 1,
            "fruits" => 2,
            "mania" => 3,
            _ => 0,
        };

        // Their clock's offset (a stable player's own, else their country's), for the time zone sort.
        private double utcOffsetOf(APIUser user) =>
            statusOf(user.Id)?.UtcOffset is int offset ? offset : CountryTimeZones.Now(user.CountryCode)?.Offset.TotalHours ?? 0;

        // In the mode being played here (as stable's list): with Relax or Autopilot on, that mode's, as the player's own panel.
        private UserStatistics? statisticsOf(APIUser user)
        {
            var mode = ruleset.Value.ForMods(selectedMods?.Value ?? Array.Empty<Mod>());
            UserStatistics? stats;

            if (mode.ShortName == ruleset.Value.ShortName)
                stats = user.RulesetsStatistics?.GetValueOrDefault(mode.ShortName);
            else if (!modeStatistics.TryGetValue((user.Id, mode.ShortName), out stats))
            {
                // Not in the users' lookup (it has the four vanilla modes): asked for per player, once.
                modeStatistics[(user.Id, mode.ShortName)] = null;

                var request = new GetUserRequest(user.Id, mode);
                request.Success += found => Schedule(() =>
                {
                    modeStatistics[(user.Id, mode.ShortName)] = found.Statistics;
                    Scheduler.AddOnce(updateStatistics);
                });
                api.Queue(request);
            }

            if (stats != null)
                stats.User ??= user;

            return stats;
        }

        // Stable's: user panels 205 across and 52 down, as many across as fit; locked, the ones shown keep their places.
        private void layoutUsers()
        {
            string search = userSearch.Text.Trim();
            var local = api.LocalUser.Value;
            var friends = api.LocalUserState.Friends.Select(f => f.TargetID).ToHashSet();

            var shown = onlineUsers.Values.Where(user =>
            {
                if (search.Length > 0 && !user.Username.Contains(search, StringComparison.OrdinalIgnoreCase))
                    return false;

                int mode = modeOf(user);
                if (mode >= 0 && mode < modeShown.Length && !modeShown[mode])
                    return false;

                switch (filter.Value)
                {
                    case UserFilter.Friends:
                        return friends.Contains(user.Id) || user.Id == local.Id;

                    case UserFilter.Country:
                        return user.CountryCode == local.CountryCode;

                    default:
                        return true;
                }
            });

            shown = sort.Value switch
            {
                UserSort.Rank => shown.OrderBy(user => statisticsOf(user)?.GlobalRank ?? int.MaxValue).ThenBy(user => user.Username, StringComparer.OrdinalIgnoreCase),
                UserSort.Location => shown.OrderBy(user => user.CountryCode.GetDescription()).ThenBy(user => user.Username, StringComparer.OrdinalIgnoreCase),
                UserSort.TimeZone => shown.OrderBy(utcOffsetOf).ThenBy(user => user.Username, StringComparer.OrdinalIgnoreCase),
                _ => shown.OrderBy(user => user.Username, StringComparer.OrdinalIgnoreCase),
            };

            var ordered = shown.Select(user => user.Id).ToList();

            bool map = sort.Value == UserSort.WorldMap;
            userScroll.FadeTo(map ? 0 : 1, 200);
            worldMap.FadeTo(map ? 1 : 0, 200);

            if (map)
                updateWorldMap(ordered);

            if (lockPanels.Value)
                ordered = panelOrder.Where(ordered.Contains).Concat(ordered.Where(id => !panelOrder.Contains(id))).ToList();

            panelOrder = ordered;

            var existing = userPanels.ToDictionary(p => p.User!.Id);
            userPanels.RemoveAll(p => !ordered.Contains(p.User!.Id), true);

            int columns = Math.Max(1, (int)((layout.Width / u - 25) / 205));

            for (int i = 0; i < ordered.Count; i++)
            {
                int id = ordered[i];

                if (!existing.TryGetValue(id, out var panel))
                {
                    var user = onlineUsers[id];

                    if (!userStatistics.TryGetValue(id, out var statistics))
                        userStatistics[id] = statistics = new Bindable<UserStatistics?>(statisticsOf(user));

                    userPanels.Add(panel = new LegacyFooterUser
                    {
                        User = user,
                        ClickAction = ShowUserMenu,
                        Statistics = statistics,
                        Extended = true,
                        Status = userStatuses.GetValueOrDefault(id) ?? new Bindable<LegacyUserStatus?>(),
                    });
                }

                // Its user-bg sits 4 up and left of the panel's place.
                panel.Position = new Vector2(i % columns * 205 + 4, i / columns * 52 + 4) * u;
            }
        }

        // Stable's UserMap: a point where each player is (longitude x 1.54 from the middle, latitude x 1.55 from 61 down), brighter where
        // several are close together. Only players whose game says where they are (a stable player's, at login).
        private void updateWorldMap(IEnumerable<int> ids)
        {
            worldMapPoints.Clear();

            var points = new List<(Vector2 Position, int Count)>();
            float middle = layout.Width / u / 2;

            foreach (int id in ids)
            {
                if (statusOf(id) is not { HasLocation: true } status)
                    continue;

                var position = new Vector2(status.Longitude!.Value * 1.5416667f + middle, (-status.Latitude!.Value + 90) * 1.55f + 61) * u;
                int near = points.FindIndex(p => Vector2.DistanceSquared(p.Position, position) < 2 * u * u);

                if (near >= 0)
                    points[near] = (points[near].Position, points[near].Count + 1);
                else
                    points.Add((position, 1));
            }

            foreach (var (position, count) in points)
            {
                worldMapPoints.Add(new Circle
                {
                    Origin = Anchor.Centre,
                    Position = position,
                    Size = new Vector2(3),
                    Colour = new Color4(255, 85, 204, 255),
                    Alpha = Math.Min(1, 100 / 255f * Math.Min(2, 1 + 8 * count / 100f)),
                });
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

        /// <summary>Stable's pTab: <c>selection-tab</c> in its colour (white when selected, its name black), its name bold.</summary>
        private partial class Tab : OsuClickableContainer
        {
            public bool Selected { get; init; }

            public bool Alerting { get; init; }

            private readonly Color4 colour;
            private readonly Color4 alertColour;
            private readonly Sprite background;
            private readonly OsuSpriteText label;
            private SkinnableSound hover = null!;

            // A channel's name: longer than 13 cut short.
            public Tab(string name, Texture? texture, Color4 colour, Color4? alertColour = null)
                : this((LocalisableString)(name.Length > 13 ? name.Remove(13) + ".." : name), texture, colour, alertColour)
            {
            }

            public Tab(LocalisableString name, Texture? texture, Color4 colour, Color4? alertColour = null)
            {
                this.colour = colour;
                this.alertColour = alertColour ?? colour;

                // selection-tab is 143 by 24, its origin 70, 12.
                Size = new Vector2(143, 24);
                OriginPosition = new Vector2(70, 12);


                Children = new Drawable[]
                {
                    background = new Sprite
                    {
                        RelativeSizeAxes = Axes.Both,
                        Texture = texture,
                    },
                    label = new OsuSpriteText
                    {
                        Position = new Vector2(70, 12),
                        Origin = Anchor.Centre,
                        Text = name,
                        Font = M.Font(M.Text(font_size), FontWeight.Bold),
                    },
                };
            }

            private Color4 restColour => Selected ? Color4.White : Alerting ? alertColour : colour;

            [BackgroundDependencyLoader]
            private void load() => AddInternal(hover = new SkinnableSound(new SampleInfo(@"click-short")));

            protected override void LoadComplete()
            {
                base.LoadComplete();
                background.Colour = restColour;
                // The selected one's name black on white (here: Selected comes after the constructor).
                label.Colour = Selected ? Color4.Black : Color4.White;
                label.Shadow = !Selected;
            }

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

        /// <summary>
        /// A channel's tab: its name (a private chat's is the other player's); dragged, it moves to where it's dropped. Stable's pTabChat: one
        /// that can be closed (all but #osu, #multiplayer and #spectator) has <c>selection-tab-close</c> at its right end, faint while the tab's
        /// hovered and full while it is, which closes it (leaves the channel, or closes the private chat).
        /// </summary>
        private partial class ChannelTab : Tab
        {
            private readonly Channel channel;
            private readonly CloseButton? closeButton;

            public Action<Channel, Vector2>? Dropped { get; init; }

            public Action? Closed { get; init; }

            public ChannelTab(Channel channel, Texture? texture, Texture? closeTexture)
                : base(nameOf(channel), texture, tab_colour, tab_colour_alert)
            {
                this.channel = channel;

                if (closeTexture != null && channel.Name is not ("#osu" or "#multiplayer" or "#spectator"))
                {
                    // Stable's: origin (-49, 8) at the tab's own (70, 12): its top-left 119, 4 into the tab.
                    Add(closeButton = new CloseButton(closeTexture)
                    {
                        Position = new Vector2(119, 4),
                        Action = () => Closed?.Invoke(),
                    });
                }
            }

            protected override bool OnHover(HoverEvent e)
            {
                closeButton?.TabHovered(true);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                closeButton?.TabHovered(false);
                base.OnHoverLost(e);
            }

            /// <summary>Stable's close "x": 40% while its tab's hovered, full while it is; clicked, <c>click-close</c>.</summary>
            private partial class CloseButton : ClickableContainer
            {
                private readonly Sprite sprite;
                private bool tabHovered;
                private SkinnableSound sound = null!;

                public CloseButton(Texture texture)
                {
                    // 38 by 38 at @2x.
                    Size = new Vector2(19);
                    Child = sprite = new Sprite { RelativeSizeAxes = Axes.Both, Texture = texture, Alpha = 0 };
                }

                [BackgroundDependencyLoader]
                private void load() => AddInternal(sound = new SkinnableSound(new SampleInfo(@"click-close")));

                public void TabHovered(bool hovered)
                {
                    tabHovered = hovered;
                    updateAlpha();
                }

                private void updateAlpha() => sprite.Alpha = IsHovered ? 1 : tabHovered ? 0.4f : 0;

                protected override bool OnHover(HoverEvent e)
                {
                    updateAlpha();
                    return true;
                }

                protected override void OnHoverLost(HoverLostEvent e) => updateAlpha();

                protected override bool OnClick(ClickEvent e)
                {
                    sound.Play();
                    return base.OnClick(e);
                }

                // Not the tab's drag.
                protected override bool OnDragStart(DragStartEvent e) => true;
            }

            private Vector2 dragStart;

            protected override bool OnDragStart(DragStartEvent e)
            {
                if (e.Button != osuTK.Input.MouseButton.Left || Dropped == null)
                    return false;

                dragStart = Position;
                // Over the others while it's moved.
                (Parent as Container)?.ChangeChildDepth(this, -10);
                return true;
            }

            protected override void OnDrag(DragEvent e)
            {
                var parentSpace = Parent!;
                Position = dragStart + parentSpace.ToLocalSpace(e.ScreenSpaceMousePosition) - parentSpace.ToLocalSpace(e.ScreenSpaceMouseDownPosition);
            }

            protected override void OnDragEnd(DragEndEvent e) => Dropped?.Invoke(channel, Position);

            // A private chat from the server knows its player by id only (no name): the channel's own name is theirs.
            private static string nameOf(Channel channel)
            {
                if (!string.IsNullOrEmpty(channel.Name))
                    return channel.Name;

                return channel.Users.Select(u => u.Username).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? string.Empty;
            }
        }

        /// <summary>Stable's pTabAdd: the yellow "+" after the tabs, for more channels.</summary>
        private partial class AddTab : OsuClickableContainer, IHasTooltip
        {
            public LocalisableString TooltipText => StableStrings.JoinChannel;

            public AddTab(Texture? texture)
            {
                // At @2x, 96 by 48.
                Size = new Vector2(48, 24);
                OriginPosition = new Vector2(0, 12);
                Child = new Sprite { RelativeSizeAxes = Axes.Both, Texture = texture };
            }
        }

        /// <summary>
        /// Stable's channel list (its ChannelListDialog), as the content of its button dialog: "Search:" and a box at the top left, the
        /// channels down the middle as boxes 445 by 30 every 33 (#osu and #announce first, then by name), each a black box with a border
        /// and its name in pink when joined, blue when not, and "topic (N users)" after it in white. Clicking one joins (or opens) it,
        /// right-clicking a joined one leaves it; typing narrows them down, and finds players (online or not) under them, in yellow:
        /// clicking one starts a chat with them.
        /// </summary>
        private partial class ChannelPicker : Container
        {
            /// <summary>Stable's colours (its theme's pink and blue).</summary>
            private static readonly Color4 joined_colour = new Color4(236, 117, 140, 255);

            private static readonly Color4 not_joined_colour = new Color4(34, 153, 187, 255);

            private static readonly Color4 player_colour = new Color4(255, 204, 34, 255);

            private readonly FillFlowContainer<Row> rows;
            private readonly FillFlowContainer players;

            private readonly IAPIProvider api;
            private readonly Action<APIUser> startChat;

            private SearchUsersRequest? playerSearch;
            private ScheduledDelegate? pendingSearch;

            public readonly LegacyChatTextBox Search;

            public ChannelPicker(ChannelManager manager, IAPIProvider api, Action close, Action<APIUser> startChat)
            {
                this.api = api;
                this.startChat = startChat;

                RelativeSizeAxes = Axes.Both;

                Children = new Drawable[]
                {
                    // At the screen's left, as stable's title.
                    new OsuSpriteText
                    {
                        Text = StableStrings.Search,
                        Font = M.Font(M.Text(15)),
                        Position = new Vector2(95 * u - 4, 35 * u),
                        Origin = Anchor.TopRight,
                        Shadow = true,
                    },
                    new Container
                    {
                        Position = new Vector2(97, 36) * u,
                        Size = new Vector2(100, 17) * u,
                        Masking = true,
                        BorderThickness = 2,
                        BorderColour = Color4.White,
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = new Color4(40, 40, 40, 255) },
                            Search = new LegacyChatTextBox { RelativeSizeAxes = Axes.Both },
                        },
                    },
                    // The list down the middle (stable's 640 wide, centred on a wider screen).
                    new Container
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Width = 640 * u,
                        RelativeSizeAxes = Axes.Y,
                        Child = new OsuScrollContainer
                        {
                            Position = new Vector2(95, 60) * u,
                            Size = new Vector2(455, 321) * u,
                            Child = new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 3 * u),
                                Children = new Drawable[]
                                {
                                    rows = new FillFlowContainer<Row>
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 3 * u),
                                    },
                                    players = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 3 * u),
                                    },
                                },
                            },
                        },
                    },
                };

                string[] first = { @"#osu", @"#announce" };

                foreach (var channel in manager.AvailableChannels.Where(c => c.Type == ChannelType.Public)
                                               .OrderBy(c => Array.IndexOf(first, c.Name) is int i && i >= 0 ? i : first.Length)
                                               .ThenBy(c => c.Name, StringComparer.Ordinal))
                    rows.Add(new Row(channel, manager, close));

                // Typing narrows them down (the others take no room).
                Search.Current.BindValueChanged(s =>
                {
                    foreach (var row in rows)
                    {
                        bool shown = string.IsNullOrEmpty(s.NewValue) || row.Channel.Name.Contains(s.NewValue, StringComparison.OrdinalIgnoreCase);
                        row.Alpha = shown ? 1 : 0;
                    }

                    searchPlayers(s.NewValue.Trim());
                });
            }

            /// <summary>
            /// The website's player search for what's typed (a moment after the typing stops), its first ten under the channels.
            /// </summary>
            private void searchPlayers(string query)
            {
                pendingSearch?.Cancel();
                playerSearch?.Cancel();
                players.Clear();

                // A channel's name, or too short to mean a player.
                if (query.Length < 2 || query.StartsWith('#'))
                    return;

                pendingSearch = Scheduler.AddDelayed(() =>
                {
                    var request = playerSearch = new SearchUsersRequest(query);

                    request.Success += response => Schedule(() =>
                    {
                        if (request != playerSearch)
                            return;

                        var found = response.Users.Where(user => user.Id != api.LocalUser.Value.Id && user.Id > 1).Take(10).ToArray();

                        if (found.Length == 0)
                        {
                            players.Add(new OsuSpriteText
                            {
                                Text = StableStrings.NoPlayersFound,
                                Font = M.Font(M.Text(12)),
                                Margin = new MarginPadding { Left = 10 * u, Top = 4 * u },
                            });
                            return;
                        }

                        foreach (var user in found)
                            players.Add(new PlayerRow(user, () => startChat(user)));
                    });

                    api.Queue(request);
                }, 300);
            }

            protected override void Dispose(bool isDisposing)
            {
                playerSearch?.Cancel();
                base.Dispose(isDisposing);
            }

            /// <summary>A player found by the search: their name in yellow, "Start Chat" after it; clicking it does.</summary>
            private partial class PlayerRow : OsuClickableContainer
            {
                private readonly Box background;

                public PlayerRow(APIUser user, Action startChat)
                {
                    Size = new Vector2(445, 30) * u;

                    var font = M.Font(M.Text(12));

                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Masking = true,
                            CornerRadius = 4,
                            BorderThickness = 2.5f,
                            BorderColour = player_colour,
                            Child = background = new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black },
                        },
                        new TruncatingSpriteText
                        {
                            Text = user.Username,
                            Font = font,
                            Colour = player_colour,
                            Position = new Vector2(10, 15) * u,
                            Origin = Anchor.CentreLeft,
                            MaxWidth = 180 * u,
                        },
                        new OsuSpriteText
                        {
                            Text = StableStrings.StartChat,
                            Font = font,
                            Position = new Vector2(200, 15) * u,
                            Origin = Anchor.CentreLeft,
                        },
                    };

                    Action = startChat;
                }

                protected override bool OnHover(HoverEvent e)
                {
                    background.FadeColour(new Color4(40, 40, 40, 255), 100);
                    return base.OnHover(e);
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    background.FadeColour(Color4.Black, 100);
                    base.OnHoverLost(e);
                }
            }

            private partial class Row : OsuClickableContainer
            {
                public readonly Channel Channel;

                private readonly ChannelManager manager;
                private readonly Action close;
                private readonly Box background;
                private readonly Container box;
                private readonly OsuSpriteText name;

                public Row(Channel channel, ChannelManager manager, Action close)
                {
                    Channel = channel;
                    this.manager = manager;
                    this.close = close;

                    Size = new Vector2(445, 30) * u;

                    LocalisableString topic = string.IsNullOrEmpty(channel.Topic) ? StableStrings.NoDescription : channel.Topic;
                    var font = M.Font(M.Text(12));

                    Children = new Drawable[]
                    {
                        box = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Masking = true,
                            CornerRadius = 4,
                            BorderThickness = 2.5f,
                            Child = background = new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black },
                        },
                        name = new OsuSpriteText
                        {
                            Text = channel.Name,
                            Font = font,
                            Position = new Vector2(10, 15) * u,
                            Origin = Anchor.CentreLeft,
                        },
                        new TruncatingSpriteText
                        {
                            Text = StableStrings.ChannelUsers(topic, (channel.ActiveUserCount ?? 0).ToString(CultureInfo.InvariantCulture)),
                            Font = font,
                            Position = new Vector2(100, 15) * u,
                            Origin = Anchor.CentreLeft,
                            MaxWidth = 340 * u,
                        },
                    };

                    Action = join;
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();
                    updateColour();
                }

                private bool joined => manager.JoinedChannels.Contains(Channel);

                private void updateColour()
                {
                    var colour = joined ? joined_colour : not_joined_colour;
                    box.BorderColour = colour;
                    name.Colour = colour;
                }

                private void join()
                {
                    manager.CurrentChannel.Value = manager.JoinChannel(Channel);
                    close();
                }

                // Right-click: leave it (stable's).
                protected override bool OnMouseDown(MouseDownEvent e)
                {
                    if (e.Button == osuTK.Input.MouseButton.Right && joined)
                    {
                        manager.LeaveChannel(Channel);
                        updateColour();
                        return true;
                    }

                    return base.OnMouseDown(e);
                }

                protected override bool OnHover(HoverEvent e)
                {
                    background.FadeColour(new Color4(40, 40, 40, 255), 100);
                    return base.OnHover(e);
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    background.FadeColour(Color4.Black, 100);
                    base.OnHoverLost(e);
                }
            }
        }

        /// <summary>One of stable's buttons along the chat's bottom right: pink when hovered, with stable's hover click.</summary>
        private partial class LegacyChatButton : OsuClickableContainer, IHasTooltip
        {
            private readonly Sprite sprite;
            private SkinnableSound hover = null!;
            private Color4 restColour = Color4.White;

            public LocalisableString TooltipText { get; }

            public LegacyChatButton(Texture? texture, LocalisableString tooltip, Action action)
            {
                TooltipText = tooltip;
                Action = action;
                // At @2x, 178 by 50.
                Size = new Vector2(89, 25);
                Child = sprite = new Sprite { RelativeSizeAxes = Axes.Both, Texture = texture };
            }

            public void SetPicture(Texture? texture, Color4 colour)
            {
                sprite.Texture = texture;
                restColour = colour;
                sprite.Colour = IsHovered ? Color4.Pink : colour;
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
                sprite.FadeColour(restColour, 100);
                base.OnHoverLost(e);
            }
        }

        /// <summary>
        /// A message as stable's ChatLine: "12:34 name:" in the sender's colour, the message after it from at least 50 in (wrapping
        /// under itself, a line every 12); an action as "12:34 *name message" in white; links light blue.
        /// </summary>
        private partial class ChatLine : CompositeDrawable
        {
            private readonly OsuSpriteText name;
            private readonly LinkFlowContainer content;

            private readonly APIUser? sender;

            /// <summary>A click on the sender's name (stable's menu for them).</summary>
            public Action<APIUser>? NameClicked { get; init; }

            protected override bool OnClick(ClickEvent e)
            {
                if (sender == null || NameClicked == null || !name.ReceivePositionalInputAt(e.ScreenSpaceMousePosition))
                    return base.OnClick(e);

                NameClicked(sender);
                return true;
            }

            public ChatLine(Message message, APIUser localUser, Channel channel)
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                sender = message.Sender;

                string time = message.Timestamp.ToLocalTime().ToString(@"HH:mm");
                var font = M.Font(M.Text(font_size));
                float spacing = line_height / font.Size - 1;

                MessageFormatter.FormatMessage(message);

                InternalChildren = new Drawable[]
                {
                    name = new OsuSpriteText
                    {
                        Text = message.IsAction ? $"{time} *{message.Sender.Username}" : $"{time} {message.Sender.Username}:",
                        Font = font,
                        Colour = message.IsAction ? Color4.White : colourFor(message, localUser, channel),
                        Height = line_height,
                    },
                    content = new LinkFlowContainer(t => t.Font = font)
                    {
                        AutoSizeAxes = Axes.Y,
                        LineSpacing = spacing,
                        Padding = new MarginPadding { Bottom = line_height - font.Size },
                    },
                };

                content.AddLinks(message.DisplayContent, message.Links);
            }

            /// <summary>One of the chat's own lines (no time, no sender): from the left, in its colour.</summary>
            public ChatLine(LocalisableString text, Color4 colour)
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
                info = true;

                var font = M.Font(M.Text(font_size));

                InternalChildren = new Drawable[]
                {
                    name = new OsuSpriteText(),
                    content = new LinkFlowContainer(t => t.Font = font)
                    {
                        AutoSizeAxes = Axes.Y,
                        LineSpacing = line_height / font.Size - 1,
                        Padding = new MarginPadding { Bottom = line_height - font.Size },
                        Colour = colour,
                    },
                };

                content.AddText(text);
            }

            private readonly bool info;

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

                float x = info ? 0 : Math.Max(50 * u, name.DrawWidth + 4);
                content.X = x;
                content.Width = DrawWidth - x;
            }
        }

        /// <summary>The line being typed: no box, stable's font, white.</summary>
        private partial class LegacyChatTextBox : HistoryTextBox
        {
            protected override FontUsage Font => M.Font(M.Text(font_size));

            protected override bool ClearTextOnBackKey => false;

            // Stable's text starts just after the "&gt;", its caret right there.
            protected override float LeftRightPadding => 1;

            protected override Caret CreateCaret() => new StableCaret();

            /// <summary>Stable's caret: a plain white bar the line's height (11 high, 1.5 across), not the game's half-height one.</summary>
            private partial class StableCaret : Caret
            {
                public StableCaret()
                {
                    InternalChild = new Box
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(1.5f, 11) * u,
                        Colour = Color4.White,
                    };
                }

                public override void Hide() => this.FadeOut(100);

                public override void Show() => this.FadeIn(100);

                public override void DisplayAt(Vector2 position, float? selectionWidth)
                {
                    Position = position;
                    Width = selectionWidth ?? 0;
                    InternalChild.Width = selectionWidth ?? 1.5f * u;
                    InternalChild.Alpha = selectionWidth != null ? 0.5f : 1;
                }
            }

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
