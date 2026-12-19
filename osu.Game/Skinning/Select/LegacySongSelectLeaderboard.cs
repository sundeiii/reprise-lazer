// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Localisation;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Select;
using osu.Game.Users.Drawables;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Skinning.Select
{
    /// <summary>
    /// The rankings osu!stable's song select can show.
    /// </summary>
    public enum LegacyRankingType
    {
        Local,
        Country,
        Global,
        SelectedMods,
        Friends,
    }

    /// <summary>
    /// osu!stable's song select leaderboard on the left: the ranking choice, the scores (scrolling) and, for online rankings,
    /// the player's best at the bottom.
    /// </summary>
    /// <remarks>
    /// Laid out like stable's (its 640x480 positions times 1.6, in the 1024x768 layout).
    /// </remarks>
    public partial class LegacySongSelectLeaderboard : CompositeDrawable
    {
        private const float row_spacing = 33 * 1.6f;

        // Stable's choices, in its order.
        private static readonly (LocalisableString Text, LegacyRankingType Value)[] ranking_choices =
        {
            (StableStrings.LocalRanking, LegacyRankingType.Local),
            (StableStrings.CountryRanking, LegacyRankingType.Country),
            (StableStrings.GlobalRanking, LegacyRankingType.Global),
            (StableStrings.GlobalRankingSelectedMods, LegacyRankingType.SelectedMods),
            (StableStrings.FriendRanking, LegacyRankingType.Friends),
        };

        /// <summary>
        /// The ranking choice box and the skin's "rank-forum" button beside it, to go above everything else
        /// (like stable's, above the skin's footer art; song select's top would take their clicks otherwise).
        /// </summary>
        public readonly Container Controls;

        public readonly Bindable<LegacyRankingType> RankingType = new Bindable<LegacyRankingType>();

        [Resolved]
        private LeaderboardManager leaderboardManager { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved]
        private ISkinSource skin { get; set; } = null!;

        [Resolved]
        private OsuGame? game { get; set; }

        // Reprise: stable's own pictures (when the skin has none), and updating an outdated map from its "update" picture.
        [Resolved]
        private TextureStore textures { get; set; } = null!;

        [Resolved]
        private BeatmapModelDownloader? beatmapDownloader { get; set; }

        private Bindable<bool> preferNoVideo = null!;

        // Stable's (SongSelection's loadingSpinner): white, at (118, 200), while the scores are fetched.
        private osu.Game.Screens.Play.LegacyLoadingSpinner loadingSpinner = null!;

        private readonly IBindable<LeaderboardScores?> scores = new Bindable<LeaderboardScores?>();

        private Bindable<BeatmapDetailTab> configTab = null!;
        private Bindable<bool> configModsFilter = null!;
        private Bindable<ScoringMode> scoringMode = null!;

        private OsuSpriteText selectedModsText = null!;
        private OsuSpriteText scoreMultiplierText = null!;

        // Stable's names for the mods, in its order (others after, by acronym).
        private static readonly (string Acronym, string Name)[] stable_mod_names =
        {
            ("CN", "Cinema"), ("AT", "Auto"), ("TP", "TargetPractice"), ("SO", "SpunOut"), ("EZ", "Easy"), ("NF", "NoFail"), ("HD", "Hidden"),
            ("FI", "FadeIn"), ("HR", "HardRock"), ("PF", "Perfect"), ("SD", "SuddenDeath"), ("NC", "Nightcore"), ("DT", "DoubleTime"),
            ("HT", "HalfTime"), ("FL", "Flashlight"), ("RX", "Relax"), ("AP", "AutoPilot"), ("RD", "Random"), ("DS", "Co-op"), ("MR", "Mirror"),
        };

        private OsuScrollContainer scroll = null!;
        private Container<LegacyLeaderboardRow> rows = null!;
        private Container personalBest = null!;
        private Container message = null!;

        private LeaderboardCriteria? requested;
        private ScheduledDelegate? pendingFetch;
        private bool fetchedOnce;

        public LegacySongSelectLeaderboard()
        {
            RelativeSizeAxes = Axes.Both;

            Controls = new Container
            {
                RelativeSizeAxes = Axes.Both,
            };
        }

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config, ISkinSource skin)
        {
            preferNoVideo = config.GetBindable<bool>(OsuSetting.PreferNoVideo);

            // Stable 2015's has a blue border and size 14.
            Controls.Add(new LegacySelectBox<LegacyRankingType>(RankingType, ranking_choices, 190 * 1.6f)
            {
                Position = new Vector2(5, 73.5f) * 1.6f,
                // Stable's rounded box (2015's and the later one's alike).
                Stable2015 = true,
                BorderColour2015 = new Color4(31, 184, 255, 180),
                TextSize2015 = 14,
            });

            configTab = config.GetBindable<BeatmapDetailTab>(OsuSetting.BeatmapDetailTab);
            configModsFilter = config.GetBindable<bool>(OsuSetting.BeatmapDetailModsFilter);
            scoringMode = config.GetBindable<ScoringMode>(OsuSetting.ScoreDisplayMode);

            // Song select's own leaderboard keeps its choice in these; this one shares it.
            RankingType.Value = configTab.Value switch
            {
                BeatmapDetailTab.Local => LegacyRankingType.Local,
                BeatmapDetailTab.Country => LegacyRankingType.Country,
                BeatmapDetailTab.Friends => LegacyRankingType.Friends,
                _ => configModsFilter.Value ? LegacyRankingType.SelectedMods : LegacyRankingType.Global,
            };

            // Stable's link to the beatmap's page, beside the ranking choice (only when the skin has one).
            var forumTexture = skin.GetTexture(@"rank-forum");

            if (forumTexture != null)
                Controls.Add(new ForumButton(forumTexture, showBeatmapPage) { Position = new Vector2(214, 81) * 1.6f });

            InternalChildren = new Drawable[]
            {
                // Stable's: the selected mods written out, faint, low on the left (60,397 in its 640x480), under the scores: its 30pt regular
                // text (not bold) at half white, with its dark border round the letters.
                selectedModsText = new OsuSpriteText
                {
                    Position = new Vector2(60, 397) * 1.6f,
                    Font = StableFont.Like(OsuFont.GetFont(size: 48, weight: FontWeight.Regular)),
                    Colour = new Color4(255, 255, 255, 128),
                    Shadow = true,
                    ShadowColour = Color4.Black.Opacity(0.6f),
                    ShadowOffset = new Vector2(0, 0.04f),
                },
                // Not stable's: the mods' score multiplier under them (stable shows it only in its mod selection).
                scoreMultiplierText = new OsuSpriteText
                {
                    Position = new Vector2(60, 397) * 1.6f + new Vector2(2, 56),
                    Font = StableFont.Like(OsuFont.GetFont(size: 22, weight: FontWeight.Bold)),
                    Colour = new Color4(255, 255, 255, 128),
                },
                // Stable's: from 92 down (its 640x480), 290 by 267. Measured against stable: the rows start 5 in.
                scroll = new OsuScrollContainer
                {
                    Position = new Vector2(5, 92 * 1.6f),
                    Size = new Vector2(290, 267) * 1.6f,
                    ScrollbarVisible = false,
                    // Not a flow: the rows slide in from the side.
                    Child = rows = new Container<LegacyLeaderboardRow>
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Padding = new MarginPadding { Top = 4 * 1.6f },
                    },
                },
                personalBest = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                },
                message = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                },
                // After the children are set (set before, it was removed with them and never seen).
                loadingSpinner = new osu.Game.Screens.Play.LegacyLoadingSpinner(Color4.White)
                {
                    Anchor = Anchor.TopLeft,
                    ScaleWithParent = false,
                    Position = new Vector2(118, 200) * 1.6f,
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            scores.BindTo(leaderboardManager.Scores);
            scores.BindValueChanged(_ => Schedule(showScores));

            RankingType.BindValueChanged(t =>
            {
                configTab.Value = t.NewValue switch
                {
                    LegacyRankingType.Local => BeatmapDetailTab.Local,
                    LegacyRankingType.Country => BeatmapDetailTab.Country,
                    LegacyRankingType.Friends => BeatmapDetailTab.Friends,
                    _ => BeatmapDetailTab.Global,
                };
                configModsFilter.Value = t.NewValue == LegacyRankingType.SelectedMods;

                Refetch();
            });

            // The multiplier depends on the map and its ruleset too.
            beatmap.BindValueChanged(_ =>
            {
                showSelectedMods(mods.Value);
                Refetch();
            });
            ruleset.BindValueChanged(_ =>
            {
                showSelectedMods(mods.Value);
                Refetch();
            });
            mods.BindValueChanged(m =>
            {
                showSelectedMods(m.NewValue);

                if (RankingType.Value == LegacyRankingType.SelectedMods)
                    Refetch();
            });
            showSelectedMods(mods.Value);
            scoringMode.BindValueChanged(_ => showScores());

            Refetch();
        }

        private void showSelectedMods(IReadOnlyList<Mod> selected)
        {
            selectedModsText.Text = stableModNames(selected);
            scoreMultiplierText.Text = selected.Count == 0
                ? default
                : LegacyModSelect.ScoreMultiplierText(ruleset.Value, beatmap.Value.BeatmapInfo, selected);
        }

        private void showBeatmapPage()
        {
            int id = beatmap.Value.BeatmapInfo.OnlineID;

            if (id > 0)
                game?.ShowBeatmap(id);
        }

        // Stable's: "Hidden,DoubleTime" (Nightcore without its Double Time, Perfect without its Sudden Death).
        private static string stableModNames(IReadOnlyList<Mod> selected)
        {
            var acronyms = selected.Select(m => m.Acronym).ToHashSet();

            if (acronyms.Contains("NC"))
                acronyms.Remove("DT");
            if (acronyms.Contains("PF"))
                acronyms.Remove("SD");

            var names = stable_mod_names.Where(n => acronyms.Remove(n.Acronym)).Select(n => n.Name)
                                        .Concat(acronyms.OrderBy(a => a));

            return string.Join(",", names);
        }

        /// <summary>
        /// Gets the scores again (after a play, for one).
        /// </summary>
        public void Refetch()
        {
            pendingFetch?.Cancel();
            requested = null;
            clear();
            loadingSpinner.FadeOut(80);

            if (beatmap.IsDefault || beatmap.Value is DummyWorkingBeatmap)
                return;

            loadingSpinner.ShowNow();

            var scope = RankingType.Value switch
            {
                LegacyRankingType.Local => BeatmapLeaderboardScope.Local,
                LegacyRankingType.Country => BeatmapLeaderboardScope.Country,
                LegacyRankingType.Friends => BeatmapLeaderboardScope.Friend,
                _ => BeatmapLeaderboardScope.Global,
            };

            // Online lookups wait for the selection to settle, like song select's own leaderboard.
            pendingFetch = Scheduler.AddDelayed(() =>
            {
                var criteria = new LeaderboardCriteria(beatmap.Value.BeatmapInfo, ruleset.Value ?? beatmap.Value.BeatmapInfo.Ruleset, scope,
                    RankingType.Value == LegacyRankingType.SelectedMods ? mods.Value.ToArray() : null);

                requested = criteria;
                leaderboardManager.FetchWithCriteria(criteria, forceRefresh: true);
            }, fetchedOnce && scope != BeatmapLeaderboardScope.Local ? 300 : 0);

            fetchedOnce = true;
        }

        private void clear()
        {
            rows.Clear();
            personalBest.Clear();
            personalBestRow = null;
            stablePlaceRequest?.Cancel();
            stablePlaceRequest = null;
            message.Clear();
        }

        private void showScores()
        {
            var result = scores.Value;

            // Only what this asked for (song select's own leaderboard asks the same manager).
            if (result == null || requested == null || leaderboardManager.CurrentCriteria != requested)
                return;

            clear();
            loadingSpinner.ClearTransforms();
            loadingSpinner.FadeOut(80);

            // Stable's: a map with a newer version on the server shows only its "update" picture (clicked, the map's updated).
            var set = beatmap.Value.BeatmapSetInfo;

            if (set != null && set.OnlineID > 0 && !set.AllBeatmapsUpToDate && beatmapDownloader != null)
            {
                showPicture(@"selection-update", () => beatmapDownloader.DownloadAsUpdate(set));
                return;
            }

            if (result.FailState is LeaderboardFailState.BeatmapUnavailable)
            {
                // Stable's: the map's status instead of scores ("Latest pending version" for pending, WIP and graveyarded maps).
                showPicture(beatmap.Value.BeatmapInfo.Status switch
                {
                    BeatmapOnlineStatus.Pending or BeatmapOnlineStatus.WIP or BeatmapOnlineStatus.Graveyard => @"selection-notranked",
                    BeatmapOnlineStatus.None or BeatmapOnlineStatus.LocallyModified => @"selection-notsubmitted",
                    _ => @"selection-unknown",
                });
                return;
            }

            if (result.FailState != null)
            {
                showMessage(result.FailState.Value);
                return;
            }

            // In stable's scorings, ranked by the score shown (as stable's): the server ranks by lazer's, and the two disagree (osu!'s plays
            // mixed in, lazer plays' ScoreV1 estimated), so the board looked shuffled.
            var top = scoringMode.Value is ScoringMode.ScoreV1 or ScoringMode.ScoreV2
                ? result.TopScores.OrderByDescending(s => s.GetDisplayScore(scoringMode.Value)).ToList()
                : result.TopScores.ToList();

            if (top.Count == 0)
            {
                showNoRecords();
                return;
            }

            long[] displayScores = top.Select(s => s.GetDisplayScore(scoringMode.Value)).ToArray();
            bool stableScoring = scoringMode.Value is ScoringMode.ScoreV1 or ScoringMode.ScoreV2;

            for (int i = 0; i < top.Count; i++)
            {
                long next = i < top.Count - 1 ? displayScores[i + 1] : displayScores[i];

                // Stable shows avatars on online rankings only.
                var row = new LegacyLeaderboardRow(top[i], displayScores[i], i + 1, displayScores[i] - next, top[i].User.Username,
                    showAvatar: requested.Scope != BeatmapLeaderboardScope.Local, withoutClassic: stableScoring)
                {
                    Y = i * row_spacing,
                };
                rows.Add(row);
                row.AnimateIn(i * 50);
            }

            scroll.ScrollToStart(false);

            if (requested.Scope != BeatmapLeaderboardScope.Local)
                showPersonalBest(result, top);
        }

        // Stable's: "Personal Best" over the player's best, below the list (online rankings only).
        private void showPersonalBest(LeaderboardScores result, IReadOnlyList<ScoreInfo> top)
        {
            personalBest.Add(new OsuSpriteText
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopCentre,
                // Measured against stable (its code from 2015 has these 10-20 lower).
                Position = new Vector2(120 * 1.6f, 570),
                Text = StableStrings.PersonalBest,
                Font = StableFont.Like(OsuFont.GetFont(size: 21, weight: FontWeight.Bold)),
            });

            var userScore = result.UserScore;

            if (userScore == null)
            {
                personalBest.Add(new OsuSpriteText
                {
                    Position = new Vector2((58 + 3) * 1.6f, 591 + 6 * 1.6f),
                    Text = StableStrings.NoPersonalRecord,
                    Font = StableFont.Like(OsuFont.GetFont(size: 24)),
                });
                return;
            }

            long shown = userScore.GetDisplayScore(scoringMode.Value);
            int? position = userScore.Position;

            // Reprise: in ScoreV1 its place by ScoreV1 (the server's is by lazer's score): among the scores shown when it's above the last of
            // them (or they're all there are), else the server's place for its ScoreV1.
            if (scoringMode.Value == ScoringMode.ScoreV1)
            {
                position = PlaceByScoreV1(top, userScore, result.TotalScores);
                if (position == null)
                    fetchStablePlace(userScore, shown, top.Any(s => s.IsBancho), place => showPersonalBestRow(result, userScore, shown, place));
            }

            showPersonalBestRow(result, userScore, shown, position);
        }

        /// <summary>
        /// A player's best's place by ScoreV1 among the board's top scores: one under every other player's better; null when it's below all
        /// of them and there are more than them (the server's to tell).
        /// </summary>
        public static int? PlaceByScoreV1(IReadOnlyList<ScoreInfo> top, ScoreInfo best, int totalScores)
        {
            long shown = best.GetDisplayScore(ScoringMode.ScoreV1);
            var others = top.Where(s => s.UserID != best.UserID).ToList();
            int better = others.Count(s => s.GetDisplayScore(ScoringMode.ScoreV1) > shown);

            return better < others.Count || totalScores <= others.Count + 1 ? better + 1 : null;
        }

        private LegacyLeaderboardRow? personalBestRow;

        private void showPersonalBestRow(LeaderboardScores result, ScoreInfo userScore, long shown, int? position)
        {
            bool animate = personalBestRow == null;
            if (personalBestRow != null)
                personalBest.Remove(personalBestRow, true);

            LocalisableString text = position > 0 && result.TotalScores >= position
                ? StableStrings.PlaceOf(position.Value.ToString(@"#,0", CultureInfo.InvariantCulture), result.TotalScores.ToString(@"#,0", CultureInfo.InvariantCulture))
                : position > 0 ? string.Create(CultureInfo.InvariantCulture, $"#{position:#,0} {userScore.User.Username}") : userScore.User.Username;

            var row = personalBestRow = new LegacyLeaderboardRow(userScore, shown, position ?? 0, 0, text, withoutClassic: scoringMode.Value is ScoringMode.ScoreV1 or ScoringMode.ScoreV2)
            {
                Position = new Vector2(3 * 1.6f, 591),
                RelativeSizeAxes = Axes.None,
                Width = 290 * 1.6f,
            };

            personalBest.Add(row);
            if (animate)
                row.AnimateIn(400);
        }

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        private APIRequest? stablePlaceRequest;

        /// <summary>The server's place for a ScoreV1 on the board shown (osu!'s, or the map's own), ranked by stable scores.</summary>
        private void fetchStablePlace(ScoreInfo userScore, long scoreV1, bool bancho, Action<int?> done)
        {
            stablePlaceRequest?.Cancel();

            int beatmapId = userScore.BeatmapInfo?.OnlineID ?? 0;
            if (beatmapId <= 0)
                return;

            if (bancho)
            {
                var request = new GetBanchoPlaceRequest(beatmapId, userScore.Ruleset.ShortName, userScore.TotalScore, scoreV1, userScore.Mods.Select(m => m.Acronym), byStableScore: true);
                request.Success += r => Schedule(() =>
                {
                    if (stablePlaceRequest == request && r.Enabled)
                        done(r.Place);
                });
                api.Queue(stablePlaceRequest = request);
            }
            else
            {
                var request = new GetPlaceRequest(beatmapId, userScore.Ruleset.ShortName, userScore.TotalScore, scoreV1, byStableScore: true);
                request.Success += r => Schedule(() =>
                {
                    if (stablePlaceRequest == request)
                        done(r.Value);
                });
                api.Queue(stablePlaceRequest = request);
            }
        }

        // One of stable's status pictures in the leaderboard (SongSelection.ShowStatusIcon): at (118, 170), coming in and down a little; the
        // update one clickable, glowing green on hover, a copy of it growing and fading behind it over and over.
        private void showPicture(string name, Action? click = null)
        {
            var texture = LegacySongSelectTop.StablePicture(skin, textures, name, out var size);

            if (texture == null)
                return;

            var position = new Vector2(118, 170) * 1.6f;

            if (click != null)
            {
                var pulse = new Sprite
                {
                    Texture = texture,
                    Size = size,
                    Origin = Anchor.Centre,
                    Position = position + new Vector2(0, 30 * 1.6f),
                    Alpha = 0,
                };
                message.Add(pulse);

                using (pulse.BeginDelayedSequence(400))
                    pulse.ScaleTo(1).FadeTo(1).Then().ScaleTo(2, 1000, Easing.Out).FadeOut(1000, Easing.Out).Loop();
            }

            Drawable picture = click != null
                ? new UpdatePicture(texture, size, click)
                : new Sprite { Texture = texture, Size = size };

            picture.Origin = Anchor.Centre;
            picture.Position = position;
            message.Add(picture);

            picture.FadeOut().FadeIn(400).MoveToOffset(new Vector2(0, 30 * 1.6f), 400, Easing.Out);
        }

        /// <summary>Stable's "update" picture: clicked, the map's updated; lime green while hovered.</summary>
        private partial class UpdatePicture : ClickableContainer
        {
            private readonly Sprite sprite;

            public UpdatePicture(Texture texture, Vector2 size, Action click)
            {
                Size = size;
                Action = click;
                Child = sprite = new Sprite { RelativeSizeAxes = Axes.Both, Texture = texture };
            }

            protected override bool OnHover(HoverEvent e)
            {
                sprite.FadeColour(Color4.LimeGreen, 200);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                sprite.FadeColour(Color4.White, 200);
                base.OnHoverLost(e);
            }
        }

        private void showNoRecords()
        {
            var texture = skin.GetTexture(@"selection-norecords");

            Drawable content = texture != null
                ? new Sprite { Texture = texture }
                : createNoRecordsBox();

            content.Anchor = Anchor.TopLeft;
            content.Origin = Anchor.Centre;
            content.Position = new Vector2(118, 170) * 1.6f;
            message.Add(content);

            // Stable's: in and down a little.
            content.FadeOut().FadeIn(400).MoveToOffset(new Vector2(0, 30 * 1.6f), 400, Easing.Out);
        }

        // Like stable's default "selection-norecords": a white-bordered black box, a trophy, and the words in light blue.
        private static Drawable createNoRecordsBox() => new Container
        {
            Size = new Vector2(333, 38),
            Masking = true,
            BorderColour = Color4.White,
            BorderThickness = 3,
            Children = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black },
                new SpriteIcon
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.Centre,
                    X = 24,
                    Size = new Vector2(22),
                    Icon = FontAwesome.Solid.Trophy,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    X = 16,
                    Text = StableStrings.NoRecords,
                    Font = StableFont.Like(OsuFont.GetFont(size: 28, weight: FontWeight.Light)),
                    Colour = new Color4(90, 190, 255, 255),
                },
            }
        };

        private void showMessage(LeaderboardFailState state)
        {
            LocalisableString text = state switch
            {
                LeaderboardFailState.NotLoggedIn => StableStrings.SignInForRankings,
                LeaderboardFailState.NotSupporter => StableStrings.NeedSupporter,
                LeaderboardFailState.NoTeam => StableStrings.NeedTeam,
                LeaderboardFailState.NetworkFailure => StableStrings.CouldNotGetRankings,
                LeaderboardFailState.BeatmapUnavailable or LeaderboardFailState.RulesetUnavailable => StableStrings.NoOnlineRankings,
                _ => string.Empty,
            };

            message.Add(new OsuTextFlowContainer(t => t.Font = StableFont.Like(OsuFont.GetFont(size: 22, weight: FontWeight.Bold)))
            {
                Position = new Vector2(118, 170) * 1.6f,
                Origin = Anchor.Centre,
                Width = 340,
                AutoSizeAxes = Axes.Y,
                TextAnchor = Anchor.TopCentre,
                Text = text,
            });
        }

        /// <summary>
        /// The skin's "rank-forum": grows a little on hover, opens the beatmap's page.
        /// </summary>
        private partial class ForumButton : ClickableContainer
        {
            private readonly Sprite sprite;

            public ForumButton(Texture texture, Action action)
            {
                Action = action;
                Origin = Anchor.Centre;
                AutoSizeAxes = Axes.Both;

                Child = sprite = new Sprite
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Texture = texture,
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                sprite.ScaleTo(1.1f, 50);
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                sprite.ScaleTo(1, 50);
                base.OnHoverLost(e);
            }
        }

        /// <summary>
        /// One of stable's leaderboard rows: the faint bar (pulsing to the beat), the avatar, grade, name, "Score: x (combo)",
        /// and on the right the mods, accuracy and how far ahead of the next score it is. Clicking it shows the score.
        /// </summary>
        public partial class LegacyLeaderboardRow : BeatSyncedContainer, IHasTooltip
        {
            private readonly ScoreInfo score;
            private readonly bool withoutClassic;

            private Mod[] shownMods => withoutClassic ? score.Mods.Where(m => m is not ModClassic).ToArray() : score.Mods;
            private readonly long displayScore;
            private readonly int rank;
            private readonly long lead;
            private readonly LocalisableString name;
            private readonly bool showAvatar;

            private Drawable background = null!;
            private OsuSpriteText rankText = null!;
            private UpdateableAvatar avatar = null!;
            private SkinnableSound hoverSound = null!;

            [Resolved]
            private ISongSelect? songSelect { get; set; }

            public LegacyLeaderboardRow(ScoreInfo score, long displayScore, int rank, long lead, LocalisableString name, bool showAvatar = true, bool withoutClassic = false)
            {
                this.showAvatar = showAvatar;
                this.withoutClassic = withoutClassic;
                this.score = score;
                this.displayScore = displayScore;
                this.rank = rank;
                this.lead = lead;
                this.name = name;

                RelativeSizeAxes = Axes.X;
                Height = row_spacing;
            }

            [BackgroundDependencyLoader]
            private void load(ISkinSource skin)
            {
                var barTexture = skin.GetTexture(@"menu-button-background");
                const float centre_y = 15 * 1.6f;

                Children = new[]
                {
                    background = barTexture != null
                        ? new Sprite
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.CentreLeft,
                            Y = centre_y,
                            Texture = barTexture,
                            Scale = new Vector2(0.55f),
                            Colour = Color4.Black,
                            Alpha = 0.3f,
                        }
                        : new Box
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.CentreLeft,
                            Y = centre_y,
                            Size = new Vector2(240 * 1.6f, 56),
                            Colour = Color4.Black,
                            Alpha = 0.3f,
                        },
                    avatar = new UpdateableAvatar(showAvatar ? score.User : null, isInteractive: false, showUserPanelOnHover: false)
                    {
                        Alpha = showAvatar ? 1 : 0,
                        Origin = Anchor.Centre,
                        Position = new Vector2(18 * 1.6f, centre_y),
                        Size = new Vector2(46),
                    },
                    // Shown on hover, over the avatar.
                    rankText = new OsuSpriteText
                    {
                        Origin = Anchor.Centre,
                        Position = new Vector2(18 * 1.6f, centre_y),
                        Text = rank > 0 ? rank.ToString(CultureInfo.InvariantCulture) : string.Empty,
                        Font = StableFont.Like(OsuFont.GetFont(size: 28, weight: FontWeight.Bold)),
                        Alpha = 0,
                    },
                    new Sprite
                    {
                        Origin = Anchor.Centre,
                        Position = new Vector2(46, 14.6f) * 1.6f,
                        Texture = skin.GetTexture($"{DrawableRank.GetLegacyRankTextureName(score.Rank)}-small"),
                    },
                    new OsuSpriteText
                    {
                        X = 58 * 1.6f,
                        Text = name,
                        Font = StableFont.Like(OsuFont.GetFont(size: 24)),
                    },
                    new OsuSpriteText
                    {
                        Position = new Vector2(58, 15) * 1.6f,
                        Text = StableStrings.ScoreLine(displayScore.ToString(@"#,0", CultureInfo.InvariantCulture), score.MaxCombo.ToString(@"#,0", CultureInfo.InvariantCulture)),
                        Font = StableFont.Like(OsuFont.GetFont(size: 18)),
                    },
                    // Mods, accuracy, and how far ahead of the next score.
                    new FillFlowContainer
                    {
                        Origin = Anchor.TopRight,
                        X = 236 * 1.6f,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Vertical,
                        Children = new Drawable[]
                        {
                            // In stable's scorings, as stable's: no Classic (lazer's mark on a stable play; stable has no such mod).
                            rightLine(string.Join(",", shownMods.Select(m => m.Acronym))),
                            rightLine(score.Accuracy.ToString("0.00%", CultureInfo.InvariantCulture)),
                            rightLine(lead > 0 ? string.Create(CultureInfo.InvariantCulture, $"+{lead:#,0}") : "-"),
                        }
                    },
                    hoverSound = new SkinnableSound(new SampleInfo("click-short")),
                };

                // Recent scores: when (stable shows it for four days).
                double hours = (DateTimeOffset.Now - score.Date).TotalHours;

                if (hours < 96)
                {
                    Add(new SpriteIcon
                    {
                        Origin = Anchor.Centre,
                        Position = new Vector2(248, 15) * 1.6f,
                        Size = new Vector2(18),
                        Icon = FontAwesome.Regular.ArrowAltCircleUp,
                    });
                    Add(new OsuSpriteText
                    {
                        Origin = Anchor.CentreLeft,
                        Position = new Vector2(258, 15) * 1.6f,
                        Text = timeAgo(hours),
                        Font = StableFont.Like(OsuFont.GetFont(size: 15)),
                    });
                }
            }

            // Each line keeps its height when empty (no mods): the accuracy stays in the middle, like stable's.
            private static Drawable rightLine(string text) => new Container
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                AutoSizeAxes = Axes.X,
                Height = 16,
                Child = new OsuSpriteText
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    Text = text,
                    Font = StableFont.Like(OsuFont.GetFont(size: 15)),
                },
            };

            // Stable's: days from two days, then hours, minutes, seconds.
            private static string timeAgo(double hours)
            {
                if (hours > 47)
                    return $"{(int)(hours / 24)}d";
                if (hours >= 1)
                    return $"{(int)hours}h";
                if (hours > 1.0 / 60)
                    return $"{(int)(hours * 60)}m";

                return $"{(int)(hours * 3600)}s";
            }

            /// <summary>
            /// Slides in from the left after <paramref name="delay"/>, like stable's.
            /// </summary>
            public void AnimateIn(double delay)
            {
                this.FadeOut().MoveToX(-200 * 1.6f)
                    .Delay(delay)
                    .FadeIn(200)
                    .MoveToX(0, 400, Easing.OutQuint);
            }

            protected override void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
            {
                base.OnNewBeat(beatIndex, timingPoint, effectPoint, amplitudes);

                // Stable's bars pulse grey on the beat.
                double back = Math.Max(100, timingPoint.BeatLength - 150);
                background.FadeColour(new Color4(100, 100, 100, 255), 150).Then().FadeColour(Color4.Black, back);
            }

            /// <summary>
            /// Stable's tooltip: when it was set, its judgements (osu!mania's as MAX/300/200/Bad), accuracy and mods.
            /// </summary>
            public LocalisableString TooltipText
            {
                get
                {
                    int count(HitResult result) => score.Statistics.GetValueOrDefault(result);

                    string date = score.Date.ToLocalTime().DateTime.ToString(CultureInfo.CurrentCulture);
                    string judgements = score.Ruleset.OnlineID == 3
                        ? $"MAX:{count(HitResult.Perfect)} 300:{count(HitResult.Great)} 200:{count(HitResult.Good)} Bad:{count(HitResult.Ok) + count(HitResult.Meh) + count(HitResult.Miss)}"
                        : $"300:{count(HitResult.Great)} 100:{count(HitResult.Ok)} 50:{count(HitResult.Meh)} Miss:{count(HitResult.Miss)}";
                    LocalisableString mods = shownMods.Length == 0 ? StableStrings.NoMods : string.Join(",", shownMods.Select(m => m.Name.Replace(" ", string.Empty)));

                    return LocalisableString.Format("{0}\n{1}\n{2}\n{3}", StableStrings.AchievedOn(date), judgements,
                        StableStrings.AccuracyLine((score.Accuracy * 100).ToString(@"0.00", CultureInfo.InvariantCulture)), StableStrings.ModsLine(mods));
                }
            }

            protected override bool OnHover(HoverEvent e)
            {
                background.FadeTo(0.6f, 200);
                rankText.FadeIn(100);
                avatar.FadeColour(Color4.DarkGray, 100);
                hoverSound.Play();
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                background.FadeTo(0.3f, 200);
                rankText.FadeOut(100);
                avatar.FadeColour(Color4.White, 100);
                base.OnHoverLost(e);
            }

            protected override bool OnClick(ClickEvent e)
            {
                if (songSelect?.CanPresentScore != true)
                    return false;

                songSelect.PresentScore(score);
                return true;
            }
        }
    }
}
