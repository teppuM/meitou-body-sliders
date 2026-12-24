using System.Numerics;
using Meitou.Data.Characters;
using Meitou.Simulation;

namespace BodySliders;

public enum BodyZone
{
    MidBelly = 0,
    LowerBelly = 1,
    UpperBelly = 2,
    Chest = 3,
    Shoulders = 4,
    Rear = 5,
    Hips = 6,
    Thighs = 7,
    Calves = 8,
    UpperArms = 9,
    Forearms = 10,
    Neck = 11,
    JawCheeks = 12,
    HandsFeet = 13,
}

public readonly record struct ZoneInfo(
    BodyZone Zone,
    string Key,
    string Label,
    string Hint,
    int Column);

public sealed class BodyProfile
{
    public const int ZoneCount = 14;
    public const int MinZone = -10;
    public const int MaxZone = 25;
    public const int MinScalePct = 0;
    public const int MaxScalePct = 250;

    /// <summary>
    /// The profile layout <see cref="Write"/> writes, for <see cref="Read"/> on the network.
    /// </summary>
    public const int WireVersion = 1;

    public static readonly ZoneInfo[] Zones =
    [
        new(BodyZone.MidBelly,   "mid_belly",   "Midsection",       "Main rounded front of the torso",           0),
        new(BodyZone.LowerBelly, "lower_belly", "Lower Midsection", "Lower front of the torso above the belt",   0),
        new(BodyZone.UpperBelly, "upper_belly", "Upper Midsection", "Upper front of the torso into the ribs",    0),
        new(BodyZone.Chest,      "chest",       "Chest / Bust", "Female bust bones or male chest fullness",  0),
        new(BodyZone.Shoulders,  "shoulders",   "Shoulders",    "Rounded heavy shoulders and upper back",    0),
        new(BodyZone.Rear,       "rear",        "Rear / Seat",  "Glutes and lower back fullness",            0),
        new(BodyZone.Hips,       "hips",        "Waist / Hips", "Side waist and flank fullness",             0),

        new(BodyZone.Thighs,     "thighs",      "Thighs",       "All-round upper leg fullness",              1),
        new(BodyZone.Calves,     "calves",      "Calves",       "All-round lower leg fullness",              1),
        new(BodyZone.UpperArms,  "upper_arms",  "Upper Arms",   "All-round upper arm fullness",              1),
        new(BodyZone.Forearms,   "forearms",    "Forearms",     "All-round forearm fullness",                1),
        new(BodyZone.Neck,       "neck",        "Neck",         "Smooth neck thickness",                     1),
        new(BodyZone.JawCheeks,  "jaw_cheeks",  "Jaw / Cheeks", "Fuller cheeks and softer jawline",          1),
        new(BodyZone.HandsFeet,  "hands_feet",  "Hands & Feet", "Subtle hand and foot fullness",             1),
    ];

    public int ScalePct { get; set; } = 100;
    public int[] Values { get; } = new int[ZoneCount];

    public BodyProfile() { }

    public BodyProfile Clone()
    {
        var copy = new BodyProfile { ScalePct = ScalePct };
        Array.Copy(Values, copy.Values, ZoneCount);
        return copy;
    }

    public int Get(BodyZone z) => Values[(int)z];

    public void Set(BodyZone z, int value) => Values[(int)z] = Math.Clamp(value, MinZone, MaxZone);

    public bool IsNeutral
    {
        get
        {
            if (ScalePct <= 0) return true;
            for (int i = 0; i < ZoneCount; i++)
                if (Values[i] != 0) return false;
            return true;
        }
    }

    public string SummaryLabel()
    {
        if (IsNeutral) return "Vanilla";
        foreach (var (name, preset) in Presets)
            if (Matches(preset)) return name;
        int maxAbs = 0;
        for (int i = 0; i < ZoneCount; i++)
            maxAbs = Math.Max(maxAbs, Math.Abs(Values[i]));
        return ScalePct == 100 ? $"Custom ({maxAbs})" : $"Custom ({ScalePct}%)";
    }

    public bool Matches(BodyProfile other)
    {
        if (ScalePct != other.ScalePct) return false;
        for (int i = 0; i < ZoneCount; i++)
            if (Values[i] != other.Values[i]) return false;
        return true;
    }

