using System.Numerics;
using Meitou.Data.Characters;
using Meitou.Modding;
using Meitou.Simulation;

namespace BodySliders;

public sealed record SetProfileCommand(ulong LastingId, BodyProfile Profile) : SimCommand;
public sealed record ClearProfileCommand(ulong LastingId) : SimCommand;
public sealed record ApplyPresetByIdCommand(CharacterId[] Targets, string PresetName, int ScalePct) : SimCommand;
public sealed record ClearByIdCommand(CharacterId[] Targets) : SimCommand;
public sealed record AppendRawBulgeCommand(CharacterId[] Targets, LookBulge Bulge) : SimCommand;

/// <summary>
/// The shaped characters' in-world profiles by lasting id, published into the snapshot (and to joined players); neutral characters are left out.
/// Never changed once made: a change publishes a new one with the next revision.
/// </summary>
public sealed record ShaperProfiles(IReadOnlyDictionary<ulong, BodyProfile> Profiles, long Revision)
{
    public static readonly ShaperProfiles Empty = new(new Dictionary<ulong, BodyProfile>(), 0);
}

sealed class BodyShaperSystem : ITickSystem, IModSaveData, IWorldReady, IStateHashed, ISnapshotSource
{
    /// <summary>
    /// Version 1: profiles that may hold a copy of the editor's values (games without live editor shapes). Version 2: profiles that are only
    /// the in-world panel's layer, drawn on top of the editor's base shape. Same layout.
    /// </summary>
    const int CopiedEditorVersion = 1;
    const int LayerOnlyVersion = 2;

    /// <summary>
    /// The version of the save last read (the current one in a new game): a version 1 save read on a game with live editor shapes drops
    /// profiles that only copy the editor's values, which the look now draws itself.
    /// </summary>
    int _loadedVersion = LayerOnlyVersion;

    readonly SortedDictionary<ulong, BodyProfile> _saved = new();
    readonly Dictionary<ulong, LookBulge[]> _rawOverrides = new();
    readonly HashSet<ulong> _appliedThisLoad = new();
    long _lastScanTick = -1000;
    int _lastActiveCount = -1;

    /// <summary>
    /// The profiles last published.
    /// </summary>
    ShaperProfiles _published = ShaperProfiles.Empty;

    object? ISnapshotSource.Publish(World world) => _published;

    public static ModContext? Context { get; set; }

    public void Ready(World world, bool loaded)
    {
        _appliedThisLoad.Clear();
        _rawOverrides.Clear();
        _lastScanTick = -1000;
        _lastActiveCount = -1;
        if (!loaded) _loadedVersion = LayerOnlyVersion;
        SyncAllCharacters(world, forceApply: true);
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        var layer = BodySlidersMod.BodyLayer;
        if (layer is null || commands.Count == 0) return;

        bool changed = false;
        foreach (var raw in commands)
        {
            switch (raw)
            {
                case SetProfileCommand c:
                    if (c.Profile.IsNeutral)
                        _saved.Remove(c.LastingId);
                    else
                        _saved[c.LastingId] = c.Profile.Clone();
                    _rawOverrides.Remove(c.LastingId);
                    ApplyToLastingId(world, c.LastingId);
                    changed = true;
                    break;

                case ClearProfileCommand c:
                    _saved.Remove(c.LastingId);
                    _rawOverrides.Remove(c.LastingId);
                    ApplyToLastingId(world, c.LastingId);
                    changed = true;
                    break;

                case ApplyPresetByIdCommand c:
                    if (!BodyProfile.TryGetPreset(c.PresetName, out var preset)) break;
                    foreach (var cid in c.Targets)
                    {
                        if (!TryResolve(world, cid, out var cold)) continue;
                        ulong lid = world.LastingIds.GetOrGive(cid).Value;
                        var clone = preset.Clone();
                        clone.ScalePct = Math.Clamp(c.ScalePct, BodyProfile.MinScalePct, BodyProfile.MaxScalePct);
                        if (clone.IsNeutral) _saved.Remove(lid);
                        else _saved[lid] = clone;
                        _rawOverrides.Remove(lid);
                        ApplyToCharacter(layer, cold, lid);
                        changed = true;
                    }
                    break;

                case ClearByIdCommand c:
                    foreach (var cid in c.Targets)
                    {
                        if (!TryResolve(world, cid, out var cold)) continue;
                        ulong lid = world.LastingIds.GetOrGive(cid).Value;
                        _saved.Remove(lid);
                        _rawOverrides.Remove(lid);
                        ApplyToCharacter(layer, cold, lid);
                        changed = true;
                    }
                    break;

                case AppendRawBulgeCommand c:
                    foreach (var cid in c.Targets)
                    {
                        if (!TryResolve(world, cid, out var cold)) continue;
                        ulong lid = world.LastingIds.GetOrGive(cid).Value;
                        var cur = layer.Of(cold);
                        var next = new LookBulge[cur.Count + 1];
                        for (int i = 0; i < cur.Count; i++) next[i] = cur[i];
                        next[cur.Count] = c.Bulge;
                        _rawOverrides[lid] = next;
                        layer.Set(cold, next);
                        layer.SetStrength(cold, 1f);
                        changed = true;
                    }
                    break;
            }
        }

        if (changed) PublishView(world);
    }

    public void SlowWorld(World world)
    {
        int active = world.Characters.Next.Length;
        if (active == _lastActiveCount && world.Tick - _lastScanTick < 45) return;
        _lastActiveCount = active;
        _lastScanTick = world.Tick;
        SyncAllCharacters(world, forceApply: false);
    }

