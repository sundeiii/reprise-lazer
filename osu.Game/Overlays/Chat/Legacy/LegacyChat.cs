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
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Online.Metadata;
using osu.Game.Overlays.Chat.Listing;
using osu.Game.Overlays.Settings.Rendering.Stable;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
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
        private OsuScrollContainer messageScroll = null!;
        private FillFlowContainer<ChatLine> messages = null!;
        private LegacyChatTextBox textBox = null!;
        private Container ticker = null!;
        private OsuSpriteText tickerText = null!;
        private ChannelList channelList = null!;

        private Container users = null!;
        private OsuSpriteText usersStatus = null!;
        private LegacyChatTextBox userSearch = null!;
        private Container sortTabs = null!;
        private Container<LegacyFooterUser> userPanels = null!;

        private Bindable<bool> showTicker = null!;
        private Bindable<bool> autoHide = null!;

        private readonly IBindableList<Channel> joinedChannels = new BindableList<Channel>();
        private readonly Bindable<Channel?> currentChannel = new Bindable<Channel?>();
        private readonly HashSet<Channel> alerting = new HashSet<Channel>();
        private Channel? shownChannel;

        private IDisposable? presenceWatch;
        private readonly IBindableDictionary<int, UserPresence> presences = new BindableDictionary<int, UserPresence>();
        private readonly Dictionary<int, APIUser> onlineUsers = new Dictionary<int, APIUser>();
        private readonly Dictionary<int, Bindable<UserPresence?>> userPresences = new Dictionary<int, Bindable<UserPresence?>>();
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
                        new OsuScrollContainer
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
                        text("Filter:", 12, new Vector2(218, 4)).With(t => t.Origin = Anchor.TopRight),
                        text("Search:", 12, new Vector2(218, 24)).With(t => t.Origin = Anchor.TopRight),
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
                        new StableCheckboxControl("Lock Panels")
                        {
                            Origin = Anchor.CentreLeft,
                            Position = new Vector2(330, 13) * u,
                            Current = lockPanels,
                        },
                        // pDropdown: All, Friends, Country (stable's "Near" needs where they are, which isn't known here).
                        new LegacySelectBox<UserFilter>(filter, new[] { ("All", UserFilter.All), ("Friends", UserFilter.Friends), ("Country", UserFilter.Country) }, 98 * u)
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
                        tabs = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                        text(">", font_size, new Vector2(3, 465 - chat_top)),
                        textBox = new LegacyChatTextBox
                        {
                            Position = new Vector2(10, 465 - chat_top + 1) * u,
                            RelativeSizeAxes = Axes.X,
                            Width = 0.6f,
                            Height = 13 * u,
                            ReleaseFocusOnCommit = false,
                            HoldFocus = true,
                        },
                        button("overlay-hide", 30, "Hide the chat (F8)", () => RequestHide?.Invoke()),
                        button("overlay-online", 90, "Online users (Ctrl+F9)", () => SetShowingUsers(!ShowingUsers)),
                        toggle("overlay-hidemode2", "overlay-hidemode", 150, "Hide the chat while playing and bring it back after", autoHide),
                        toggle("overlay-ticker2", "overlay-ticker", 210, "Show new messages along the bottom while the chat is hidden", showTicker),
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
                channelList = new ChannelList
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Alpha = 0,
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
                updateTabs();
                ensureChannelOpen();
            }, true);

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

        private float lastWidth;

        protected override void Update()
        {
            base.Update();

            float unit = DrawHeight / layout_height;
            layout.Scale = new Vector2(unit);
            layout.Width = DrawWidth / unit;

            if (layout.Width != lastWidth)
            {
                lastWidth = layout.Width;
                updateTabs();
                Scheduler.AddOnce(layoutUsers);
            }
        }

        /// <summary>Whether the chat (or its online users) takes the mouse there, the rest of the screen left to what's under it.</summary>
        public bool TakesMouseAt(Vector2 screenSpacePosition) =>
            (ChatShown && (chat.ReceivePositionalInputAt(screenSpacePosition) || tabs.Children.Any(t => t.ReceivePositionalInputAt(screenSpacePosition))))
            || (ShowingUsers && users.ReceivePositionalInputAt(screenSpacePosition))
            || (channelList.Alpha > 0 && channelList.ReceivePositionalInputAt(screenSpacePosition));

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
            channelList.FadeOut(100);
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
                        Position = position - new Vector2(tab_width * u, 0) + new Vector2(73 - 10, 0),
                        Action = () => channelList.ToggleShown(channelManager),
                        Depth = i,
                    });
                    break;
                }

                var channel = channels[i];

                tabs.Add(new ChannelTab(channel, textures.Get(@"Stable/selection-tab@2x"))
                {
                    Position = position,
                    Selected = channel == currentChannel.Value,
                    Alerting = alerting.Contains(channel),
                    Action = () => channelManager.CurrentChannel.Value = channel,
                    // The selected one in front.
                    Depth = channel == currentChannel.Value ? -1 : i,
                });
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

            if (!ChatShown && showTicker.Value && tabChannels.Contains(channel))
                showInTicker(list[^1], channel);
        });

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

        private enum UserFilter
        {
            All,
            Friends,
            Country,
        }

        private enum UserSort
        {
            Name,
            Rank,
            Location,
        }

        private void updateSortTabs()
        {
            sortTabs.Clear();

            // Its sorting tabs (pTabCollection at 50, 60, in crimson): Name, Rank, Location. Stable's time zone and world map need where
            // players are, which isn't known here.
            var sorts = Enum.GetValues<UserSort>();

            for (int i = 0; i < sorts.Length; i++)
            {
                var s = sorts[i];

                sortTabs.Add(new Tab(s.ToString(), textures.Get(@"Stable/selection-tab@2x"), sort_tab_colour)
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

            bool connected = metadataClient?.IsConnected.Value == true;
            int[] ids = presences.Keys.ToArray();
            usersStatus.Text = connected ? $"{ids.Length:N0} Users Connected" : "Not connected";

            foreach (int id in ids)
            {
                if (!userPresences.TryGetValue(id, out var presence))
                    userPresences[id] = presence = new Bindable<UserPresence?>();

                presence.Value = presences.TryGetValue(id, out var p) ? p : null;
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

                    foreach (var user in response.Users.Where(user => presences.ContainsKey(user.Id)))
                        onlineUsers[user.Id] = user;

                    Scheduler.AddOnce(layoutUsers);
                });
                request.Failure += _ => Schedule(() => lookingUp.ExceptWith(batch));
                api.Queue(request);
            }

            foreach (int gone in onlineUsers.Keys.Where(id => !presences.ContainsKey(id)).ToArray())
            {
                onlineUsers.Remove(gone);
                userPresences.Remove(gone);
                userStatistics.Remove(gone);
            }

            Scheduler.AddOnce(layoutUsers);
        }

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
                _ => shown.OrderBy(user => user.Username, StringComparer.OrdinalIgnoreCase),
            };

            var ordered = shown.Select(user => user.Id).ToList();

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
                        Statistics = statistics,
                        Extended = true,
                        Presence = userPresences.GetValueOrDefault(id) ?? new Bindable<UserPresence?>(),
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

            public Tab(string name, Texture? texture, Color4 colour, Color4? alertColour = null)
            {
                this.colour = colour;
                this.alertColour = alertColour ?? colour;

                // selection-tab is 143 by 24, its origin 70, 12; names longer than 13 cut short.
                Size = new Vector2(143, 24);
                OriginPosition = new Vector2(70, 12);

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

        /// <summary>A channel's tab: its name (a private chat's is the other player's).</summary>
        private partial class ChannelTab : Tab
        {
            public ChannelTab(Channel channel, Texture? texture)
                : base(nameOf(channel), texture, tab_colour, tab_colour_alert)
            {
            }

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
            public LocalisableString TooltipText => "Join a channel";

            public AddTab(Texture? texture)
            {
                // At @2x, 96 by 48.
                Size = new Vector2(48, 24);
                OriginPosition = new Vector2(0, 12);
                Child = new Sprite { RelativeSizeAxes = Axes.Both, Texture = texture };
            }
        }

        /// <summary>The channels there are to join (stable's channel list): click one to join it.</summary>
        private partial class ChannelList : CompositeDrawable
        {
            private readonly FillFlowContainer list;

            public ChannelList()
            {
                Size = new Vector2(300, 220) * u;
                Masking = true;
                BorderThickness = 2;
                BorderColour = new Color4(255, 255, 255, 140);

                InternalChildren = new Drawable[]
                {
                    new InputBlockingBox { RelativeSizeAxes = Axes.Both, Colour = new Color4(0, 0, 0, 230) },
                    new OsuSpriteText { Text = "Channels", Font = M.Font(M.Text(16)), Position = new Vector2(6, 3) * u, Shadow = true },
                    new OsuScrollContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Top = 24 * u, Left = 6 * u, Right = 6 * u, Bottom = 4 * u },
                        Child = list = new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                        },
                    },
                };
            }

            public void ToggleShown(ChannelManager manager)
            {
                if (Alpha > 0)
                {
                    this.FadeOut(100);
                    return;
                }

                list.Clear();

                foreach (var channel in manager.AvailableChannels.Where(c => c.Type == ChannelType.Public).OrderBy(c => c.Name))
                {
                    bool joined = manager.JoinedChannels.Contains(channel);

                    list.Add(new OsuClickableContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Action = () =>
                        {
                            manager.CurrentChannel.Value = manager.JoinChannel(channel);
                            this.FadeOut(100);
                        },
                        Child = new OsuTextFlowContainer(t => t.Font = M.Font(M.Text(font_size)))
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Colour = joined ? new Color4(255, 240, 154, 255) : Color4.White,
                            Text = $"{channel.Name}  {channel.Topic}",
                        },
                    });
                }

                this.FadeIn(100);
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

            public ChatLine(Message message, APIUser localUser, Channel channel)
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;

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
