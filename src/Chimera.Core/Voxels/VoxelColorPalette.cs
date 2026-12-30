using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine.Thermodynamics;

namespace Chimera.Core.Voxels;

/// <summary>
/// Static palette mapping Dwarf Fortress MaterialIds and physical/thermal sliders to vertex colors.
/// Combines base material albedo with continuous thermal blackbody radiation and bioluminescence.
/// </summary>
public static class VoxelColorPalette
{
    private static readonly Vector3[] Palette = new Vector3[512];

    static VoxelColorPalette()
    {
        // Default gray fallback
        for (int i = 0; i < Palette.Length; i++)
        {
            Palette[i] = new Vector3(0.55f, 0.55f, 0.55f);
        }

        // Soils (Warm Earthy Tones)
        Palette[(int)MaterialId.SoilLoam] = new Vector3(0.42f, 0.29f, 0.18f);
        Palette[(int)MaterialId.SoilSand] = new Vector3(0.82f, 0.74f, 0.55f);
        Palette[(int)MaterialId.SoilClay] = new Vector3(0.68f, 0.40f, 0.28f);
        Palette[(int)MaterialId.SoilSilt] = new Vector3(0.48f, 0.42f, 0.35f);
        Palette[(int)MaterialId.SoilPeat] = new Vector3(0.28f, 0.22f, 0.15f);
        Palette[(int)MaterialId.SoilHumus] = new Vector3(0.25f, 0.18f, 0.12f);
        Palette[(int)MaterialId.SoilWhiteSand] = new Vector3(0.96f, 0.94f, 0.89f); // Crisp warm-white beach sand (#F4EFE2)

        // Sedimentary Rocks (Cream, Tan, Pale Gray, Coal)
        Palette[(int)MaterialId.RockLimestone] = new Vector3(0.78f, 0.75f, 0.68f);
        Palette[(int)MaterialId.RockSandstone] = new Vector3(0.85f, 0.65f, 0.45f);
        Palette[(int)MaterialId.RockShale] = new Vector3(0.45f, 0.45f, 0.48f);
        Palette[(int)MaterialId.RockChalk] = new Vector3(0.92f, 0.92f, 0.90f);
        Palette[(int)MaterialId.RockDolomite] = new Vector3(0.70f, 0.68f, 0.65f);
        Palette[(int)MaterialId.RockChert] = new Vector3(0.60f, 0.55f, 0.50f);
        Palette[(int)MaterialId.RockMudstone] = new Vector3(0.50f, 0.40f, 0.35f);
        Palette[(int)MaterialId.RockBituminousCoal] = new Vector3(0.18f, 0.18f, 0.18f);
        Palette[(int)MaterialId.RockLignite] = new Vector3(0.25f, 0.22f, 0.20f);
        Palette[(int)MaterialId.RockRockSalt] = new Vector3(0.88f, 0.85f, 0.88f);

        // Metamorphic Rocks (White marble, Quartz, Slate, Banded Gneiss)
        Palette[(int)MaterialId.RockMarble] = new Vector3(0.95f, 0.94f, 0.93f);
        Palette[(int)MaterialId.RockQuartzite] = new Vector3(0.88f, 0.90f, 0.92f);
        Palette[(int)MaterialId.RockSlate] = new Vector3(0.35f, 0.38f, 0.42f);
        Palette[(int)MaterialId.RockPhyllite] = new Vector3(0.40f, 0.45f, 0.42f);
        Palette[(int)MaterialId.RockSchist] = new Vector3(0.48f, 0.50f, 0.48f);
        Palette[(int)MaterialId.RockGneiss] = new Vector3(0.62f, 0.60f, 0.58f);

        // Igneous Extrusive (Dark basalt, deep black obsidian, andesite)
        Palette[(int)MaterialId.RockBasalt] = new Vector3(0.22f, 0.22f, 0.24f);
        Palette[(int)MaterialId.RockObsidian] = new Vector3(0.10f, 0.10f, 0.12f);
        Palette[(int)MaterialId.RockAndesite] = new Vector3(0.52f, 0.50f, 0.50f);
        Palette[(int)MaterialId.RockDacite] = new Vector3(0.58f, 0.56f, 0.54f);
        Palette[(int)MaterialId.RockRhyolite] = new Vector3(0.72f, 0.62f, 0.60f);

        // Igneous Intrusive (Granite pink/gray, Diorite salt/pepper, Gabbro)
        Palette[(int)MaterialId.RockGranite] = new Vector3(0.70f, 0.58f, 0.55f);
        Palette[(int)MaterialId.RockDiorite] = new Vector3(0.60f, 0.62f, 0.62f);
        Palette[(int)MaterialId.RockGabbro] = new Vector3(0.30f, 0.32f, 0.32f);

        // Ores & Native Metals
        Palette[(int)MaterialId.MetalIron] = new Vector3(0.45f, 0.47f, 0.50f);
        Palette[(int)MaterialId.MetalSteel] = new Vector3(0.58f, 0.62f, 0.68f);
        Palette[(int)MaterialId.MetalPigIron] = new Vector3(0.35f, 0.36f, 0.38f);
        Palette[(int)MaterialId.MetalBronze] = new Vector3(0.72f, 0.50f, 0.25f);
        Palette[(int)MaterialId.MetalBismuthBronze] = new Vector3(0.68f, 0.52f, 0.42f);
        Palette[(int)MaterialId.MetalBrass] = new Vector3(0.80f, 0.68f, 0.28f);
        Palette[(int)MaterialId.MetalGold] = new Vector3(0.95f, 0.80f, 0.22f);
        Palette[(int)MaterialId.MetalSilver] = new Vector3(0.86f, 0.88f, 0.92f);
        Palette[(int)MaterialId.MetalPlatinum] = new Vector3(0.90f, 0.92f, 0.95f);
        Palette[(int)MaterialId.MetalLead] = new Vector3(0.36f, 0.38f, 0.42f);
        Palette[(int)MaterialId.MetalTin] = new Vector3(0.70f, 0.72f, 0.75f);
        Palette[(int)MaterialId.MetalZinc] = new Vector3(0.62f, 0.66f, 0.70f);
        Palette[(int)MaterialId.MetalNickel] = new Vector3(0.66f, 0.68f, 0.66f);
        Palette[(int)MaterialId.MetalElectrum] = new Vector3(0.90f, 0.84f, 0.52f);
        Palette[(int)MaterialId.OreHematite] = new Vector3(0.55f, 0.22f, 0.20f);
        Palette[(int)MaterialId.OreMagnetite] = new Vector3(0.25f, 0.25f, 0.28f);
        Palette[(int)MaterialId.OreLimonite] = new Vector3(0.65f, 0.50f, 0.20f);
        Palette[(int)MaterialId.MetalCopper] = new Vector3(0.78f, 0.45f, 0.32f);
        Palette[(int)MaterialId.OreNativeGold] = new Vector3(0.95f, 0.82f, 0.25f);
        Palette[(int)MaterialId.OreNativeSilver] = new Vector3(0.85f, 0.88f, 0.92f);
        Palette[(int)MaterialId.OreNativePlatinum] = new Vector3(0.90f, 0.90f, 0.95f);
        Palette[(int)MaterialId.OreMalachite] = new Vector3(0.20f, 0.70f, 0.40f);
        Palette[(int)MaterialId.OreGalena] = new Vector3(0.40f, 0.40f, 0.48f);
        Palette[(int)MaterialId.OreCassiterite] = new Vector3(0.35f, 0.30f, 0.25f);
        Palette[(int)MaterialId.OreTetrahedrite] = new Vector3(0.45f, 0.40f, 0.30f);
        Palette[(int)MaterialId.OreBauxite] = new Vector3(0.80f, 0.35f, 0.20f);
        Palette[(int)MaterialId.OreKimberlite] = new Vector3(0.30f, 0.35f, 0.38f);

        // Deep Mythic (Adamantine & Crystals)
        Palette[(int)MaterialId.MetalAdamantine] = new Vector3(0.15f, 0.85f, 0.90f);
        Palette[(int)MaterialId.GemCrystal] = new Vector3(0.20f, 0.85f, 0.95f); // Radiant azure-cyan glowing crystal
        Palette[(int)MaterialId.GemDiamond] = new Vector3(0.92f, 0.95f, 0.98f); // Scintillating diamond white
        Palette[(int)MaterialId.GemRuby] = new Vector3(0.85f, 0.12f, 0.22f); // Deep pigeon blood corundum ruby
        Palette[(int)MaterialId.GemSapphire] = new Vector3(0.12f, 0.25f, 0.85f); // Deep royal sapphire blue
        Palette[(int)MaterialId.GemEmerald] = new Vector3(0.10f, 0.78f, 0.35f); // Chromium beryl emerald green
        Palette[(int)MaterialId.GemAmethyst] = new Vector3(0.60f, 0.25f, 0.75f); // Deep violet quartz amethyst
        Palette[(int)MaterialId.GemOpal] = new Vector3(0.92f, 0.92f, 0.94f); // Hydrated silica opal with iridescent play-of-color
        Palette[(int)MaterialId.GemLapisLazuli] = new Vector3(0.10f, 0.20f, 0.72f); // Ultramarine lazurite matrix with brass pyrite specks
        Palette[(int)MaterialId.ShatteredSpireStone] = new Vector3(0.93f, 0.95f, 0.98f); // Pale white Malachor V diamagnetic sky-levitation rock

        // Organics & Woods (Oak timber, Pine planks, Redwood, Leaves, Vines, Bone)
        Palette[(int)MaterialId.WoodOak] = new Vector3(0.55f, 0.38f, 0.22f); // Warm oak timber
        Palette[(int)MaterialId.WoodPine] = new Vector3(0.68f, 0.52f, 0.32f); // Golden pine plank
        Palette[(int)MaterialId.WoodRedwood] = new Vector3(0.52f, 0.24f, 0.16f); // Deep mountain redwood timber
        Palette[(int)MaterialId.FloraLeaves] = new Vector3(0.18f, 0.55f, 0.18f); // Volumetric canopy leaves
        Palette[(int)MaterialId.FloraNeedleLeaves] = new Vector3(0.12f, 0.42f, 0.30f); // Cool blue-green needle crowns
        Palette[(int)MaterialId.FloraVine] = new Vector3(0.22f, 0.65f, 0.42f); // Hanging sky roots & climbing vines
        Palette[(int)MaterialId.Bone] = new Vector3(0.92f, 0.90f, 0.82f); // Ivory bone
        Palette[(int)MaterialId.FloraPlumpHelmet] = new Vector3(0.52f, 0.16f, 0.58f); // Deep rich Dwarf Fortress purple plump helmet mushroom
        Palette[(int)MaterialId.FloraCaveWheat] = new Vector3(0.85f, 0.72f, 0.32f); // Golden amber Dwarf Fortress subterranean cave wheat
        Palette[(int)MaterialId.WoodTowerCap] = new Vector3(0.88f, 0.85f, 0.78f); // Pale ivory-white DF Tower Cap fungal wood
        Palette[(int)MaterialId.FloraSporeCap] = new Vector3(0.12f, 0.75f, 0.65f); // Deep bioluminescent cyan-teal DF spore cap
        Palette[(int)MaterialId.FloraBioluminescentFungus] = new Vector3(0.20f, 0.85f, 0.40f); // Vivid emerald-cyan bioluminescent shelf fungus

        // Subterranean Fluids & Cryogenics
        Palette[(int)MaterialId.LiquidWater] = new Vector3(0.20f, 0.45f, 0.82f); // Aquifer subterranean water
        Palette[(int)MaterialId.SolidIce] = new Vector3(0.75f, 0.88f, 0.95f); // Subglacial blue ice
        Palette[(int)MaterialId.SolidSnow] = new Vector3(0.95f, 0.96f, 0.98f); // Crisp arctic snow
        Palette[(int)MaterialId.LiquidMagma] = new Vector3(0.95f, 0.35f, 0.10f); // Thermal glowing magma
        Palette[(int)MaterialId.RockSlade] = new Vector3(0.14f, 0.12f, 0.16f); // Indestructible DF underworld bedrock
        Palette[(int)MaterialId.OreSphalerite] = new Vector3(0.46f, 0.44f, 0.36f); // Resinous zinc ore
        Palette[(int)MaterialId.OreCinnabar] = new Vector3(0.76f, 0.22f, 0.18f); // Vermilion mercury ore
        Palette[(int)MaterialId.MineralSlag] = new Vector3(0.28f, 0.30f, 0.28f); // Calcium silicate glassy slag
    }

