// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input;
using osu.Framework.Testing;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.Osu.UI.Cursor;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.Osu.Tests
{
    [TestFixture(true)]
    [TestFixture(false)]
    public partial class TestSceneLateCursor : PlayerTestScene
    {
        private readonly TestLateMousePosition? late;

        private Vector2 mouseOffset;

        protected override bool HasCustomSteps => true;

        protected override Ruleset CreatePlayerRuleset() => new OsuRuleset();

        private OsuCursor cursor => ((OsuPlayfield)Player.DrawableRuleset.Playfield).ChildrenOfType<OsuCursor>().Single(c => c.FollowsMouse);

        public TestSceneLateCursor()
            : this(true)
        {
        }

        public TestSceneLateCursor(bool enabled)
        {
            if (enabled)
                late = new TestLateMousePosition(() => InputManager.CurrentState.Mouse.Position + mouseOffset);
        }

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

            if (late != null)
                dependencies.CacheAs<ILateMousePosition>(late);

            return dependencies;
        }

        [Test]
        public void TestPlay()
        {
            load();
            checkLate(true);

            AddStep("move mouse", () => InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.Centre + new Vector2(50, 60)));
            checkLate(true);
            AddAssert("gameplay is at applied position", () => cursor.ScreenSpaceDrawQuad.Centre,
                () => Is.EqualTo(InputManager.CurrentState.Mouse.Position).Using<Vector2>((a, b) => Vector2.Distance(a, b) < 0.01f));
        }

        [Test]
        public void TestPause()
        {
            load();
            checkLate(true);

            AddStep("pause", () => Player.Pause());
            AddUntilStep("paused", () => Player.GameplayClockContainer.IsPaused.Value);
            checkLate(false);
            AddStep("move mouse", () => InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.Centre + new Vector2(100)));
            checkLate(false);

            AddStep("resume", () => Player.Resume());
            AddUntilStep("resume overlay visible", () => Player.DrawableRuleset.ResumeOverlay.State.Value, () => Is.EqualTo(Visibility.Visible));
            checkLate(false);

            AddStep("click resume cursor", () =>
            {
                InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.Centre);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("resumed", () => !Player.GameplayClockContainer.IsPaused.Value);
            checkLate(true);
        }

        [Test]
        public void TestAutoplay()
        {
            load(new OsuModAutoplay());
            checkLate(false);
        }

        [Test]
        public void TestAutopilot()
        {
            load(new OsuModAutopilot());
            checkLate(false);
        }

        [Test]
        public void TestPositionNotFromMouse()
        {
            load();
            checkLate(true);

            AddStep("move only the mouse", () => mouseOffset = new Vector2(40));
            checkLate(false);
        }

        private void load(params Mod[] mods)
        {
            CreateTest(() => AddStep("set up", () =>
            {
                playMods = mods;
                mouseOffset = Vector2.Zero;
            }));
            AddUntilStep("wait for gameplay start", () => Player.LocalUserPlaying.Value || Player.DrawableRuleset.HasReplayLoaded.Value);
            AddStep("move mouse to centre", () => InputManager.MoveMouseTo(Player.ScreenSpaceDrawQuad.Centre));
        }

        private Mod[] playMods = Array.Empty<Mod>();

        protected override TestPlayer CreatePlayer(Ruleset ruleset)
        {
            SelectedMods.Value = SelectedMods.Value.Concat(playMods).ToArray();
            return new TestPlayer(allowPause: true, showResults: false);
        }

        private void checkLate(bool expected)
        {
            AddUntilStep($"cursor {(late != null && expected ? "is" : "is not")} drawn late", () => drawsLate() == (late != null && expected));
            AddWaitStep("wait some frames", 3);
            AddAssert("still the same", () => drawsLate() == (late != null && expected));
        }

        /// <summary>
        /// Whether the most recent draw node which the update thread generated follows the mouse. Only these skip the opaque interior.
        /// </summary>
        private bool drawsLate()
        {
            var nodes = (DrawNode?[])getValue(typeof(Drawable).GetField("drawNodes", flags)!, cursor);
            var node = nodes.OfType<DrawNode>().MaxBy(n => (long)getValue(typeof(DrawNode).GetProperty("InvalidationID", flags)!, n))!;

            return !(bool)getValue(typeof(DrawNode).GetProperty("CanDrawOpaqueInterior", flags)!, node);
        }

        private const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;

        private static object getValue(MemberInfo member, object source) => member is FieldInfo field ? field.GetValue(source)! : ((PropertyInfo)member).GetValue(source)!;

        private class TestLateMousePosition : ILateMousePosition
        {
            private readonly Func<Vector2> getApplied;

            public TestLateMousePosition(Func<Vector2> getApplied)
            {
                this.getApplied = getApplied;
            }

            public Vector2? Applied => getApplied();

            public Vector2? Latest => getApplied();
        }
    }
}
