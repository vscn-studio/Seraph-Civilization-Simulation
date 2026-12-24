using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace SeraphCivilizationSimulation;

// Reuse the game's dressed third-person mesh. Only the preview advances these poses.
// Never start emotes on the world player, including during character creation.
internal sealed class GuidancePortrait : IDisposable
{
    // The top of the dialogue crosses the waist. Allow room for raised hands.
    internal const double FrameHeight = 1.14, FrameWidth = 1.92, Waist = 1.21;
    internal const double NamingWidth = 1.46;
    private static readonly string[] HitBones =
        ["Head", "Neck", "UpperTorso", "LowerTorso", "UpperArmR", "LowerArmR", "UpperArmL", "LowerArmL"];
    private readonly GuidanceOutfit outfit = new();
    private readonly GuidanceExpressions expressions = new();
    private readonly Dictionary<string, AnimationMetaData> active = new();
    private ClientAnimator? source, preview;
    private string? gesture;
    private float elapsed;
    private const float DodgeDuration = .58f;
    private float dodgeTime = DodgeDuration, direction;
    private double center, feet, unit;
    private float yaw;
    private bool failed;

    // The native renderer gates its GUI shader separately from world animations.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "guiAnimations")]
    private static extern ref bool GuiAnimations(EntityPlayerShapeRenderer renderer);

    internal bool Touch(int x, int y)
    {
        if (unit <= 0 || preview == null) return false;
        double px = (x - center) / unit, py = (feet - y) / unit;
        double cos = Math.Cos(yaw), sin = Math.Sin(yaw);
        foreach (var bone in HitBones)
        {
            if (preview.GetPosebyName(bone) is not { } pose) continue;
            // Project the current bone's box only when clicked, including raised arms.
            var m = pose.AnimModelMatrix;
            if (pose.ForElement is not { From.Length: 3, To.Length: 3 } e) continue;
            double left = double.MaxValue, right = double.MinValue, top = double.MinValue, bottom = double.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                double Length(int d) => (i & (1 << d)) == 0 ? 0 : (e.To[d] - e.From[d]) / 16;
                double Coord(int d) => m[d] * Length(0) + m[d + 4] * Length(1) + m[d + 8] * Length(2) + m[d + 12];
                double u = cos * (Coord(0) - .5) + sin * (Coord(2) - .5), v = Coord(1);
                left = Math.Min(left, u); right = Math.Max(right, u);
                bottom = Math.Min(bottom, v); top = Math.Max(top, v);
            }
            if (px < left - .02 || px > right + .02 || py < bottom - .02 || py > top + .02) continue;
            if (dodgeTime >= DodgeDuration)
            {
                direction = px < 0 ? 1 : -1;
                dodgeTime = 0;
                expressions.React();
            }
            return true;
        }
        return false;
    }

    internal ClientAnimator Animate(ClientAnimator model, Dictionary<string, AnimationMetaData> animations,
        string action, float dt)
    {
        if (source != model)
        {
            preview = new ClientAnimator(() => 1, model.Animations.Select(a => a.Animation).ToArray(),
                model.RootElements, model.jointsById);
            source = model;
            gesture = null;
        }
        if (gesture != action)
        {
            gesture = action;
            dodgeTime = DodgeDuration;
            active.Clear();
            Play("idle");
            Play(action);
        }
        if (dodgeTime == 0) Play("hurt");
        dodgeTime = Math.Min(DodgeDuration, dodgeTime + dt);
        preview!.OnFrame(active, dt);
        return preview;

        void Play(string code)
        {
            if (animations.TryGetValue(code, out var meta) && preview!.GetAnimationState(meta.Animation) != null)
                active[meta.Animation.ToLowerInvariant()] = meta.Clone();
        }
    }

    public void Dispose()
    {
        outfit.Dispose();
        expressions.Dispose();
    }

    internal void Draw(ICoreClientAPI api, string action, ElementBounds clip, double centerX, double frameWidth, float dt)
    {
        unit = 0;
        if (failed || api.IsGamePaused || clip.OuterHeight < 1 || clip.OuterWidth < 1) return;
        var player = api.World.Player?.Entity;
        if (player?.Properties?.Client?.Renderer == null) return;
        var render = api.Render;
        unit = Math.Min(clip.OuterHeight / FrameHeight, clip.OuterWidth / frameWidth);
        float size = (float)(unit / Math.Max(.01, player.Properties.Client.Size));
        center = centerX;
        feet = clip.renderY + clip.OuterHeight + Waist * unit;
        dt = Math.Clamp(dt, 0, .1f);
        elapsed += dt;
        yaw = -MathF.PI / 2 + .18f + .035f * MathF.Sin(elapsed * 1.3f);
        // The game places the feet two size units below the supplied origin.
        void DrawPlayer() => render.RenderEntityToGui(dt, player, center - size, feet - 2 * size,
            unit * .55 + 60, yaw, size, -1);

        render.PushScissor(clip, stacking: true);
        try
        {
            if (player.Properties.Client.Renderer is not EntityPlayerShapeRenderer renderer)
            {
                DrawPlayer();
                return;
            }
            var manager = player.TpAnimManager;
            if (manager?.Animator is not ClientAnimator model || player.AnimManager?.Animator == null) return;
            var animator = Animate(model, player.Properties.Client.AnimationsByMetaCode, action, dt);
            // Flinch away quickly, then ease back while the dialogue gesture continues.
            float t = dodgeTime / DodgeDuration;
            float dodge = t >= 1 ? 0 : MathF.Sin(MathF.PI * t * (2 - t));
            center += direction * dodge * unit * .075;
            feet += dodge * unit * .065;
            yaw += direction * dodge * .22f;
            outfit.Prepare(api, player, model);
            expressions.Advance(dt);
            var head = expressions.Prepare(api, model, renderer);
            ref bool enabled = ref GuiAnimations(renderer);
            bool previous = enabled;
            try
            {
                enabled = true;
                manager.Animator = animator;
                if (head == null) DrawPlayer();
                else expressions.DrawBody(animator, DrawPlayer);
                outfit.Draw(render, head, animator);
            }
            finally
            {
                // Tesselating a changed skin may already have installed a new animator.
                if (manager.Animator == animator) manager.Animator = model;
                enabled = previous;
            }
        }
        catch (Exception ex)
        {
            // A third-party rig must not block the mandatory name prompt.
            failed = true;
            unit = 0;
            api.Logger.Warning("HansJack preview unavailable: {0}", ex);
        }
        finally
        {
            render.PopScissor();
            // RenderEntityToGui leaves the cutout threshold at 0.1. The next
            // 2D draws share its shader and need every nonzero coverage pixel.
            if (render.CurrentActiveShader is { } shader && shader.HasUniform("alphaTest"))
                shader.Uniform("alphaTest", 0f);
        }
    }
}