    /// <summary>
    /// Gets base RGB color for a given material.
    /// </summary>
    public static Vector3 GetBaseColor(MaterialId materialId)
    {
        ushort idx = (ushort)materialId;
        return idx < Palette.Length ? Palette[idx] : new Vector3(0.5f, 0.5f, 0.5f);
    }

    /// <summary>
    /// Calculates the full vertex color RGBA for a voxel face:
    /// - RGB: Base material color modulated by continuous thermal blackbody radiation if heated or frozen,
    ///   and blended with subterranean mud silt patina on upward-facing floor quads.
    /// - Alpha: Bioluminescence emission intensity [0.0 to 1.0].
    /// </summary>
    public static Vector4 GetVoxelVertexColor(
        MaterialId materialId,
        ushort temperatureK,
        byte bioluminescence,
        byte mudSilt = 0,
        bool isUpwardFacing = false)
    {
        Vector3 baseColor = GetBaseColor(materialId);

        // Subterranean mud silt floor patina (Dwarf Fortress hydrology mud)
        if (isUpwardFacing && mudSilt > 0)
        {
            // Level 1: LightDust, Level 2: MoistSilt, Level 3: ArableSporeSoil
            Vector3 siltTint = mudSilt switch
            {
                1 => new Vector3(0.40f, 0.32f, 0.22f), // Light dusty loam
                2 => new Vector3(0.24f, 0.18f, 0.12f), // Moist dark subterranean silt
                _ => new Vector3(0.18f, 0.14f, 0.10f)  // Fertile arable spore soil (dark rich peat/humus)
            };
            float blendWeight = mudSilt switch
            {
                1 => 0.25f,
                2 => 0.50f,
                _ => 0.75f
            };
            baseColor = Vector3.Lerp(baseColor, siltTint, blendWeight);
        }

        // If at room temperature (270K - 320K), use natural albedo
        if (temperatureK >= 270 && temperatureK <= 320)
        {
            float alpha = bioluminescence / 255.0f;
            return new Vector4(baseColor.X, baseColor.Y, baseColor.Z, alpha);
        }

        // Modulate with Planckian thermal color spectrum
        Vector4 thermalColor = SpellPhysicsMath.MapTemperatureToParticleColor(temperatureK);

        // Blend base color with thermal color
        Vector3 finalRgb;
        if (temperatureK < 270)
        {
            // Freezing/frost tint: blend cyan/frost
            float frostStrength = Math.Clamp((270 - temperatureK) / 150.0f, 0.0f, 0.85f);
            finalRgb = Vector3.Lerp(baseColor, new Vector3(thermalColor.X, thermalColor.Y, thermalColor.Z), frostStrength);
        }
        else
        {
            // Thermal heating/glow: hot cherry red -> yellow -> incandescent white
            float heatStrength = Math.Clamp((temperatureK - 320) / 700.0f, 0.0f, 1.0f);
            finalRgb = Vector3.Lerp(baseColor, new Vector3(thermalColor.X, thermalColor.Y, thermalColor.Z), heatStrength);
        }

        // Bioluminescence or thermal glow emission in Alpha
        float thermalEmission = temperatureK > 500 ? Math.Clamp((temperatureK - 500) / 1000.0f, 0.0f, 1.0f) : 0.0f;
        float finalEmission = Math.Clamp((bioluminescence / 255.0f) + thermalEmission, 0.0f, 1.0f);

        return new Vector4(finalRgb.X, finalRgb.Y, finalRgb.Z, finalEmission);
    }
}