    public void HashInto(ref StateHasher hasher)
    {
        hasher.Add(ScalePct);
        for (int i = 0; i < ZoneCount; i++)
            hasher.Add(Values[i]);
    }

    public void Write(BinaryWriter w)
    {
        w.Write(ScalePct);
        for (int i = 0; i < ZoneCount; i++)
            w.Write(Values[i]);
    }

    public static BodyProfile Read(BinaryReader r, int version)
    {
        var p = new BodyProfile { ScalePct = Math.Clamp(r.ReadInt32(), MinScalePct, MaxScalePct) };
        int count = version >= 1 ? ZoneCount : 0;
        for (int i = 0; i < count; i++)
            p.Values[i] = Math.Clamp(r.ReadInt32(), MinZone, MaxZone);
        return p;
    }

    public static readonly (string Name, BodyProfile Profile)[] Presets =
    [
        ("Vanilla",   MakePreset(0, 0, 0, 0, 0, 0, 0,  0, 0, 0, 0, 0, 0, 0)),
        ("Slim",      MakePreset(-3, -2, -2, -2, -2, -2, -2,  -3, -2, -2, -2, -2, -2, 0)),
        ("Stout",     MakePreset(4, 3, 3, 2, 2, 2, 2,  2, 1, 2, 1, 2, 2, 0)),
        ("Portly",    MakePreset(6, 5, 5, 4, 3, 4, 3,  4, 2, 3, 2, 3, 3, 1)),
        ("Corpulent", MakePreset(9, 8, 7, 7, 5, 6, 5,  6, 4, 5, 3, 5, 5, 2)),
        ("Pear",      MakePreset(4, 6, 2, 3, 0, 8, 6,  7, 4, 2, 1, 2, 2, 1)),
        ("Burly",     MakePreset(4, 2, 5, 6, 6, 4, 3,  5, 4, 6, 4, 5, 3, 2)),
    ];

    static BodyProfile MakePreset(
        int midBelly, int lowerBelly, int upperBelly, int chest, int shoulders, int rear, int hips,
        int thighs, int calves, int upperArms, int forearms, int neck, int jawCheeks, int handsFeet)
    {
        var p = new BodyProfile { ScalePct = 100 };
        p.Values[(int)BodyZone.MidBelly] = midBelly;
        p.Values[(int)BodyZone.LowerBelly] = lowerBelly;
        p.Values[(int)BodyZone.UpperBelly] = upperBelly;
        p.Values[(int)BodyZone.Chest] = chest;
        p.Values[(int)BodyZone.Shoulders] = shoulders;
        p.Values[(int)BodyZone.Rear] = rear;
        p.Values[(int)BodyZone.Hips] = hips;
        p.Values[(int)BodyZone.Thighs] = thighs;
        p.Values[(int)BodyZone.Calves] = calves;
        p.Values[(int)BodyZone.UpperArms] = upperArms;
        p.Values[(int)BodyZone.Forearms] = forearms;
        p.Values[(int)BodyZone.Neck] = neck;
        p.Values[(int)BodyZone.JawCheeks] = jawCheeks;
        p.Values[(int)BodyZone.HandsFeet] = handsFeet;
        return p;
    }

    public static bool TryGetPreset(string name, out BodyProfile preset)
    {
        foreach (var (n, p) in Presets)
        {
            if (n.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                preset = p;
                return true;
            }
        }
        preset = null!;
        return false;
    }

