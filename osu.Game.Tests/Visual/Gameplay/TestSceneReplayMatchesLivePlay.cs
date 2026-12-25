// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.Taiko;
using osu.Game.Rulesets.Taiko.Objects;
using osu.Game.Scoring;
using osu.Game.Scoring.Legacy;
using osu.Game.Screens.Play;
using osuTK;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Gameplay
{
    /// <summary>
    /// Plays a map with early, late and missing presses, then checks that the saved replay gives the same judgements.
    /// </summary>
    [TestFixture(0)]
    [TestFixture(1)]
    public partial class TestSceneReplayMatchesLivePlay : PlayerTestScene
    {
        private const int object_count = 100;

        private readonly Ruleset ruleset;
        private readonly Queue<(double time, Key key, bool pressed)> input = new Queue<(double, Key, bool)>();

        protected override bool HasCustomSteps => true;

        public TestSceneReplayMatchesLivePlay(int rulesetId)
        {
            ruleset = rulesetId == 0 ? new OsuRuleset() : new TaikoRuleset();
        }

        protected override Ruleset CreatePlayerRuleset() => ruleset;

        protected override TestPlayer CreatePlayer(Ruleset ruleset) => new TestPlayer(false, false);

        protected override IBeatmap CreateBeatmap(RulesetInfo ruleset) => new Beatmap
        {
            BeatmapInfo = { Ruleset = ruleset, Difficulty = new BeatmapDifficulty { OverallDifficulty = 6 } },
            StackLeniency = 0,
            HitObjects = Enumerable.Range(0, object_count).Select(i => createObject(2000 + i * 100)).ToList()
        };

        private HitObject createObject(double time) => ruleset is OsuRuleset
            ? new HitCircle { StartTime = time, Position = new Vector2(256, 192) }
            : new Hit { StartTime = time, Type = HitType.Centre };

        protected override void Update()
        {
            base.Update();

            while (input.TryPeek(out var next) && next.time <= Player.DrawableRuleset.FrameStableClock.CurrentTime)
            {
                input.Dequeue();

                if (next.pressed)
                    InputManager.PressKey(next.key);
                else
                    InputManager.ReleaseKey(next.key);
            }
        }

        [Test]
        public void TestReplayMatchesLivePlay()
        {
            Dictionary<double, HitResult> live = null!;
            Dictionary<double, HitResult> replayed = new Dictionary<double, HitResult>();
            Score score = null!;
            ReplayPlayer replayPlayer = null!;

            CreateTest();
            AddStep("play", () =>
            {
                InputManager.MoveMouseTo(Player.DrawableRuleset.Playfield.HitObjectContainer.ToScreenSpace(new Vector2(256, 192)));
                queueInput();
            });
            AddUntilStep("map completed", () => Player.GameplayState.HasCompleted);
            AddStep("save replay", () =>
            {
                live = Player.Results.ToDictionary(r => r.HitObject.StartTime, r => r.Type);

                using (var stream = new MemoryStream())
                {
                    new LegacyScoreEncoder(Player.Score, Player.GameplayState.Beatmap).Encode(stream, leaveOpen: true);
                    stream.Position = 0;
                    score = new TestScoreDecoder(Beatmap.Value).Parse(stream);
                }
            });
            AddAssert("has hits and misses", () => live.Values.Distinct().Count(), () => Is.GreaterThan(2));

            AddStep("exit player", () => Stack.Exit());
            AddUntilStep("player exited", () => Stack.CurrentScreen != Player);
            AddStep("play replay", () =>
            {
                // the hit objects of the previous one can still be in use by the exited player.
                Beatmap.Value = CreateWorkingBeatmap(ruleset.RulesetInfo);

                replayPlayer = new ReplayPlayer(score);
                replayPlayer.OnLoadComplete += _ => replayPlayer.GameplayState.ScoreProcessor.NewJudgement += r => replayed[r.HitObject.StartTime] = r.Type;
                LoadScreen(replayPlayer);
            });
            AddUntilStep("replay completed", () => replayPlayer.IsLoaded && replayPlayer.GameplayState.HasCompleted);
            AddAssert("same judgements", () => replayed, () => Is.EquivalentTo(live));
        }

        private void queueInput()
        {
            var random = new Random(1337);
            var events = new List<(double time, Key key, bool pressed)>();
            Key[] keys = ruleset is OsuRuleset ? new[] { Key.Z, Key.X } : new[] { Key.F, Key.J };

            for (int i = 0; i < object_count; i++)
            {
                if (random.NextDouble() < 0.1)
                    continue;

                double range = random.NextDouble() < 0.4 ? 160 : 30;
                double time = 2000 + i * 100 + (random.NextDouble() * 2 - 1) * range;

                events.Add((time, keys[i % 2], true));
                events.Add((time + 40, keys[i % 2], false));
            }

            foreach (var e in events.OrderBy(e => e.time))
                input.Enqueue(e);
        }

        private class TestScoreDecoder : LegacyScoreDecoder
        {
            private readonly WorkingBeatmap beatmap;

            public TestScoreDecoder(WorkingBeatmap beatmap)
            {
                this.beatmap = beatmap;
            }

            protected override Ruleset GetRuleset(int rulesetId) => beatmap.BeatmapInfo.Ruleset.CreateInstance();
            protected override WorkingBeatmap GetBeatmap(string md5Hash) => beatmap;
        }
    }
}