    void SyncAllCharacters(World world, bool forceApply)
    {
        var layer = BodySlidersMod.BodyLayer;
        if (layer is null) return;

        bool changed = forceApply;
        var table = world.Characters;
        int len = table.Next.Length;
        for (int s = 0; s < len; s++)
        {
            if (table.Cold(s) is not { } cold) continue;
            var cid = table.IdOf(s);
            if (cid.IsNone) continue;
            ulong lid = world.LastingIds.GetOrGive(cid).Value;

            if (!forceApply && _appliedThisLoad.Contains(lid)) continue;
            _appliedThisLoad.Add(lid);

            // Only rewrite look records in Ready (before the first snapshot is published or wire-cached).
            // Characters streamed in during SlowWorld still render via ReadFromLook's legacy fallback and migrate on next load.
            if (forceApply)
                MigrateCharacterLook(cold);
            changed |= TakeEditorValues(cold, lid);

            if (_saved.ContainsKey(lid) || _rawOverrides.ContainsKey(lid))
                ApplyToCharacter(layer, cold, lid);
        }

        if (changed) PublishView(world);
    }

    /// <summary>
    /// Grandfathers legacy <c>fat_prototype:*</c> keys on a character's own look record into <c>body_sliders:*</c> and marks the look edited so
    /// the next save writes the renamed keys. Leaves shared body files without a per-character loadout untouched.
    /// </summary>
    static void MigrateCharacterLook(CharacterCold cold)
    {
        bool migrated = false;
        var primary = cold.Appearance?.Loadout?.Appearance.Record;
        if (BodyEditorHooks.MigrateLegacyKeys(primary))
            migrated = true;

        var own = cold.OwnAppearance?.Loadout?.Appearance.Record;
        if (own is not null && !ReferenceEquals(own, primary) && BodyEditorHooks.MigrateLegacyKeys(own))
            migrated = true;

        if (migrated)
            cold.LookEdited = true;
    }

    /// <summary>
    /// The editor's values on first sight of a character: on a game without live editor shapes they become its in-world profile when it has
    /// none; with them the look draws them itself, so a profile from an older save that only copies them is dropped. True when a profile changed.
    /// </summary>
    bool TakeEditorValues(CharacterCold cold, ulong lid)
    {
        if (_rawOverrides.ContainsKey(lid)) return false;

        var lookRecord = cold.Appearance?.Loadout?.Appearance.Record ?? cold.Appearance?.Body?.Record;
        var fromEditor = BodyEditorHooks.ReadFromLook(lookRecord);
        if (fromEditor is null || fromEditor.IsNeutral) return false;

        if (!LiveEditorShapes.Supported) return _saved.TryAdd(lid, fromEditor);

        return _loadedVersion == CopiedEditorVersion && _saved.TryGetValue(lid, out var saved) && saved.Matches(fromEditor)
            && _saved.Remove(lid);
    }

    void ApplyToLastingId(World world, ulong lid)
    {
        var layer = BodySlidersMod.BodyLayer;
        if (layer is null) return;

        var table = world.Characters;
        int len = table.Next.Length;
        for (int s = 0; s < len; s++)
        {
            if (table.Cold(s) is not { } cold) continue;
            var cid = table.IdOf(s);
            if (cid.IsNone) continue;
            if (world.LastingIds.GetOrGive(cid).Value == lid)
            {
                ApplyToCharacter(layer, cold, lid);
                return;
            }
        }
    }

    void ApplyToCharacter(ModLookBulges layer, CharacterCold cold, ulong lid)
    {
        if (_rawOverrides.TryGetValue(lid, out var raw))
        {
            layer.Set(cold, raw);
            layer.SetStrength(cold, 1f);
            return;
        }

        if (!_saved.TryGetValue(lid, out var profile) || profile.IsNeutral)
        {
            layer.Clear(cold);
            return;
        }

        bool female = IsFemale(cold);
        var bulges = profile.BuildBulges(female);
        if (bulges.Length == 0)
            layer.Clear(cold);
        else
        {
            layer.Set(cold, bulges);
            layer.SetStrength(cold, 1f);
        }
    }

    static bool IsFemale(CharacterCold cold) => cold.Appearance?.Female ?? false;

    static bool TryResolve(World world, CharacterId id, out CharacterCold cold)
    {
        if (!id.IsNone && world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { } found)
        {
            cold = found;
            return true;
        }
        cold = null!;
        return false;
    }

    /// <summary>
    /// Publishes the profiles as they are now, as a new view (the old one may still be read by the interface or the network).
    /// </summary>
    void PublishView(World world)
    {
        var copy = new Dictionary<ulong, BodyProfile>(_saved.Count);
        foreach (var (lid, profile) in _saved)
            copy[lid] = profile.Clone();
        _published = new ShaperProfiles(copy, _published.Revision + 1);
    }

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_saved.Count);
        foreach (var (lid, profile) in _saved)
        {
            hasher.Add(lid);
            profile.HashInto(ref hasher);
        }
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(LiveEditorShapes.Supported ? LayerOnlyVersion : CopiedEditorVersion);
        w.Write(_saved.Count);
        foreach (var (lid, profile) in _saved)
        {
            w.Write(lid);
            profile.Write(w);
        }
    }

    public void Read(Stream stream)
    {
        _saved.Clear();
        _rawOverrides.Clear();
        _appliedThisLoad.Clear();
        _loadedVersion = LayerOnlyVersion;
        if (stream.Length < 8) return;
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        int version = r.ReadInt32();
        if (version < CopiedEditorVersion || version > LayerOnlyVersion) return;
        _loadedVersion = version;
        int count = r.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            ulong lid = r.ReadUInt64();
            var profile = BodyProfile.Read(r, version);
            if (!profile.IsNeutral) _saved[lid] = profile;
        }
    }
}
