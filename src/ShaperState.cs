using Meitou.Simulation;

namespace BodySliders;

/// <summary>
/// A character as the panel and console show it: who it is, from the snapshot, and its in-world profile (neutral when it has none).
/// </summary>
public sealed record CharacterSummary(ulong LastingId, CharacterId Id, string Name, bool Female, bool Animal, BodyProfile Profile);

/// <summary>
/// What the interface reads, on the host and on a joined player's game alike: the latest snapshot and the profiles published into it
/// (<see cref="ShaperProfiles"/>, sent to joined players as a snapshot extra). Set once a frame on the host's thread.
/// </summary>
static class ShaperState
{
    /// <summary>
    /// The snapshot of the last frame, or null before the first.
    /// </summary>
    static volatile WorldSnapshot? s_snapshot;

    /// <summary>
    /// The profiles of the last frame's snapshot.
    /// </summary>
    static volatile ShaperProfiles s_profiles = ShaperProfiles.Empty;

    /// <summary>
    /// Takes the frame's snapshot and its profiles (kept from the last frame when a snapshot carries none yet).
    /// </summary>
    public static void Take(WorldSnapshot snapshot)
    {
        s_snapshot = snapshot;
        if (snapshot.Extra<ShaperProfiles>() is { } profiles) s_profiles = profiles;
    }

    /// <summary>
    /// The character with this lasting id in the last snapshot, or null.
    /// </summary>
    public static CharacterSummary? Find(ulong lastingId)
    {
        if (lastingId == 0 || s_snapshot is not { } snapshot) return null;
        foreach (var c in snapshot.Characters)
            if (c.LastingId.Value == lastingId) return Summary(c);
        return null;
    }

    /// <summary>
    /// The character with this id in the last snapshot, or null.
    /// </summary>
    public static CharacterSummary? Find(CharacterId id)
    {
        if (id.IsNone || s_snapshot is not { } snapshot) return null;
        foreach (var c in snapshot.Characters)
            if (c.Id == id) return Summary(c);
        return null;
    }

    /// <summary>
    /// The in-world profile of a character (a copy), neutral when it has none.
    /// </summary>
    public static BodyProfile ProfileOf(ulong lastingId) =>
        s_profiles.Profiles.TryGetValue(lastingId, out var profile) ? profile.Clone() : new BodyProfile();

    /// <summary>
    /// How many bulges the last snapshot draws on a character (every mod's and the editor's), for checks; -1 when it is not in the snapshot.
    /// </summary>
    public static int DrawnBulges(CharacterId id)
    {
        if (s_snapshot is not { } snapshot) return -1;
        foreach (var c in snapshot.Characters)
            if (c.Id == id) return c.DrawnLook()?.Bulges.Count ?? 0;
        return -1;
    }

    /// <summary>
    /// Diagnostic summary of a character's muscle definition and bulk overrides and effective build values; empty for animals or robots.
    /// </summary>
    public static string MuscleSummary(CharacterId id)
    {
        if (s_snapshot is not { } snapshot) return "";
        foreach (var c in snapshot.Characters)
        {
            if (c.Id != id) continue;
            var look = c.DrawnLook();
            if (c.Animal || MuscleOverride.IsRobot(look)) return "";
            return MuscleOverride.ReadFromLook(look).FormatSummary(c.Build);
        }
        return "";
    }

    static CharacterSummary? Summary(CharacterSnapshot c)
    {
        if (c.LastingId.IsNone) return null;
        bool female = c.DrawnLook()?.Female ?? false;
        return new CharacterSummary(c.LastingId.Value, c.Id, c.Name, female, c.Animal, ProfileOf(c.LastingId.Value));
    }
}
