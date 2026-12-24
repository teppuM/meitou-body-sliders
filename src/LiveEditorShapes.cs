using System.Reflection;
using Meitou.Data.Characters;
using Meitou.Modding;

namespace BodySliders;

/// <summary>
/// The engine's live editor body shapes (<c>LookExtras.Bulges</c>), found by reflection so one build runs on releases without them (the editor
/// values are then copied into the mod's world layer the first time a character is seen) and on games that have them (the editor values are
/// drawn as the look's own shape, live in the creation and plastic surgeon preview). The layer is never marked hideable, so the editor shows no
/// extra button.
/// </summary>
internal static class LiveEditorShapes
{
    /// <summary>
    /// <c>LookExtras.Bulges</c>, or null on a game without live editor shapes.
    /// </summary>
    static readonly PropertyInfo? s_bulges = FindBulges();

    /// <summary>
    /// Whether the game draws <c>LookExtras.Bulges</c>, so the editor's sliders shape the preview live.
    /// </summary>
    public static bool Supported => s_bulges is not null;

    /// <summary>
    /// Draws the editor's Body Sliders values as the look's own shape where the game can, and logs which mode it found.
    /// </summary>
    public static void Register(ModContext context)
    {
        if (!Supported)
        {
            context.Log("Body Sliders: this game has no live editor body shapes; editor values are copied into the world layer.");
            return;
        }

        context.AddLookExtras(Extras);
        context.Log("Body Sliders: live editor body shapes on.");
    }

    /// <summary>
    /// The editor values on a look as its bulges; null when it has none.
    /// </summary>
    static LookExtras? Extras(LookExtrasContext context)
    {
        if (BodyEditorHooks.ReadFromLook(context.Look) is not { IsNeutral: false } profile) return null;

        var bulges = profile.BuildBulges(context.Female);
        if (bulges.Length == 0) return null;

        var extras = new LookExtras();
        s_bulges!.SetValue(extras, (IReadOnlyList<LookBulge>)bulges);
        return extras;
    }

    static PropertyInfo? FindBulges()
    {
        var property = typeof(LookExtras).GetProperty("Bulges", BindingFlags.Public | BindingFlags.Instance);
        return property is { CanWrite: true } && property.PropertyType == typeof(IReadOnlyList<LookBulge>) ? property : null;
    }
}
