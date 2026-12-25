// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Newtonsoft.Json;
using osu.Game.Skinning.Select;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Testing;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Overlays;
using osu.Game.Overlays.Chat.Legacy;
using osu.Game.Overlays.Chat.Listing;
using osu.Game.Skinning;
using osu.Game.Tests.Resources;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Online
{
    /// <summary>Reprise: osu!stable's chat in place of the game's (<see cref="OsuSetting.StableChat"/>) and its online users (Ctrl+F8).</summary>
    public partial class TestSceneLegacyChat : OsuManualInputManagerTestScene
    {
        private ChatOverlay chatOverlay = null!;
        private ChannelManager channelManager = null!;

        [Resolved]
        private OsuConfigManager config { get; set; } = null!;

        [Resolved]
        private SkinManager skins { get; set; } = null!;

        private readonly APIUser sender = new APIUser { Username = "peppy", Id = 2 };

        private Channel osuChannel = null!;
        private Channel lobbyChannel = null!;
        private Channel englishChannel = null!;
        private Channel[] serverChannels = Array.Empty<Channel>();

        private LegacyChat legacy => chatOverlay.ChildrenOfType<LegacyChat>().Single();

        [SetUpSteps]
        public void SetUpSteps()
        {
            AddStep("channels", () =>
            {
                serverChannels = Array.Empty<Channel>();
                osuChannel = new Channel { Id = 1, Name = "#osu", Type = ChannelType.Public };
                lobbyChannel = new Channel { Id = 2, Name = "#lobby", Type = ChannelType.Public };
                englishChannel = new Channel { Id = 5, Name = "#english", Type = ChannelType.Public, Topic = "English-speaking chat.", ActiveUserCount = 7 };
            });

            AddStep("requests", () => ((DummyAPIAccess)API).HandleRequest = req =>
            {
                switch (req)
                {
                    case JoinChannelRequest join:
                        join.TriggerSuccess();
                        return true;

                    case ListChannelsRequest list:
                        list.TriggerSuccess(new List<Channel> { osuChannel, lobbyChannel, englishChannel });
                        return true;

                    // Reprise: a stable player, from the game server through the website (the game's presence has none).
                    case GetGamePlayersRequest gamePlayers:
                        gamePlayers.TriggerSuccess(new GetGamePlayersRequest.Response
                        {
                            Connected = 3442,
                            Stable = new List<GetGamePlayersRequest.StablePlayer>
                            {
                                new GetGamePlayersRequest.StablePlayer
                                {
                                    UserId = 60, Username = "Cole Cassidy", Action = 2, ActionInfo = "3OH!3 - My First Kiss [Hard]", Mode = 0,
                                    UtcOffset = -5, Latitude = 40.7f, Longitude = -74f,
                                },
                            },
                        });
                        return true;

                    case GetUsersRequest getUsers:
                        getUsers.TriggerSuccess(new GetUsersResponse
                        {
                            Users = getUsers.UserIds.Select(id => new APIUser { Id = id, Username = id == 60 ? "Cole Cassidy" : $"player {id}" }).ToList(),
                        });
                        return true;

                    // The website's player search: one player, not online.
                    case SearchUsersRequest search:
                        search.TriggerSuccess(JsonConvert.DeserializeObject<SearchUsersResponse>(
                            search.Query.StartsWith("off", StringComparison.Ordinal)
                                ? @"{""total"":1,""user"":{""data"":[{""id"":77,""username"":""offline friend"",""is_online"":false}]}}"
                                : @"{""total"":0,""user"":{""data"":[]}}")!);
                        return true;

                    // The channels the player's in, told by the server at login (joined with no messages asked for).
                    case GetUpdatesRequest updates:
                        updates.TriggerSuccess(new GetUpdatesResponse { Presence = serverChannels.ToList(), Messages = new List<Message>() });
                        return true;

                    case GetMessagesRequest getMessages when getMessages.Channel.Id == englishChannel.Id:
                        getMessages.TriggerSuccess(new List<Message>
                        {
                            new Message(TestResources.GetNextTestID()) { ChannelId = englishChannel.Id, Content = "from before", Sender = sender, Timestamp = DateTimeOffset.Now.AddHours(-1) },
                        });
                        return true;

                    case GetMessagesRequest getMessages:
                        getMessages.TriggerSuccess(new List<Message>
                        {
                            new Message(TestResources.GetNextTestID()) { ChannelId = 1, Content = "welcome to osu!", Sender = sender, Timestamp = DateTimeOffset.Now },
                        });
                        return true;

                    case PostMessageRequest post:
                        post.TriggerSuccess(new Message(TestResources.GetNextTestID())
                        {
                            Content = post.Message.Content,
                            ChannelId = post.Message.ChannelId,
                            Sender = post.Message.Sender,
                            Timestamp = DateTimeOffset.Now,
                        });
                        return true;
                }

                return false;
            });

            AddStep("legacy skin, stable chat", () =>
            {
                skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo;
                config.SetValue(OsuSetting.StableChat, true);
            });

            AddStep("chat", () =>
            {
                Child = new DependencyProvidingContainer
                {
                    RelativeSizeAxes = Axes.Both,
                    CachedDependencies = new (Type, object)[] { (typeof(ChannelManager), channelManager = new ChannelManager(API)) },
                    Children = new Drawable[] { channelManager, chatOverlay = new ChatOverlay() },
                };
            });

            AddStep("join channels", () =>
            {
                channelManager.JoinChannel(osuChannel);
                channelManager.JoinChannel(lobbyChannel);
                channelManager.CurrentChannel.Value = osuChannel;
            });
        }

        [Test]
        public void TestStableChat()
        {
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("stable's chat", () => legacy.Alpha == 1 && legacy.IsPresent);
            AddUntilStep("its tabs", () => text("#osu") && text("#lobby"));
            // (Their words each a piece of text, wrapping as a message does.)
            AddUntilStep("stable's join lines", () => text("Connecting...") && text("Attempting") && text("osu!Bancho,")
                                                      && text($"{API.LocalUser.Value.Username.Split(' ')[^1]}!") && text("Joined") && text("#osu!"));
            AddUntilStep("the message, with its time and sender", () => text($"{DateTimeOffset.Now.ToLocalTime():HH:mm} peppy:") && text("welcome"));

            AddStep("type and send", () =>
            {
                // The line being typed has the keyboard as soon as the chat's out.
                ((osu.Framework.Graphics.UserInterface.TextBox)InputManager.FocusedDrawable).Text = "hi";
                InputManager.Key(Key.Enter);
            });
            AddUntilStep("sent", () => osuChannel.Messages.Any(m => m.Content == "hi"));
            AddUntilStep("shown", () => text("hi"));

            AddStep("online users", () => chatOverlay.ToggleStableOnlineUsers());
            AddAssert("above the chat", () => legacy.ShowingUsers && text("osu!Bancho"));
            AddStep("and away again", () => chatOverlay.ToggleStableOnlineUsers());
            AddAssert("gone", () => !legacy.ShowingUsers);

            AddStep("hide", () => chatOverlay.Hide());
            // It stays on the screen (for its ticker), its own parts gone.
            AddUntilStep("chat hidden", () => !legacy.ChatShown);
        }

        // A tab's messages are there before it's opened, without its tab or a notification saying they're new.
        [Test]
        public void TestMessagesLoadedAhead()
        {
            AddStep("the server has the player in #english", () => serverChannels = new[] { englishChannel });
            AddUntilStep("joined", () => channelManager.JoinedChannels.Any(c => c.Name == "#english"));
            // The chat never opened.
            AddUntilStep("its messages loaded", () => english().MessagesLoaded && english().Messages.Any(m => m.Content == "from before"));
            AddAssert("not opened", () => !legacy.ChatShown && channelManager.CurrentChannel.Value != english());
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("its tab", () => text("#english"));
            AddAssert("not marked as new", () => !alerting());
            AddStep("a new message", () => english().AddNewMessages(new Message(2000000000) { ChannelId = englishChannel.Id, Content = "new", Sender = sender, Timestamp = DateTimeOffset.Now }));
            AddUntilStep("marked as new", alerting);

            Channel english() => channelManager.JoinedChannels.Single(c => c.Name == "#english");
            bool alerting() => (bool)tab("#english").GetType().GetProperty("Alerting")!.GetValue(tab("#english"))!;
        }

        // A message that came before the channel was opened, then the history (it was drawn under the newer one).
        [Test]
        public void TestHistoryAfterNewerMessage()
        {
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("#osu loaded", () => osuChannel.MessagesLoaded);
            AddStep("a new message", () => osuChannel.AddNewMessages(message(2000000000, "newest", 0)));
            AddUntilStep("shown", () => text("newest"));
            AddStep("its history", () => osuChannel.AddNewMessages(Enumerable.Range(0, 60).Select(i => message(1900000000 + i, $"old{i}", i - 100)).ToArray()));
            AddUntilStep("all shown", () => Enumerable.Range(0, 60).All(i => y($"old{i}") != null));
            AddAssert("in order", () => Enumerable.Range(0, 59).All(i => y($"old{i}") < y($"old{i + 1}")) && y("old59") < y("newest"));
            AddAssert("once each", () => legacy.ChildrenOfType<OsuSpriteText>().Count(t => t.Shown().Trim() == "newest") == 1);
            AddStep("another", () => osuChannel.AddNewMessages(message(2000000001, "after", 1)));
            AddUntilStep("at the end", () => y("after") > y("newest"));

            float? y(string content) => legacy.ChildrenOfType<OsuSpriteText>().FirstOrDefault(t => t.Shown().Trim() == content)?.ScreenSpaceDrawQuad.TopLeft.Y;
        }

        // How long the game's held up as a full channel opens.
        [Test]
        public void TestOpenFullChannel()
        {
            double took = 0;

            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("#lobby loaded", () => lobbyChannel.MessagesLoaded);
            AddStep("300 messages in #lobby", () => lobbyChannel.AddNewMessages(Enumerable.Range(0, Channel.MAX_HISTORY).Select(i =>
            {
                var m = message(2000000000 + i, $"player achieved rank #1 on Artist - Some Song Title [Difficulty {i}] (osu!) https://osu.reprise.pw/b/{i}", i - 400);
                m.ChannelId = lobbyChannel.Id;
                return m;
            }).ToArray()));
            AddStep("open it", () =>
            {
                var time = System.Diagnostics.Stopwatch.StartNew();
                channelManager.CurrentChannel.Value = lobbyChannel;
                took = time.Elapsed.TotalMilliseconds;
                Console.WriteLine($"Opened in {took:N1} ms");
            });
            AddUntilStep("the newest shown", () => text("299]"));
            AddUntilStep("the oldest too", () => text("0]"));
        }

        private Message message(long id, string content, int seconds) => new Message(id)
        {
            ChannelId = osuChannel.Id, Content = content, Sender = sender, Timestamp = DateTimeOffset.Now.AddSeconds(seconds),
        };

        // A private chat from the server knows its player by id only: its tab is named as the channel is. Stable's chat always has a
        // channel open (the game's may have none, or its channel list).
        [Test]
        public void TestPrivateChatTabAndOpenChannel()
        {
            AddStep("a private chat from the server", () => channelManager.JoinChannel(new Channel
            {
                Id = 3, Name = "BanchoBot", Type = ChannelType.PM, Users = { new APIUser { Id = 3 } },
            }));
            AddStep("the game's channel list open", () => channelManager.CurrentChannel.Value = new ChannelListing.ChannelListingChannel());
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("its tab named", () => text("BanchoBot"));
            AddUntilStep("#osu open", () => channelManager.CurrentChannel.Value == osuChannel);
        }

        // Stable's close "x" at a tab's right end: #lobby (as any but #osu, #multiplayer and #spectator) closed by it, left; #osu has none.
        [Test]
        public void TestCloseTab()
        {
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("#lobby's tab", () => closeButtons().Count() == 1);
            AddAssert("#osu has none", () => closeButtons().Single().FindClosestParent<OsuClickableContainer>()!.ChildrenOfType<OsuSpriteText>().Any(t => t.Shown() == "#lobby"));
            AddStep("click #lobby's x", () =>
            {
                InputManager.MoveMouseTo(closeButtons().Single());
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("#lobby left", () => !channelManager.JoinedChannels.Contains(lobbyChannel));
            AddUntilStep("its tab gone", () => !text("#lobby"));
            AddAssert("#osu still there", () => channelManager.JoinedChannels.Contains(osuChannel));

            IEnumerable<Drawable> closeButtons() => legacy.ChildrenOfType<Drawable>().Where(d => d.GetType().Name == "CloseButton");
        }

        // Stable's channel list: its dialog over the screen, the channels with topic and users; one clicked is joined and open, the
        // dialog gone.
        [Test]
        public void TestChannelPicker()
        {
            AddStep("show", () => chatOverlay.Show());
            AddStep("the channels known", () => (channelManager.AvailableChannels as BindableList<Channel>)?.AddRange(new[] { osuChannel, lobbyChannel, englishChannel }));
            AddStep("the + tab", () =>
            {
                InputManager.MoveMouseTo(legacy.ChildrenOfType<OsuClickableContainer>().Single(t => t.GetType().Name == "AddTab"));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("stable's channel list", () => text("Select") && text("#english") && text("English-speaking chat. (7 users)"));
            AddStep("click #english", () =>
            {
                InputManager.MoveMouseTo(legacy.ChildrenOfType<LegacyButtonDialog>().Single().ChildrenOfType<OsuSpriteText>().First(t => t.Shown() == "#english"));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("joined and open", () => channelManager.CurrentChannel.Value?.Name == "#english");
            AddUntilStep("the list gone", () => !legacy.ChildrenOfType<LegacyButtonDialog>().Any());
        }

        // Typing in the + list finds players too (online or not); clicking one starts a chat with them.
        [Test]
        public void TestStartChatFromChannelPicker()
        {
            AddStep("show", () => chatOverlay.Show());
            AddStep("the + tab", () =>
            {
                InputManager.MoveMouseTo(legacy.ChildrenOfType<OsuClickableContainer>().Single(t => t.GetType().Name == "AddTab"));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("the list", () => legacy.ChildrenOfType<LegacyButtonDialog>().Any());
            AddStep("type a name nobody has", () => legacy.ChildrenOfType<LegacyButtonDialog>().Single().ChildrenOfType<TextBox>().First().Text = "nobody");
            AddUntilStep("no players found", () => text("No players found."));
            AddStep("type a name", () => legacy.ChildrenOfType<LegacyButtonDialog>().Single().ChildrenOfType<TextBox>().First().Text = "offline");
            AddUntilStep("the player", () => text("offline friend") && !text("No players found."));
            AddStep("click them", () =>
            {
                InputManager.MoveMouseTo(legacy.ChildrenOfType<LegacyButtonDialog>().Single().ChildrenOfType<OsuSpriteText>().First(t => t.Shown() == "offline friend"));
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("a chat with them, open", () => channelManager.CurrentChannel.Value is { Type: ChannelType.PM } pm && pm.Users.Any(u => u.Id == 77));
            AddUntilStep("the list gone", () => !legacy.ChildrenOfType<LegacyButtonDialog>().Any());
        }

        // A tab dragged elsewhere goes there (the order kept).
        [Test]
        public void TestReorderTabs()
        {
            AddStep("no order yet", () => config.SetValue(OsuSetting.StableChatTabOrder, string.Empty));
            AddStep("show", () => chatOverlay.Show());
            AddUntilStep("#osu first", () => tabX("#osu") < tabX("#lobby"));
            AddStep("drag #lobby before #osu", () =>
            {
                InputManager.MoveMouseTo(tab("#lobby"));
                InputManager.PressButton(MouseButton.Left);
                InputManager.MoveMouseTo(tab("#osu").ScreenSpaceDrawQuad.Centre - new osuTK.Vector2(tab("#osu").ScreenSpaceDrawQuad.Width / 3, 0));
                InputManager.ReleaseButton(MouseButton.Left);
            });
            AddUntilStep("#lobby first", () => tabX("#lobby") < tabX("#osu"));
            AddAssert("kept", () => config.Get<string>(OsuSetting.StableChatTabOrder).StartsWith("#lobby", StringComparison.Ordinal));
            AddStep("no order", () => config.SetValue(OsuSetting.StableChatTabOrder, string.Empty));
        }

        private Drawable tab(string name) => legacy.ChildrenOfType<OsuClickableContainer>()
                                                   .First(t => t.GetType().Name == "ChannelTab" && t.ChildrenOfType<OsuSpriteText>().Any(s => s.Shown() == name));

        private float tabX(string name) => tab(name).ScreenSpaceDrawQuad.Centre.X;

        // Stable's ticker: while the chat's hidden, a new message shows along the bottom for a few seconds (only when it's turned on).
        [Test]
        public void TestTicker()
        {
            AddStep("ticker off", () => config.SetValue(OsuSetting.StableChatTicker, false));
            AddStep("show then hide", () =>
            {
                chatOverlay.Show();
                chatOverlay.Hide();
            });
            AddUntilStep("hidden", () => !legacy.ChatShown);

            AddStep("a message", () => osuChannel.AddNewMessages(new Message(TestResources.GetNextTestID())
            {
                Content = "quiet", ChannelId = osuChannel.Id, Sender = new APIUser { Id = 2, Username = "peppy" }, Timestamp = DateTimeOffset.Now,
            }));
            AddWaitStep("wait", 3);
            AddAssert("not shown", () => !text("peppy: quiet"));

            AddStep("ticker on", () => config.SetValue(OsuSetting.StableChatTicker, true));
            AddStep("another", () => osuChannel.AddNewMessages(new Message(TestResources.GetNextTestID())
            {
                Content = "hello there", ChannelId = osuChannel.Id, Sender = new APIUser { Id = 2, Username = "peppy" }, Timestamp = DateTimeOffset.Now,
            }));
            AddUntilStep("along the bottom", () => text("peppy: hello there"));
            AddStep("ticker off", () => config.SetValue(OsuSetting.StableChatTicker, false));
        }

        [Test]
        public void TestOnlineUsersWithTheGamesChat()
        {
            AddStep("the game's chat", () => config.SetValue(OsuSetting.StableChat, false));
            AddStep("online users (Ctrl+F8)", () => chatOverlay.ToggleStableOnlineUsers());
            AddUntilStep("stable's chat with them", () => legacy.Alpha == 1 && legacy.ShowingUsers);
            AddStep("hide", () => chatOverlay.Hide());
            AddUntilStep("back to the game's", () => !chatOverlay.IsPresent && legacy.Alpha == 0);
        }

        [Test]
        public void TestStablePlayersInOnlineUsers()
        {
            AddStep("show", () => chatOverlay.Show());
            AddStep("online users", () => chatOverlay.ToggleStableOnlineUsers());
            AddUntilStep("everyone in the game counted", () => text("3,442 Users Connected"));
            AddUntilStep("the stable player's panel", () => legacy.ChildrenOfType<LegacyFooterUser>().Any(p => p.User?.Id == 60));
            AddAssert("playing, in stable's colour", () =>
                legacy.ChildrenOfType<LegacyFooterUser>().Single(p => p.User?.Id == 60).Status?.Value is { Action: LegacyUserStatus.PLAYING, UtcOffset: -5 });

            AddStep("world map", () => legacy.ChildrenOfType<OsuSpriteText>().First(t => t.Shown() == "World Map").FindClosestParent<osu.Framework.Graphics.Containers.ClickableContainer>()!.TriggerClick());
            AddUntilStep("a point where they are", () => legacy.ChildrenOfType<osu.Framework.Graphics.Shapes.Circle>().Any(c => c.IsPresent));
        }

        private bool text(string content) => legacy.ChildrenOfType<OsuSpriteText>().Any(t => t.Shown().Trim() == content && t.IsPresent);

        protected override void Dispose(bool isDisposing)
        {
            config?.SetValue(OsuSetting.StableChat, false);
            base.Dispose(isDisposing);
        }
    }
}