    static readonly Vector3 BellyDir = Vector3.Normalize(new Vector3(0f, -0.05f, 1f));
    static readonly Vector3 LowerBellyDir = Vector3.Normalize(new Vector3(0f, -0.09f, 1f));
    static readonly Vector3 UpperBellyDir = Vector3.Normalize(new Vector3(0f, -0.08f, 1f));
    static readonly Vector3 ChestFemaleDir = Vector3.Normalize(new Vector3(0f, -0.22f, 1f));
    static readonly Vector3 ChestMaleDir = Vector3.Normalize(new Vector3(0f, -0.26f, 1f));
    static readonly Vector3 UpperBackDir = Vector3.Normalize(new Vector3(0f, 0.15f, -1f));
    static readonly Vector3 RearDir = Vector3.Normalize(new Vector3(0f, -0.14f, -1f));
    static readonly Vector3 HipLeftDir = Vector3.Normalize(new Vector3(0.85f, -0.08f, 0.45f));
    static readonly Vector3 HipRightDir = Vector3.Normalize(new Vector3(-0.85f, -0.08f, 0.45f));
    // Under-chin pushes gently downward directly beneath the chin bone (Z ~ +0.94), never out of the throat.
    static readonly Vector3 UnderChinDir = Vector3.Normalize(new Vector3(0f, -0.85f, 0.52f));
    static readonly Vector3 CheekLeftDir = Vector3.Normalize(new Vector3(0.85f, -0.24f, 0.46f));
    static readonly Vector3 CheekRightDir = Vector3.Normalize(new Vector3(-0.85f, -0.24f, 0.46f));

