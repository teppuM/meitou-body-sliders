using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace BodySliders;

/// <summary>
/// Adds Body Sliders to the Character Editor's Body tab (new-game creation and Plastic Surgeons).
/// On a game with live editor shapes (<see cref="LiveEditorShapes"/>) the values are the look's base shape, drawn live in the preview and in the
/// world, and the world layer adds to them; on an older game they are copied into the world layer on first sight.
/// Reads and migrates legacy <c>fat_prototype:*</c> keys transparently so saves and exported body files made with the prototype keep their shapes.
/// </summary>
internal static class BodyEditorHooks
{
    public const string KeyPreset = "preset";

    static readonly LookChoice[] PresetChoices =
    [
        new("none", "Custom / Sliders") { Description = "Use the individual sliders below." },
        new("slim", "Slim") { Description = "Leaner torso, limbs, and jaw." },
        new("stout", "Stout") { Description = "A rounder midsection and gentle fullness." },
        new("portly", "Portly") { Description = "A fuller midsection, heavier chest, fuller limbs." },
        new("corpulent", "Corpulent") { Description = "A heavy midsection and full body." },
        new("pear", "Pear") { Description = "Heavier lower midsection, hips, rear, and thighs." },
        new("burly", "Burly") { Description = "Broad shoulders, thick arms, heavy chest and midsection." },
    ];

    static readonly LookChoice[] DefinitionModeChoices =
    [
        new(MuscleOverride.ModeSkills, "From Skills") { Description = "Normal Kenshi behavior: increases with Athletics, Swimming, Dexterity, and Martial Arts." },
        new(MuscleOverride.ModeOff, "Off") { Description = "Turns off skill-driven muscle definition completely." },
        new(MuscleOverride.ModeCustom, "Custom") { Description = "Locks muscle definition at the slider value below, regardless of skills." },
    ];

    static readonly LookChoice[] BulkModeChoices =
    [
        new(MuscleOverride.ModeSkills, "From Skills") { Description = "Normal Kenshi behavior: widens the body with Strength, Weapon Smithing, and Armour Smithing." },
        new(MuscleOverride.ModeOff, "Off") { Description = "Turns off skill-driven muscle bulk completely (neutral build)." },
        new(MuscleOverride.ModeCustom, "Custom") { Description = "Locks muscle bulk at the slider value below, regardless of skills." },
    ];

    /// <summary>
    /// The presets with their names and descriptions in the player's language (fixed for the process, so built once).
    /// </summary>
    static LookChoice[] ShownPresets => s_shownPresets ??= TranslateChoices(PresetChoices);
    static LookChoice[] ShownDefinitionModes => s_shownDefinitionModes ??= TranslateChoices(DefinitionModeChoices);
    static LookChoice[] ShownBulkModes => s_shownBulkModes ??= TranslateChoices(BulkModeChoices);

    static LookChoice[]? s_shownPresets;
    static LookChoice[]? s_shownDefinitionModes;
    static LookChoice[]? s_shownBulkModes;

    static LookChoice[] TranslateChoices(LookChoice[] choices) =>
        [.. choices.Select(c => c with { Caption = BodySlidersMod.Tr(c.Caption), Description = c.Description is { } d ? BodySlidersMod.Tr(d) : null })];

    public static void Register(ModContext context)
    {
        context.AddEditorRows(ctx => BuildRows(ctx));
    }

    static IEnumerable<LookRow> BuildRows(LookRowContext ctx)
    {
        if (LiveEditorShapes.Supported)
        {
            yield return LookRow.Header(EditorTab.Body, BodySlidersMod.Tr("Body Sliders"));
            yield return LookRow.Text(EditorTab.Body, BodySlidersMod.Tr("The character's base body shape, shown live in the preview."));
        }
        else
        {
            yield return LookRow.Header(EditorTab.Body, BodySlidersMod.Tr("Body Sliders (In-World)"));
            yield return LookRow.Text(EditorTab.Body, BodySlidersMod.Tr("Applied live in the world (not shown in editor preview yet)."));
        }

        string defaultPreset = ReadValidLegacyPresetId(ctx.Look) ?? "none";
        yield return LookRow.Pick(EditorTab.Body, KeyPreset, BodySlidersMod.Tr("Body Preset"), ShownPresets, defaultPreset);

        string? activePreset = TryReadPresetId(ctx.Look, out var currentPreset) ? FindCanonicalPresetId(currentPreset) : null;
        if (activePreset is null || activePreset == "none")
        {
            foreach (var z in BodyProfile.Zones)
            {
                int defaultVal = ReadLegacySliderDefault(ctx.Look, z.Key);
                yield return LookRow.Slider(EditorTab.Body, z.Key, BodySlidersMod.Tr(z.Label), BodyProfile.MinZone, BodyProfile.MaxZone, defaultVal);
            }
        }

        if (ctx.Race.GetBool("is robot"))
            yield break;

        yield return LookRow.Header(EditorTab.Body, BodySlidersMod.Tr("Muscle Overrides"));
        yield return LookRow.Text(EditorTab.Body, BodySlidersMod.Tr("Override how skills and strength change muscle lines and bulk."));

        yield return LookRow.Pick(
            EditorTab.Body,
            MuscleOverride.KeyDefinitionMode,
            BodySlidersMod.Tr("Muscle Definition"),
            ShownDefinitionModes,
            MuscleOverride.ModeSkills);

        var muscle = MuscleOverride.ReadFromRecord(ctx.Look);
        if (muscle.DefinitionMode == MuscleMode.Custom)
        {
            yield return LookRow.Slider(
                EditorTab.Body,
                MuscleOverride.KeyDefinitionPct,
                BodySlidersMod.Tr("Definition Level"),
                MuscleOverride.MinPct,
                MuscleOverride.MaxPct,
                MuscleOverride.DefaultCustomPct);
        }

        yield return LookRow.Pick(
            EditorTab.Body,
            MuscleOverride.KeyBulkMode,
            BodySlidersMod.Tr("Muscle Bulk"),
            ShownBulkModes,
            MuscleOverride.ModeSkills);

        if (muscle.BulkMode == MuscleMode.Custom)
        {
            yield return LookRow.Slider(
                EditorTab.Body,
                MuscleOverride.KeyBulkPct,
                BodySlidersMod.Tr("Bulk Level"),
                MuscleOverride.MinPct,
                MuscleOverride.MaxPct,
                MuscleOverride.DefaultCustomPct);
        }
    }

