using System.Globalization;
using System.Numerics;
using Meitou.Data.Characters;
using Meitou.Modding;
using Meitou.Simulation;

namespace BodySliders;

public sealed class BodySlidersMod : IMod
{
    public const string ModId = "body_sliders";

    /// <summary>
    /// Previous prototype mod id, grandfathered when reading and migrating character look records.
    /// </summary>
    public const string LegacyModId = "fat_prototype";

    internal static ModLookBulges? BodyLayer { get; private set; }
    internal static Action<string>? Logger { get; private set; }

    static ModContext? s_context;

    /// <summary>
    /// <paramref name="english"/> in the player's language: the mod's catalogue (locale/&lt;code&gt;/LC_MESSAGES/body_sliders.po), else as written.
    /// </summary>
    internal static string Tr(string english) => s_context?.Tr(english) ?? english;

    public void Initialize(ModContext context)
    {
        s_context = context;
        context.AddTranslations(ModId);
        Logger = context.Log;
        BodyShaperSystem.Context = context;
        BodyLayer = context.AddLookBulges();
        LiveEditorShapes.Register(context);
        MuscleBuildPatches.Register(context);

        context.AddSystem(ModId, _ => new BodyShaperSystem(), SystemAnchor.End);
        BodyShaperNetwork.Register(context);
        context.AddFrame(frame => ShaperState.Take(frame.Snapshot));
        BodyEditorHooks.Register(context);

        const string usage = "body <list | preset <name> [scalePct] | clear | info | zone <key> <value> | add <bone> <ox> <oy> <oz> <rad> <push> <dx> <dy> <dz> <sx> <sy> <sz> [along]> [c:slot.gen ...]";
        context.AddConsoleCommand(
            "body",
            usage,
            "Testing: body shape presets on selected or named characters, drawn on top of their editor shape.",
            HandleCommand);
        context.AddConsoleCommand(
            "fat",
            usage,
            "Alias for 'body' (legacy prototype command name).",
            HandleCommand);

        context.Log("Body Sliders 0.6.0 loaded.");
    }

    static string HandleCommand(ConsoleCommandContext cmd)
    {
        var named = new List<CharacterId>();
        var args = new List<string>();
        foreach (var a in cmd.Arguments)
        {
            if (TryParseId(a, out var id)) named.Add(id);
            else args.Add(a);
        }

        if (args.Count == 0)
            return "Usage: body <list | preset <name> [scalePct] | clear | info | zone <key> <value> | add ...> [c:slot.gen ...]";

        string verb = args[0].ToLowerInvariant();
        if (verb == "list")
            return "Presets: " + string.Join(", ", BodyProfile.Presets.Select(p => p.Name));

        var targets = named.Count > 0 ? named.ToArray() : cmd.Selected.ToArray();
        if (targets.Length == 0)
            return "No character selected.";

        switch (verb)
        {
            case "preset":
            {
                if (args.Count < 2)
                    return "Specify preset: " + string.Join(", ", BodyProfile.Presets.Select(p => p.Name));
                string name = args[1];
                if (!BodyProfile.TryGetPreset(name, out _))
                    return $"Unknown preset '{name}'. Available: {string.Join(", ", BodyProfile.Presets.Select(p => p.Name))}";
                int scalePct = 100;
                if (args.Count >= 3)
                {
                    if (!TryParse(args[2], out float s)) return $"Bad scale '{args[2]}'.";
                    scalePct = s <= 3f ? (int)MathF.Round(s * 100f) : (int)MathF.Round(s);
                }
                cmd.Enqueue(new ApplyPresetByIdCommand(targets, name, scalePct) { Tick = cmd.Tick + 1 });
                return $"Queued preset '{name}' (scale={scalePct}%) on {targets.Length} character(s).";
            }

            case "clear":
                cmd.Enqueue(new ClearByIdCommand(targets) { Tick = cmd.Tick + 1 });
                return $"Queued clear on {targets.Length} character(s).";

            case "info":
            {
                var lines = new List<string>();
                foreach (var cid in targets)
                {
                    if (ShaperState.Find(cid) is { } s)
                    {
                        string muscle = ShaperState.MuscleSummary(cid);
                        string suffix = string.IsNullOrEmpty(muscle) ? "" : " " + muscle;
                        lines.Add($"{s.Name} ({(s.Female ? "F" : "M")}): {s.Profile.SummaryLabel()} scale={s.Profile.ScalePct}% drawn={ShaperState.DrawnBulges(cid)}{suffix}");
                    }
                    else
                        lines.Add($"{cid}: not tracked yet");
                }
                return string.Join(" | ", lines);
            }

            case "zone":
            {
                if (args.Count < 3) return "Usage: body zone <key> <value>";
                var info = BodyProfile.Zones.FirstOrDefault(z => z.Key.Equals(args[1], StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrEmpty(info.Key)) return $"Unknown zone '{args[1]}'.";
                if (!int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
                    return $"Bad value '{args[2]}'.";
                int queued = 0;
                foreach (var cid in targets)
                {
                    if (ShaperState.Find(cid) is not { } s) continue;
                    var next = s.Profile.Clone();
                    next.Set(info.Zone, val);
                    cmd.Enqueue(new SetProfileCommand(s.LastingId, next) { Tick = cmd.Tick + 1 });
                    queued++;
                }
                return $"Queued {info.Label}={val} on {queued} character(s).";
            }

            case "add":
            {
                if (args.Count < 13)
                    return "Usage: body add <bone_with_underscores> <ox> <oy> <oz> <rad> <push> <dx> <dy> <dz> <sx> <sy> <sz> [along]";
                string bone = args[1].Replace('_', ' ');
                if (!TryParse(args[2], out float ox) || !TryParse(args[3], out float oy) || !TryParse(args[4], out float oz) ||
                    !TryParse(args[5], out float rad) || !TryParse(args[6], out float push) ||
                    !TryParse(args[7], out float dx) || !TryParse(args[8], out float dy) || !TryParse(args[9], out float dz) ||
                    !TryParse(args[10], out float sx) || !TryParse(args[11], out float sy) || !TryParse(args[12], out float sz))
                    return "Failed to parse numeric arguments.";
                bool along = args.Count >= 14 && args[13].Equals("along", StringComparison.OrdinalIgnoreCase);
                var bulge = new LookBulge(bone, new Vector3(ox, oy, oz), rad, push)
                {
                    Direction = new Vector3(dx, dy, dz),
                    Stretch = new Vector3(sx, sy, sz),
                    AlongBone = along
                };
                if (bulge.Problem() is { } prob)
                    return $"Invalid bulge: {prob}";
                cmd.Enqueue(new AppendRawBulgeCommand(targets, bulge) { Tick = cmd.Tick + 1 });
                return $"Queued raw bulge on '{bone}' (push={push:F2}, rad={rad:F2}) for {targets.Length} character(s).";
            }

            default:
                return $"Unknown subcommand '{verb}'.";
        }
    }

    /// <summary>
    /// A character named as the channel and console write it (<c>c:slot.generation</c>), so a command can name characters it has not selected.
    /// </summary>
    static bool TryParseId(string s, out CharacterId id)
    {
        id = CharacterId.None;
        if (!s.StartsWith("c:", StringComparison.Ordinal)) return false;
        var parts = s[2..].Split('.');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int slot)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int generation)) return false;
        id = new CharacterId(slot, generation);
        return true;
    }

    static bool TryParse(string s, out float value) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
