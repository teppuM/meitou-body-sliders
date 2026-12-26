using System.Numerics;
using Meitou.Data.Characters;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace BodySliders;

/// <summary>
/// Multiplayer: the panel's and console's commands cross from a joined player's game to the server, and the shaped profiles cross back as a
/// snapshot extra, so every player's panel reads the same shapes. A joined player may shape only characters of their own faction in squads they
/// may control; the host may shape anyone, as in single player.
/// </summary>
static class BodyShaperNetwork
{
    /// <summary>
    /// The most characters one command may name (a selection).
    /// </summary>
    const int MaxTargets = 256;

    /// <summary>
    /// The most profiles a received view may hold.
    /// </summary>
    const int MaxProfiles = 65536;

    /// <summary>
    /// Registers the five commands and the profile view.
    /// </summary>
    public static void Register(ModContext context)
    {
        context.RegisterCommand("set-profile", new Codec<SetProfileCommand>(WriteSet, ReadSet), AllowSet);
        context.RegisterCommand("clear-profile", new Codec<ClearProfileCommand>(WriteClear, ReadClear), AllowClear);
        context.RegisterCommand("apply-preset", new Codec<ApplyPresetByIdCommand>(WritePreset, ReadPreset), AllowPreset);
        context.RegisterCommand("clear-by-id", new Codec<ClearByIdCommand>(WriteClearIds, ReadClearIds), AllowClearIds);
        context.RegisterCommand("raw-bulge", new Codec<AppendRawBulgeCommand>(WriteRaw, ReadRaw), AllowRaw);
        context.RegisterSnapshotExtra("profiles", new ProfilesCodec());
    }

    #region Command codecs

    sealed class Codec<T>(Action<BinaryWriter, T> write, Func<BinaryReader, long, T> read) : ICommandCodec<T> where T : SimCommand
    {
        public void Write(BinaryWriter writer, T command) => write(writer, command);

        public T Read(BinaryReader reader, long tick) => read(reader, tick);
    }

    static void WriteSet(BinaryWriter w, SetProfileCommand c)
    {
        w.Write(c.LastingId);
        c.Profile.Write(w);
    }

    static SetProfileCommand ReadSet(BinaryReader r, long tick) =>
        new(r.ReadUInt64(), BodyProfile.Read(r, BodyProfile.WireVersion)) { Tick = tick };

    static void WriteClear(BinaryWriter w, ClearProfileCommand c) => w.Write(c.LastingId);

    static ClearProfileCommand ReadClear(BinaryReader r, long tick) => new(r.ReadUInt64()) { Tick = tick };

    static void WritePreset(BinaryWriter w, ApplyPresetByIdCommand c)
    {
        WriteIds(w, c.Targets);
        w.Write(c.PresetName);
        w.Write(c.ScalePct);
    }

    static ApplyPresetByIdCommand ReadPreset(BinaryReader r, long tick) => new(ReadIds(r), r.ReadString(), r.ReadInt32()) { Tick = tick };

    static void WriteClearIds(BinaryWriter w, ClearByIdCommand c) => WriteIds(w, c.Targets);

    static ClearByIdCommand ReadClearIds(BinaryReader r, long tick) => new(ReadIds(r)) { Tick = tick };

    static void WriteRaw(BinaryWriter w, AppendRawBulgeCommand c)
    {
        WriteIds(w, c.Targets);
        var b = c.Bulge;
        w.Write(b.Bone);
        WriteVector(w, b.Offset);
        w.Write(b.Radius);
        w.Write(b.Push);
        WriteVector(w, b.Direction);
        WriteVector(w, b.Stretch);
        w.Write(b.AlongBone);
    }

    static AppendRawBulgeCommand ReadRaw(BinaryReader r, long tick)
    {
        var targets = ReadIds(r);
        var bulge = new LookBulge(r.ReadString(), ReadVector(r), r.ReadSingle(), r.ReadSingle())
        {
            Direction = ReadVector(r),
            Stretch = ReadVector(r),
            AlongBone = r.ReadBoolean()
        };
        return new AppendRawBulgeCommand(targets, bulge) { Tick = tick };
    }

