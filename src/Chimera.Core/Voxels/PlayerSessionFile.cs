using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// The text of the player session file (JSON). Version 2 adds the Hero backpack: each item with its slot and its state (kind,
/// material, quality, mass, edge, wear, coating, owner, maker, id, rune). A version 1 file (no <c>SaveVersion</c>, no
/// backpack) still loads: the Hero keeps the start kit. A backpack section that cannot be read gives an error line and
/// changes nothing; the rest of the save still loads. Not in the file: the Hero coin (the economy is built from the seed at
/// each start), the shelter crate, the fluid in the bucket and the crucible, the hotbar tools and the health of the Hero.
/// </summary>
public static class PlayerSessionFile
{
    public const int CurrentVersion = 2;
    private const string BackpackKey = "HeroBackpack";

    /// <summary>The session as JSON text. <paramref name="backpack"/> null: no backpack section.</summary>
    public static string Write(in PlayerSessionState state, SimItemContainer? backpack)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("SaveVersion", CurrentVersion);
            json.WriteString("WorldSeed", state.WorldSeed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            json.WriteNumber("PositionX", state.PositionX);
            json.WriteNumber("PositionY", state.PositionY);
            json.WriteNumber("PositionZ", state.PositionZ);
            json.WriteNumber("YawRadians", state.YawRadians);
            json.WriteNumber("PitchRadians", state.PitchRadians);
            json.WriteNumber("ActiveHotbarSlot", state.ActiveHotbarSlot);
            json.WriteNumber("SavedUnixSeconds", state.SavedUnixSeconds);
            if (!string.IsNullOrWhiteSpace(state.OrbName))
            {
                json.WriteString("OrbName", state.OrbName);
            }
            if (backpack != null) WriteBackpack(json, backpack);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteBackpack(Utf8JsonWriter json, SimItemContainer bag)
    {
        json.WriteStartObject(BackpackKey);
        json.WriteNumber("Capacity", bag.Capacity);
        json.WriteStartArray("Items");
        for (int i = 0; i < bag.Capacity; i++)
        {
            if (!bag.IsSlotOccupied(i)) continue;
            ref readonly var item = ref bag.GetSlot(i);
            json.WriteStartObject();
            json.WriteNumber("Slot", i);
            json.WriteNumber("Archetype", (ushort)item.Archetype);
            json.WriteNumber("Material", (ushort)item.Material);
            json.WriteNumber("Quality", (byte)item.Quality);
            json.WriteNumber("MassKg", item.MassKg);
            json.WriteNumber("Sharpness", item.SharpnessRatio);
            json.WriteNumber("ContactAreaMm2", item.ContactAreaMm2);
            json.WriteNumber("Wear", item.WearAccumulated);
            json.WriteNumber("Contaminant", (ushort)item.Contaminant);
            json.WriteNumber("Enchantment", (byte)item.Enchantment);
            json.WriteNumber("InstanceId", item.InstanceId);
            json.WriteNumber("Owner", item.OwnerEntityId);
            json.WriteNumber("Holder", item.HolderEntityId);
            json.WriteNumber("Crafter", item.CrafterEntityId);
            json.WriteNumber("CreatedTick", item.CreationMicroTick);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>
    /// Reads a session (version 1 or 2). False when the text is not a session of <paramref name="worldSeed"/>. The backpack
    /// section is not read here: <see cref="PlayerSessionState.HeroBackpackJson"/> holds its text (null in a version 1 file)
    /// for <see cref="TryReadBackpack"/>, because the backpack is made later in the start-up.
    /// </summary>
    public static bool TryRead(string text, ulong worldSeed, out PlayerSessionState state)
    {
        state = default;
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("WorldSeed", out var seedElement)) return false;
        ulong savedSeed = seedElement.ValueKind == JsonValueKind.String
            ? ulong.Parse(seedElement.GetString()!, System.Globalization.CultureInfo.InvariantCulture)
            : (ulong)seedElement.GetInt64();
        if (savedSeed != worldSeed) return false;
        int slot = root.TryGetProperty("ActiveHotbarSlot", out var s) ? (int)s.GetDouble() : 1;
        long time = root.TryGetProperty("SavedUnixSeconds", out var t) ? (long)t.GetDouble() : 0L;
        string? backpack = root.TryGetProperty(BackpackKey, out var b) && b.ValueKind != JsonValueKind.Null ? b.GetRawText() : null;
        string? orbName = root.TryGetProperty("OrbName", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() : null;
        state = new PlayerSessionState(worldSeed,
            (float)root.GetProperty("PositionX").GetDouble(), (float)root.GetProperty("PositionY").GetDouble(), (float)root.GetProperty("PositionZ").GetDouble(),
            (float)root.GetProperty("YawRadians").GetDouble(), (float)root.GetProperty("PitchRadians").GetDouble(), slot, time, backpack, orbName);
        return true;
    }

    /// <summary>
    /// Puts the saved items into <paramref name="backpack"/> (all of them, or none): the items there before are replaced.
    /// False, with the reason in <paramref name="error"/>, when the section cannot be read; then <paramref name="backpack"/>
    /// does not change. New items get ids above the loaded ones.
    /// </summary>
    public static bool TryReadBackpack(string sectionJson, SimItemContainer backpack, out string error)
    {
        ArgumentNullException.ThrowIfNull(backpack);
        var loaded = new SimItemContainer(backpack.ContainerId, backpack.Name, backpack.Capacity, backpack.MaxWeightCapacityKg,
            backpack.VoxelX, backpack.VoxelY, backpack.VoxelZ);
        ulong maxId = 0;
        try
        {
            using var doc = JsonDocument.Parse(sectionJson);
            var items = doc.RootElement.GetProperty("Items");
            if (items.ValueKind != JsonValueKind.Array) { error = "the backpack Items value is not a list"; return false; }
            int n = 0;
            foreach (var e in items.EnumerateArray())
            {
                int slot = e.GetProperty("Slot").GetInt32();
                var archetype = (SimItemArchetypeId)e.GetProperty("Archetype").GetUInt16();
                if (archetype == SimItemArchetypeId.None || SimItemArchetypeRegistry.GetDefinition(archetype).ArchetypeId != archetype)
                {
                    error = $"item {n}: unknown item kind {(ushort)archetype}";
                    return false;
                }
                var enchantment = (RuneEnchantment)e.GetProperty("Enchantment").GetByte();
                if (!Enum.IsDefined(enchantment)) { error = $"item {n}: unknown rune {(byte)enchantment}"; return false; }
                var quality = (SimItemQuality)e.GetProperty("Quality").GetByte();
                if (!Enum.IsDefined(quality)) { error = $"item {n}: unknown quality {(byte)quality}"; return false; }
                float mass = e.GetProperty("MassKg").GetSingle(), sharp = e.GetProperty("Sharpness").GetSingle();
                float area = e.GetProperty("ContactAreaMm2").GetSingle(), wear = e.GetProperty("Wear").GetSingle();
                if (!float.IsFinite(mass) || mass <= 0f || !float.IsFinite(sharp) || !float.IsFinite(area) || !float.IsFinite(wear))
                {
                    error = $"item {n} ({archetype}): a mass or edge value is not a positive finite number";
                    return false;
                }
                var item = new SimItemInstanceRecord(e.GetProperty("InstanceId").GetUInt64(), archetype, (MaterialId)e.GetProperty("Material").GetUInt16(),
                    e.GetProperty("Owner").GetUInt64(), e.GetProperty("Holder").GetUInt64(), e.GetProperty("Crafter").GetUInt64(), quality,
                    ItemSpatialLocationKind.CarriedInContainer, System.Numerics.Vector3.Zero, mass, sharp, area, e.GetProperty("CreatedTick").GetUInt64())
                {
                    WearAccumulated = wear,
                    Contaminant = (MaterialId)e.GetProperty("Contaminant").GetUInt16(),
                    Enchantment = enchantment,
                };
                if (!loaded.TryInsertAt(slot, ref item))
                {
                    error = $"item {n} ({archetype}): slot {slot} is outside the backpack, taken twice, or over the weight limit";
                    return false;
                }
                maxId = Math.Max(maxId, item.InstanceId);
                n++;
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            error = $"the backpack section is not valid ({ex.GetType().Name}: {ex.Message})";
            return false;
        }
        backpack.CopyFrom(loaded);
        SimItemOwnershipEngine.ReserveInstanceIdsThrough(maxId);
        error = "";
        return true;
    }
}
