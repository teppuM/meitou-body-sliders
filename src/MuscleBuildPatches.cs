using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Characters;
using Meitou.Game.Rendering.Frame;
using Meitou.Modding;

namespace BodySliders;

/// <summary>
/// Harmony render-path patches that apply per-character muscle definition and muscle bulk overrides from look records.
/// Keeping the override at draw time leaves the simulation's <c>BodyBuild</c> untouched so switching back to "From Skills" in the
/// character editor previews the character's true stat-driven muscles immediately, with zero simulation or state-hash impact and
/// automatic multiplayer sync through the replicated look record.
/// </summary>
internal static class MuscleBuildPatches
{
    static Func<object, CharacterAppearance?>? s_assetAppearance;

    public static void Register(ModContext context)
    {
        var gameAssembly = typeof(ModContext).Assembly;
        var active = new List<string>(3);

        TryPatchDrawn(context, gameAssembly, active);
        TryPatchAddDistant(context, gameAssembly, active);
        TryPatchApplyBuild(context, gameAssembly, active);

        if (active.Count > 0)
            context.Log($"Body Sliders: muscle override patches active ({string.Join(", ", active)}).");
        else
            context.LogError("Body Sliders: no muscle override patch targets were found in this game build.");
    }

    static void TryPatchDrawn(ModContext context, Assembly gameAssembly, List<string> active)
    {
        try
        {
            var feedType = gameAssembly.GetType("Meitou.Game.Host.WorldSync.CharacterFeed");
            var drawn = feedType?.GetMethod("Drawn", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (drawn is null || drawn.ReturnType != typeof(CharacterInstance))
            {
                context.LogError("Body Sliders: CharacterFeed.Drawn not found; skipping in-reach muscle override patch.");
                return;
            }

            var postfix = typeof(MuscleBuildPatches).GetMethod(nameof(DrawnPostfix), BindingFlags.Static | BindingFlags.NonPublic);
            context.Harmony.Patch(drawn, postfix: new HarmonyMethod(postfix));
            active.Add("drawn");
        }
        catch (Exception ex)
        {
            context.LogError($"Body Sliders: failed to patch CharacterFeed.Drawn: {ex.GetType().Name}: {ex.Message}");
        }
    }

    static void TryPatchAddDistant(ModContext context, Assembly gameAssembly, List<string> active)
    {
        try
        {
            var feedType = gameAssembly.GetType("Meitou.Game.Host.WorldSync.CharacterFeed");
            var addDistant = feedType?.GetMethod("AddDistant", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (addDistant is null)
            {
                context.LogError("Body Sliders: CharacterFeed.AddDistant not found; skipping distant muscle override patch.");
                return;
            }

            var prefix = typeof(MuscleBuildPatches).GetMethod(nameof(AddDistantPrefix), BindingFlags.Static | BindingFlags.NonPublic);
            var postfix = typeof(MuscleBuildPatches).GetMethod(nameof(AddDistantPostfix), BindingFlags.Static | BindingFlags.NonPublic);
            context.Harmony.Patch(addDistant, prefix: new HarmonyMethod(prefix), postfix: new HarmonyMethod(postfix));
            active.Add("distant");
        }
        catch (Exception ex)
        {
            context.LogError($"Body Sliders: failed to patch CharacterFeed.AddDistant: {ex.GetType().Name}: {ex.Message}");
        }
    }

    static void TryPatchApplyBuild(ModContext context, Assembly gameAssembly, List<string> active)
    {
        try
        {
            var rendererType = gameAssembly.GetType("Meitou.Game.Rendering.Characters.CharacterRenderer");
            var applyBuild = rendererType?.GetMethod("ApplyBuild", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (applyBuild is null)
            {
                context.LogError("Body Sliders: CharacterRenderer.ApplyBuild not found; skipping renderer fallback patch.");
                return;
            }

            var parameters = applyBuild.GetParameters();
            if (parameters.Length != 2 || parameters[1].ParameterType != typeof(BodyBuild))
            {
                context.LogError("Body Sliders: CharacterRenderer.ApplyBuild signature mismatch; skipping renderer fallback patch.");
                return;
            }

            s_assetAppearance = BuildAppearanceGetter(parameters[0].ParameterType);
            if (s_assetAppearance is null)
            {
                context.LogError("Body Sliders: CharacterAsset.Appearance member not found; skipping renderer fallback patch.");
                return;
            }

            var prefix = typeof(MuscleBuildPatches).GetMethod(nameof(ApplyBuildPrefix), BindingFlags.Static | BindingFlags.NonPublic);
            context.Harmony.Patch(applyBuild, prefix: new HarmonyMethod(prefix));
            active.Add("renderer");

            // Newer builds check HasBuild on worker threads in CharacterRenderer.Find; patching it alongside ApplyBuild keeps
            // title-screen and fallback instances on the parallel fast path (absent on older builds like 0.36.0).
            var hasBuild = rendererType?.GetMethod("HasBuild", BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (hasBuild is not null)
            {
                var hbParams = hasBuild.GetParameters();
                if (hbParams.Length == 2 && hbParams[0].ParameterType == parameters[0].ParameterType && hbParams[1].ParameterType == typeof(BodyBuild))
                {
                    context.Harmony.Patch(hasBuild, prefix: new HarmonyMethod(prefix));
                    active.Add("has-build");
                }
            }
        }
        catch (Exception ex)
        {
            context.LogError($"Body Sliders: failed to patch CharacterRenderer.ApplyBuild: {ex.GetType().Name}: {ex.Message}");
        }
    }

    static Func<object, CharacterAppearance?>? BuildAppearanceGetter(Type assetType)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        MemberInfo? member = (MemberInfo?)assetType.GetField("Appearance", flags)
            ?? assetType.GetProperty("Appearance", flags);
        if (member is null) return null;

        var param = Expression.Parameter(typeof(object), "asset");
        var cast = Expression.Convert(param, assetType);
        var access = Expression.MakeMemberAccess(cast, member);
        var result = Expression.Convert(access, typeof(CharacterAppearance));
        return Expression.Lambda<Func<object, CharacterAppearance?>>(result, param).Compile();
    }

    static void DrawnPostfix(CharacterAppearance look, ref CharacterInstance __result)
    {
        if (MuscleOverride.TryApplyNullable(look, __result.Build, out var overridden))
            __result = __result with { Build = overridden };
    }

    static void AddDistantPrefix(CharacterDrawList list, out int __state)
    {
        __state = list.Distant.Count;
    }

    static void AddDistantPostfix(CharacterDrawList list, int __state)
    {
        var distant = list.Distant;
        for (int i = __state; i < distant.Count; i++)
        {
            var inst = distant[i];
            if (inst.Build is { } build && MuscleOverride.TryApply(inst.Appearance, in build, out var overridden))
                distant[i] = inst with { Build = overridden };
        }
    }

    static void ApplyBuildPrefix(object? asset, ref BodyBuild build)
    {
        if (asset is null || s_assetAppearance is null) return;
        var look = s_assetAppearance(asset);
        if (MuscleOverride.TryApply(look, in build, out var overridden))
            build = overridden;
    }
}