    static void WriteIds(BinaryWriter w, CharacterId[] ids)
    {
        w.Write(ids.Length);
        foreach (var id in ids)
        {
            w.Write(id.Slot);
            w.Write(id.Generation);
        }
    }

    static CharacterId[] ReadIds(BinaryReader r)
    {
        int count = r.ReadInt32();
        if (count < 0 || count > MaxTargets) throw new InvalidDataException($"{count} targets");
        var ids = new CharacterId[count];
        for (int i = 0; i < count; i++)
            ids[i] = new CharacterId(r.ReadInt32(), r.ReadInt32());
        return ids;
    }

    static void WriteVector(BinaryWriter w, Vector3 v)
    {
        w.Write(v.X);
        w.Write(v.Y);
        w.Write(v.Z);
    }

    static Vector3 ReadVector(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    #endregion

    #region Who may shape whom

    static bool AllowSet(World world, SetProfileCommand c) => MayShapeLasting(world, c, c.LastingId);

    static bool AllowClear(World world, ClearProfileCommand c) => MayShapeLasting(world, c, c.LastingId);

    static bool AllowPreset(World world, ApplyPresetByIdCommand c) =>
        BodyProfile.TryGetPreset(c.PresetName, out _) && MayShapeAll(world, c, c.Targets);

    static bool AllowClearIds(World world, ClearByIdCommand c) => MayShapeAll(world, c, c.Targets);

    static bool AllowRaw(World world, AppendRawBulgeCommand c) => c.Bulge.Problem() is null && MayShapeAll(world, c, c.Targets);

    static bool MayShapeLasting(World world, SimCommand command, ulong lastingId) =>
        MayShape(world, command, world.LastingIds.Find(new LastingId(lastingId)));

    static bool MayShapeAll(World world, SimCommand command, CharacterId[] targets)
    {
        if (targets.Length == 0 || targets.Length > MaxTargets) return false;
        foreach (var id in targets)
            if (!MayShape(world, command, id)) return false;
        return true;
    }

    /// <summary>
    /// Local seat 0 may shape anyone, admins with NPC control may shape non-player characters, and any player seat may shape its own faction's
    /// characters in squads it may control.
    /// </summary>
    static bool MayShape(World world, SimCommand command, CharacterId id)
    {
        if (world.Players.SeatOf(command) is not { } seat) return false;
        if (id.IsNone || !world.Characters.TryResolveNext(id, out int slot)) return false;
        if (world.Characters.Cold(slot) is not { } cold) return false;
        if (seat.Id == 0 || (!cold.IsPlayer && seat.ControlNpcs)) return true;
        return cold.Faction == seat.Faction.Index && seat.Faction.Roles.MayControl(cold.SquadId, seat.MemberKey);
    }

    #endregion

    #region Profile view

    sealed class ProfilesCodec : ISnapshotExtraCodec<ShaperProfiles>
    {
        public void Write(BinaryWriter writer, ShaperProfiles extra)
        {
            writer.Write(extra.Revision);
            writer.Write(extra.Profiles.Count);
            foreach (var (lid, profile) in extra.Profiles)
            {
                writer.Write(lid);
                profile.Write(writer);
            }
        }

        public ShaperProfiles Read(BinaryReader reader)
        {
            long revision = reader.ReadInt64();
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxProfiles) throw new InvalidDataException($"{count} profiles");
            var profiles = new Dictionary<ulong, BodyProfile>(count);
            for (int i = 0; i < count; i++)
                profiles[reader.ReadUInt64()] = BodyProfile.Read(reader, BodyProfile.WireVersion);
            return new ShaperProfiles(profiles, revision);
        }
    }

    #endregion
}