    public static BodyProfile? ReadFromLook(FcsRecord? look)
    {
        if (look is null) return null;

        if (TryReadPresetId(look, out var presetId) &&
            !string.IsNullOrEmpty(presetId) &&
            !presetId.Equals("none", StringComparison.OrdinalIgnoreCase) &&
            BodyProfile.TryGetPreset(presetId, out var preset))
        {
            return preset.Clone();
        }

        BodyProfile? p = null;
        foreach (var z in BodyProfile.Zones)
        {
            int val = ReadZone(look, z.Key);
            if (val != 0)
            {
                p ??= new BodyProfile();
                p.Set(z.Zone, val);
            }
        }
        return p;
    }

    /// <summary>
    /// Moves any legacy <c>fat_prototype:*</c> keys on a mutable per-character look record into <c>body_sliders:*</c> without overwriting keys
    /// already written under <c>body_sliders:*</c>, and removes the legacy keys. Returns true when the record changed.
    /// </summary>
    public static bool MigrateLegacyKeys(FcsRecord? look)
    {
        if (look is null) return false;

        bool migrated = false;

        string legacyPresetKey = ModLooks.KeyOf(BodySlidersMod.LegacyModId, KeyPreset);
        if (look.Strings.TryGetValue(legacyPresetKey, out var legacyPreset))
        {
            string currentPresetKey = ModLooks.KeyOf(BodySlidersMod.ModId, KeyPreset);
            if (!look.Strings.ContainsKey(currentPresetKey))
                look.Strings[currentPresetKey] = legacyPreset;
            look.Strings.Remove(legacyPresetKey);
            migrated = true;
        }

        foreach (var z in BodyProfile.Zones)
        {
            string legacyZoneKey = ModLooks.KeyOf(BodySlidersMod.LegacyModId, z.Key);
            if (!look.Ints.TryGetValue(legacyZoneKey, out int legacyVal)) continue;

            string currentZoneKey = ModLooks.KeyOf(BodySlidersMod.ModId, z.Key);
            if (!look.Ints.ContainsKey(currentZoneKey))
                look.Ints[currentZoneKey] = legacyVal;
            look.Ints.Remove(legacyZoneKey);
            migrated = true;
        }

        return migrated;
    }

    static bool TryReadPresetId(FcsRecord look, out string? presetId)
    {
        if (look.Strings.TryGetValue(ModLooks.KeyOf(BodySlidersMod.ModId, KeyPreset), out presetId))
            return true;
        if (look.Strings.TryGetValue(ModLooks.KeyOf(BodySlidersMod.LegacyModId, KeyPreset), out presetId))
            return true;
        presetId = null;
        return false;
    }

    static int ReadZone(FcsRecord look, string zoneKey)
    {
        if (look.Ints.TryGetValue(ModLooks.KeyOf(BodySlidersMod.ModId, zoneKey), out int current))
            return current;
        if (look.Ints.TryGetValue(ModLooks.KeyOf(BodySlidersMod.LegacyModId, zoneKey), out int legacy))
            return legacy;
        return 0;
    }

    static string? FindCanonicalPresetId(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var choice in PresetChoices)
            if (choice.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                return choice.Id;
        return null;
    }

    static string? ReadValidLegacyPresetId(FcsRecord look)
    {
        if (look.Strings.ContainsKey(ModLooks.KeyOf(BodySlidersMod.ModId, KeyPreset)))
            return null;
        if (!look.Strings.TryGetValue(ModLooks.KeyOf(BodySlidersMod.LegacyModId, KeyPreset), out var legacy))
            return null;
        return FindCanonicalPresetId(legacy);
    }

    static int ReadLegacySliderDefault(FcsRecord look, string zoneKey)
    {
        if (look.Ints.ContainsKey(ModLooks.KeyOf(BodySlidersMod.ModId, zoneKey)))
            return 0;
        if (!look.Ints.TryGetValue(ModLooks.KeyOf(BodySlidersMod.LegacyModId, zoneKey), out int legacy))
            return 0;
        return Math.Clamp(legacy, BodyProfile.MinZone, BodyProfile.MaxZone);
    }
}
