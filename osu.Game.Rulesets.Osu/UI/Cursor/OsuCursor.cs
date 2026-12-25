// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input;
using osu.Game.Configuration;
using osu.Game.Rulesets.Objects.Legacy;
using osu.Game.Rulesets.Osu.Skinning;
using osu.Game.Screens.Play;
using osu.Game.Skinning;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.Osu.UI.Cursor
{
    public partial class OsuCursor : SkinReloadableDrawable
    {
        public const float SIZE = 28;

        private bool cursorExpand;

        private SkinnableDrawable cursorSprite;
        private Container cursorScaleContainer = null!;

        private SkinnableCursor skinnableCursor => (SkinnableCursor)cursorSprite.Drawable;

        /// <summary>
        /// The current expanded scale of the cursor.
        /// </summary>
        public Vector2 CurrentExpandedScale => skinnableCursor.ExpandTarget?.Scale ?? Vector2.One;

        /// <summary>
        /// The current rotation of the cursor.
        /// </summary>
        public float CurrentRotation => skinnableCursor.ExpandTarget?.Rotation ?? 0;

        public IBindable<float> CursorScale => cursorScale;

        /// <summary>
        /// Mods which want to adjust cursor size should do so via this bindable.
        /// </summary>
        public readonly Bindable<float> ModScaleAdjust = new Bindable<float>(1);

        private readonly Bindable<float> cursorScale = new BindableFloat(1);

        private Bindable<float> userCursorScale = null!;
        private Bindable<bool> autoCursorScale = null!;

        /// <summary>
        /// Whether the parent moves this cursor to the mouse position, so that it can be drawn at the position at the time of drawing.
        /// </summary>
        public bool FollowsMouse { get; init; }

        [Resolved(canBeNull: true)]
        private ILateMousePosition lateMousePosition { get; set; }

        [Resolved(canBeNull: true)]
        private IGameplayClock gameplayClock { get; set; }

        private IBindable<bool> isPaused;

        private OsuInputManager inputManager;

        private Vector2? lastAppliedMousePosition;

        [Resolved(canBeNull: true)]
        private GameplayState state { get; set; }

        [Resolved]
        private OsuConfigManager config { get; set; }

        public OsuCursor()
        {
            Origin = Anchor.Centre;

            Size = new Vector2(SIZE);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChild = CreateCursorContent();

            userCursorScale = config.GetBindable<float>(OsuSetting.GameplayCursorSize);
            userCursorScale.ValueChanged += _ => cursorScale.Value = CalculateCursorScale();

            autoCursorScale = config.GetBindable<bool>(OsuSetting.AutoCursorSize);
            autoCursorScale.ValueChanged += _ => cursorScale.Value = CalculateCursorScale();

            ModScaleAdjust.ValueChanged += _ => cursorScale.Value = CalculateCursorScale();

            cursorScale.BindValueChanged(e => cursorScaleContainer.Scale = new Vector2(e.NewValue), true);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            cursorScale.Value = CalculateCursorScale();

            if (lateMousePosition != null && FollowsMouse)
            {
                inputManager = GetContainingInputManager() as OsuInputManager;

                // this does not update while paused.
                isPaused = gameplayClock?.IsPaused.GetBoundCopy();
                isPaused?.BindValueChanged(_ => Invalidate(Invalidation.DrawNode));
            }
        }

        protected override void Update()
        {
            base.Update();

            if (inputManager != null && AppliedMousePosition != lastAppliedMousePosition)
            {
                lastAppliedMousePosition = AppliedMousePosition;
                Invalidate(Invalidation.DrawNode);
            }
        }

        /// <summary>
        /// The mouse position at which this cursor is, or <c>null</c> if it is not at the position of the user's mouse
        /// (for instance in replays, while paused, or when a mod moves the cursor).
        /// </summary>
        internal Vector2? AppliedMousePosition
        {
            get
            {
                if (inputManager is not { UseParentInput: true, AllowUserCursorMovement: true, ReplayInputHandler: null } || isPaused?.Value == true)
                    return null;

                return lateMousePosition.Applied == inputManager.CurrentState.Mouse.Position ? lateMousePosition.Applied : null;
            }
        }

        protected override DrawNode CreateDrawNode() => inputManager != null ? new LateDrawNode(this) : base.CreateDrawNode();

        protected virtual Drawable CreateCursorContent() => cursorScaleContainer = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Origin = Anchor.Centre,
            Anchor = Anchor.Centre,
            Child = cursorSprite = new SkinnableDrawable(new OsuSkinComponentLookup(OsuSkinComponents.Cursor), _ => new DefaultCursor(), confineMode: ConfineMode.NoScaling)
            {
                Origin = Anchor.Centre,
                Anchor = Anchor.Centre,
            },
        };

        protected virtual float CalculateCursorScale()
        {
            float scale = userCursorScale.Value * ModScaleAdjust.Value;

            if (autoCursorScale.Value && state != null)
            {
                // if we have a beatmap available, let's get its circle size to figure out an automatic cursor scale modifier.
                scale *= GetScaleForCircleSize(state.Beatmap.Difficulty.CircleSize);
            }

            return scale;
        }

        protected override void SkinChanged(ISkinSource skin)
        {
            cursorExpand = skin.GetConfig<OsuSkinConfiguration, bool>(OsuSkinConfiguration.CursorExpand)?.Value ?? true;
        }

        public void Expand()
        {
            if (!cursorExpand) return;

            skinnableCursor.Expand();
        }

        public void Contract() => skinnableCursor.Contract();

        /// <summary>
        /// Get the scale applicable to the ActiveCursor based on a beatmap's circle size.
        /// </summary>
        public static float GetScaleForCircleSize(float circleSize) => 1.8f * LegacyRulesetExtensions.CalculateScaleFromCircleSize(circleSize);

        /// <summary>
        /// Draws the cursor where the mouse is at the time of drawing.
        /// </summary>
        private class LateDrawNode : CompositeDrawableDrawNode
        {
            protected new OsuCursor Source => (OsuCursor)base.Source;

            private readonly ILateMousePosition lateMousePosition;

            private Vector2? appliedPosition;

            public LateDrawNode(OsuCursor source)
                : base(source)
            {
                lateMousePosition = source.lateMousePosition;
            }

            public override void ApplyState()
            {
                base.ApplyState();
                appliedPosition = Source.AppliedMousePosition;
            }

            // the opaque interior is drawn earlier, so it could end up at a different position than the rest.
            protected override bool CanDrawOpaqueInterior => appliedPosition == null && base.CanDrawOpaqueInterior;

            protected override void Draw(IRenderer renderer)
            {
                if (appliedPosition is not Vector2 applied)
                {
                    base.Draw(renderer);
                    return;
                }

                // without the pass for opaque interiors, the children do not have a valid depth.
                renderer.PushDepthInfo(new DepthInfo(depthTest: false, writeDepth: false));
                renderer.PushScreenSpaceOffset((lateMousePosition.Latest ?? applied) - applied);

                base.Draw(renderer);

                renderer.PopScreenSpaceOffset();
                renderer.PopDepthInfo();
            }
        }

        private partial class DefaultCursor : SkinnableCursor
        {
            public DefaultCursor()
            {
                RelativeSizeAxes = Axes.Both;

                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;

                InternalChildren = new[]
                {
                    ExpandTarget = new CircularContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        BorderThickness = SIZE / 6,
                        BorderColour = Color4.White,
                        EdgeEffect = new EdgeEffectParameters
                        {
                            Type = EdgeEffectType.Shadow,
                            Colour = Color4.Pink.Opacity(0.5f),
                            Radius = 5,
                        },
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Alpha = 0,
                                AlwaysPresent = true,
                            },
                            new CircularContainer
                            {
                                Origin = Anchor.Centre,
                                Anchor = Anchor.Centre,
                                RelativeSizeAxes = Axes.Both,
                                Masking = true,
                                BorderThickness = SIZE / 3,
                                BorderColour = Color4.White.Opacity(0.5f),
                                Children = new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Alpha = 0,
                                        AlwaysPresent = true,
                                    },
                                },
                            },
                        },
                    },
                    new Circle
                    {
                        Origin = Anchor.Centre,
                        Anchor = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                        Scale = new Vector2(0.14f),
                        Colour = new Color4(34, 93, 204, 255),
                        EdgeEffect = new EdgeEffectParameters
                        {
                            Type = EdgeEffectType.Glow,
                            Radius = 8,
                            Colour = Color4.White,
                        },
                    },
                };
            }
        }
    }
}