    /// <summary>
    /// Converts this profile into ordered LookBulge records tuned for male or female bind-pose anatomy.
    /// Tight X-reach on torso bulges keeps hanging sleeves and wide coats cleaner; strong pushes split cleanly across passes.
    /// </summary>
    public LookBulge[] BuildBulges(bool female)
    {
        if (IsNeutral) return [];

        float s = ScalePct * 0.01f;
        var list = new List<LookBulge>(28);

        // 1. Mid Belly: deep inside spine for spherical dome, tight X reach (~1.90) to spare hanging sleeves & coat sides
        float mid = Get(BodyZone.MidBelly) * s;
        if (MathF.Abs(mid) > 0.01f)
        {
            float zOff = female ? -0.60f : -0.45f;
            float total = mid * 0.23f;
            AddSplit(list, "Bip01 Spine1", new Vector3(0f, -0.08f, zOff), 3.9f, total, 0.98f, BellyDir, new Vector3(0.64f, 1.08f, 1.25f));
        }

        // 2. Lower Belly: tight X reach (~1.85) so coat hems & sleeves beside the hips stay clean
        float low = Get(BodyZone.LowerBelly) * s;
        if (MathF.Abs(low) > 0.01f)
        {
            float total = low * 0.19f;
            AddSplit(list, "Bip01 Spine", new Vector3(0f, 0.80f, -0.32f), 3.5f, total, 0.92f, LowerBellyDir, new Vector3(0.66f, 0.96f, 1.22f));
        }

        // 3. Upper Belly / Rib transition: tight X reach (~1.90)
        float up = Get(BodyZone.UpperBelly) * s;
        if (MathF.Abs(up) > 0.01f)
        {
            float zOff = female ? -0.58f : -0.18f;
            float total = up * 0.16f;
            AddSplit(list, "Bip01 Spine2", new Vector3(0f, 0.25f, zOff), 3.4f, total, 0.92f, UpperBellyDir, new Vector3(0.70f, 0.96f, 1.18f));
        }

        // 4. Chest / Breasts (female breast bones vs male paired pectoral offsets)
        float chest = Get(BodyZone.Chest) * s;
        if (MathF.Abs(chest) > 0.01f)
        {
            if (female)
            {
                float total = chest * 0.14f;
                AddSplit(list, "L Boob", new Vector3(0f, 0f, -0.45f), 1.95f, total, 0.62f, ChestFemaleDir, new Vector3(0.75f, 0.92f, 1.18f));
                AddSplit(list, "R Boob", new Vector3(0f, 0f, -0.45f), 1.95f, total, 0.62f, ChestFemaleDir, new Vector3(0.75f, 0.92f, 1.18f));
            }
            else
            {
                float total = chest * 0.15f;
                AddSplit(list, "Bip01 Spine2", new Vector3(0.68f, 0.85f, -0.05f), 2.1f, total, 0.65f, ChestMaleDir, new Vector3(0.72f, 0.85f, 1.15f));
                AddSplit(list, "Bip01 Spine2", new Vector3(-0.68f, 0.85f, -0.05f), 2.1f, total, 0.65f, ChestMaleDir, new Vector3(0.72f, 0.85f, 1.15f));
            }
        }

        // 5. Shoulders & Upper Back
        float sh = Get(BodyZone.Shoulders) * s;
        if (MathF.Abs(sh) > 0.01f)
        {
            float armPush = sh * 0.085f;
            AddSplit(list, "Bip01 L UpperArm", new Vector3(0.08f, 0.18f, 0f), 1.50f, armPush, 0.55f, Vector3.Zero, new Vector3(0.88f, 0.85f, 0.92f));
            AddSplit(list, "Bip01 R UpperArm", new Vector3(-0.08f, 0.18f, 0f), 1.50f, armPush, 0.55f, Vector3.Zero, new Vector3(0.88f, 0.85f, 0.92f));
            float backZ = female ? -0.15f : 0.25f;
            AddSplit(list, "Bip01 Spine2", new Vector3(0f, 1.15f, backZ), 2.6f, sh * 0.10f, 0.72f, UpperBackDir, new Vector3(0.68f, 0.90f, 1.05f));
        }

        // 6. Rear / Seat: tightened X reach (~1.90) to avoid dragging outer coat tails or hands
        float rear = Get(BodyZone.Rear) * s;
        if (MathF.Abs(rear) > 0.01f)
        {
            float total = rear * 0.16f;
            AddSplit(list, "Bip01 Pelvis", new Vector3(0f, -0.55f, 0.35f), 3.1f, total, 0.78f, RearDir, new Vector3(0.60f, 0.95f, 1.15f));
        }

        // 7. Waist / Hips / Flanks (tight X reach to keep hanging hands and loose sleeves clear)
        float hips = Get(BodyZone.Hips) * s;
        if (MathF.Abs(hips) > 0.01f)
        {
            float push = hips * 0.11f;
            AddSplit(list, "Bip01 Spine", new Vector3(0.22f, 0.65f, 0.15f), 1.70f, push, 0.55f, HipLeftDir, new Vector3(0.76f, 1.02f, 0.95f));
            AddSplit(list, "Bip01 Spine", new Vector3(-0.22f, 0.65f, 0.15f), 1.70f, push, 0.55f, HipRightDir, new Vector3(0.76f, 1.02f, 0.95f));
        }

        // 8. Thighs (centered mid-lower thigh so hanging hands stay clear)
        float th = Get(BodyZone.Thighs) * s;
        if (MathF.Abs(th) > 0.01f)
        {
            float push = th * 0.10f;
            AddSplit(list, "Bip01 L Thigh", new Vector3(0f, -2.00f, 0f), 1.55f, push, 0.50f, Vector3.Zero, new Vector3(0.76f, 1.45f, 0.95f));
            AddSplit(list, "Bip01 R Thigh", new Vector3(0f, -2.00f, 0f), 1.55f, push, 0.50f, Vector3.Zero, new Vector3(0.76f, 1.45f, 0.95f));
        }

        // 9. Calves
        float ca = Get(BodyZone.Calves) * s;
        if (MathF.Abs(ca) > 0.01f)
        {
            float push = ca * 0.085f;
            AddSplit(list, "Bip01 L Calf", new Vector3(0f, -1.75f, -0.08f), 1.40f, push, 0.45f, Vector3.Zero, new Vector3(0.78f, 1.45f, 0.92f));
            AddSplit(list, "Bip01 R Calf", new Vector3(0f, -1.75f, -0.08f), 1.40f, push, 0.45f, Vector3.Zero, new Vector3(0.78f, 1.45f, 0.92f));
        }

        // 10. Upper Arms
        float ua = Get(BodyZone.UpperArms) * s;
        if (MathF.Abs(ua) > 0.01f)
        {
            float push = ua * 0.075f;
            AddSplit(list, "Bip01 L UpperArm", new Vector3(0.10f, -1.35f, 0f), 1.15f, push, 0.38f, Vector3.Zero, new Vector3(0.76f, 1.38f, 0.88f));
            AddSplit(list, "Bip01 R UpperArm", new Vector3(-0.10f, -1.35f, 0f), 1.15f, push, 0.38f, Vector3.Zero, new Vector3(0.76f, 1.38f, 0.88f));
        }

        // 11. Forearms
        float fa = Get(BodyZone.Forearms) * s;
        if (MathF.Abs(fa) > 0.01f)
        {
            float push = fa * 0.060f;
            AddSplit(list, "Bip01 L Forearm", new Vector3(0.05f, -1.40f, 0f), 0.98f, push, 0.32f, Vector3.Zero, new Vector3(0.76f, 1.38f, 0.85f));
            AddSplit(list, "Bip01 R Forearm", new Vector3(-0.05f, -1.40f, 0f), 0.98f, push, 0.32f, Vector3.Zero, new Vector3(0.76f, 1.38f, 0.85f));
        }

        // 12. Neck (smooth wide all-round thickening)
        float nk = Get(BodyZone.Neck) * s;
        if (MathF.Abs(nk) > 0.01f)
        {
            float zOff = female ? -0.25f : -0.15f;
            AddSplit(list, "Bip01 Neck", new Vector3(0f, 0.25f, zOff), 1.85f, nk * 0.055f, 0.55f, Vector3.Zero, new Vector3(1.15f, 0.88f, 1.05f));
        }

        // 13. Jaw / Cheeks: sits high along cheeks & jaw corners (Y ~ 17.3) and gently under chin tip (Z ~ +0.94),
        // completely above and ahead of the throat (Y ~ 16.6, Z ~ +0.45) so it never makes an Adam's apple!
        float jaw = Get(BodyZone.JawCheeks) * s;
        if (MathF.Abs(jaw) > 0.01f)
        {
            float cheekY = female ? -0.08f : -0.05f;
            float cheekZ = female ? 0.18f : 0.55f;
            float chinY = female ? -0.40f : -0.32f;
            float chinZ = female ? 0.42f : 0.80f;

            AddSplit(list, "Bip01 Head", new Vector3(0.46f, cheekY, cheekZ), 0.85f, jaw * 0.048f, 0.25f, CheekLeftDir, new Vector3(1.00f, 0.70f, 0.90f));
            AddSplit(list, "Bip01 Head", new Vector3(-0.46f, cheekY, cheekZ), 0.85f, jaw * 0.048f, 0.25f, CheekRightDir, new Vector3(1.00f, 0.70f, 0.90f));
            AddSplit(list, "Bip01 Head", new Vector3(0f, chinY, chinZ), 0.62f, jaw * 0.032f, 0.16f, UnderChinDir, new Vector3(1.15f, 0.60f, 0.85f));
        }

        // 14. Hands & Feet
        float hf = Get(BodyZone.HandsFeet) * s;
        if (MathF.Abs(hf) > 0.01f)
        {
            float hp = hf * 0.045f;
            float fp = hf * 0.055f;
            AddSplit(list, "Bip01 L Hand", new Vector3(0f, -0.55f, 0f), 0.85f, hp, 0.30f, Vector3.Zero, Vector3.One);
            AddSplit(list, "Bip01 R Hand", new Vector3(0f, -0.55f, 0f), 0.85f, hp, 0.30f, Vector3.Zero, Vector3.One);
            AddSplit(list, "Bip01 L Foot", new Vector3(0f, -0.40f, 0.70f), 1.15f, fp, 0.35f, Vector3.Zero, new Vector3(0.85f, 0.75f, 1.25f));
            AddSplit(list, "Bip01 R Foot", new Vector3(0f, -0.40f, 0.70f), 1.15f, fp, 0.35f, Vector3.Zero, new Vector3(0.85f, 0.75f, 1.25f));
        }

        return [.. list];
    }

    static void AddSplit(List<LookBulge> list, string bone, Vector3 offset, float radius, float totalPush, float perPassCap, Vector3 dir, Vector3 stretch)
    {
        float abs = MathF.Abs(totalPush);
        if (abs <= perPassCap)
        {
            list.Add(new(bone, offset, radius, totalPush) { Direction = dir, Stretch = stretch });
            return;
        }
        int passes = Math.Clamp((int)MathF.Ceiling(abs / perPassCap), 2, 8);
        float each = totalPush / passes;
        for (int i = 0; i < passes; i++)
        {
            float shift = i * 0.14f;
            var off = dir == Vector3.Zero ? offset : offset + dir * shift;
            float rad = radius * (1f - MathF.Min(0.24f, i * 0.03f));
            list.Add(new(bone, off, rad, each) { Direction = dir, Stretch = stretch });
        }
    }
}
