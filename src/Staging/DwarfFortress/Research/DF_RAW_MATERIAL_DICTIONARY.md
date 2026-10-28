# Dwarf Fortress Raw Material Dictionary & Mechanical Database
**Project Chimera — Staging Research Document**  
**Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Status:** Canonical Data Dictionary  
**Target:** Pure Unmanaged C# Data Tables in `src/Staging/DwarfFortress/`

---

## 1. Overview

This document specifies the exact physical, thermal, and mechanical tensor values for materials extracted from Dwarf Fortress. All constants are provided in both native Dwarf Fortress units and standard SI equivalents.

### Standard Units:
- **Density:** $\text{kg/m}^3$ (DF raw token: `SOLID_DENSITY`, where water $= 1000$)
- **Specific Heat:** $\text{J}/(\text{kg}\cdot\text{K})$ (DF raw token: `SPECIFIC_HEAT`)
- **Temperatures:** Internal Degrees Urist ($\text{U}$) and Kelvin ($\text{K}$):
  $$T_K = \frac{T_U - 10000}{1.8} + 273.15$$
- **Stress Tensors:** $\text{kPa}$ ($10^3\text{ N/m}^2$) for Yield and Fracture
- **Strain at Yield:** Raw DF integer (dimensionless $\times 10^5$)
- **Max Edge:** Sharpness multiplier ($10,000$ baseline for common weapons, $100,000$ for glass/gems/adamantine)

---

## 2. Metals & Smelted Alloys

| Material | Density ($\text{kg/m}^3$) | Spec. Heat ($\text{J/kg}\cdot\text{K}$) | Melt ($K$) | Impact Yield ($kPa$) | Impact Fract ($kPa$) | Compr Yield ($kPa$) | Tensile Yield ($kPa$) | Shear Yield ($kPa$) | Shear Fract ($kPa$) | Max Edge | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|
| **Iron** | 7,850 | 450 | 1,811 | 540,000 | 1,080,000 | 540,000 | 270,000 | 270,000 | 540,000 | 10,000 | Primary structural & military metal. |
| **Steel** | 7,850 | 500 | 1,800 | 1,505,000 | 2,520,000 | 1,505,000 | 752,500 | 752,500 | 1,260,000 | 10,000 | Alloy of Iron + Pig Iron + Coal + Flux. |
| **Pig Iron** | 7,500 | 460 | 1,473 | 350,000 | 700,000 | 700,000 | 140,000 | 140,000 | 280,000 | 8,000 | Intermediate blast furnace product; brittle. |
| **Copper** | 8,930 | 385 | 1,358 | 245,000 | 770,000 | 245,000 | 70,000 | 70,000 | 220,000 | 10,000 | Ductile, high thermal conductivity. |
| **Bronze** | 8,250 | 380 | 1,223 | 602,000 | 1,008,000 | 602,000 | 301,000 | 301,000 | 504,000 | 10,000 | Alloy of Copper (75%) + Tin (25%). |
| **Bismuth Bronze**| 8,300 | 370 | 1,180 | 580,000 | 970,000 | 580,000 | 290,000 | 290,000 | 485,000 | 10,000 | Alloy of Copper + Tin + Bismuth. |
| **Gold** | 19,320 | 129 | 1,337 | 175,000 | 350,000 | 175,000 | 50,000 | 50,000 | 100,000 | 5,000 | Extremely dense, soft, ductile noble metal. |
| **Silver** | 10,490 | 235 | 1,235 | 350,000 | 700,000 | 350,000 | 100,000 | 100,000 | 200,000 | 10,000 | Dense; superior blunt weapon performance. |
| **Platinum** | 21,450 | 130 | 2,041 | 350,000 | 700,000 | 350,000 | 100,000 | 100,000 | 200,000 | 10,000 | Most dense common metal; devastating hammers. |
| **Lead** | 11,340 | 130 | 600 | 50,000 | 100,000 | 50,000 | 10,000 | 10,000 | 20,000 | 1,000 | Low melting point, extremely dense and soft. |
| **Tin** | 7,310 | 228 | 505 | 75,000 | 150,000 | 75,000 | 15,000 | 15,000 | 30,000 | 2,000 | Component for bronze. |
| **Zinc** | 7,140 | 390 | 693 | 140,000 | 280,000 | 140,000 | 35,000 | 35,000 | 70,000 | 5,000 | Component for brass. |
| **Brass** | 8,500 | 380 | 1,193 | 450,000 | 850,000 | 450,000 | 220,000 | 220,000 | 420,000 | 8,000 | Copper + Zinc alloy. |
| **Electrum** | 14,000 | 180 | 1,280 | 260,000 | 520,000 | 260,000 | 75,000 | 75,000 | 150,000 | 7,500 | Natural or smelted Gold + Silver alloy. |
| **Billon** | 9,700 | 310 | 1,250 | 290,000 | 580,000 | 290,000 | 85,000 | 85,000 | 170,000 | 8,000 | Silver + Copper alloy. |
| **Pewter (Fine)**| 7,300 | 220 | 520 | 85,000 | 170,000 | 85,000 | 20,000 | 20,000 | 40,000 | 2,000 | Tin + Copper + Bismuth. |
| **Adamantine** | 200 | 7,500 | 14,000 | 5,000,000 | 9,000,000 | 5,000,000 | 5,000,000 | 5,000,000 | 9,000,000 | 100,000 | Divine mythical metal: near-zero weight, infinite edge. |

---

## 3. Flux Stones & Sedimentary Rocks

Flux stones are essential in Dwarf Fortress metallurgy to smelt pig iron and steel:

| Stone | Stratum | Density ($\text{kg/m}^3$) | Melt ($K$) | Compr Yield ($kPa$) | Tensile Yield ($kPa$) | Shear Yield ($kPa$) | Max Edge | Flux? | Associated Ores |
|---|---|---|---|---|---|---|---|---|---|
| **Limestone** | Sedimentary | 2,710 | 1,600 | 80,000 | 4,000 | 4,000 | 10,000 | **YES** | Hematite, Coal, Limonite |
| **Dolomite** | Sedimentary | 2,840 | 1,650 | 90,000 | 4,500 | 4,500 | 10,000 | **YES** | Coal, Hematite, Galena |
| **Chalk** | Sedimentary | 2,300 | 1,550 | 40,000 | 2,000 | 2,000 | 6,000 | **YES** | Bituminous Coal, Lignite |
| **Calcite** | Sedimentary/Met | 2,710 | 1,610 | 75,000 | 3,800 | 3,800 | 8,000 | **YES** | Veins in Limestone/Marble |
| **Marble** | Metamorphic | 2,700 | 1,570 | 90,000 | 5,000 | 5,000 | 10,000 | **YES** | Gold, Silver, Gemstones |
| **Sandstone** | Sedimentary | 2,200 | 1,450 | 60,000 | 3,000 | 3,000 | 8,000 | No | Bituminous Coal, Magnetite |
| **Shale** | Sedimentary | 2,600 | 1,400 | 50,000 | 2,500 | 2,500 | 8,000 | No | Lignite, Chert |
| **Mudstone** | Sedimentary | 2,400 | 1,380 | 45,000 | 2,200 | 2,200 | 6,000 | No | Bituminous Coal |
| **Chert** | Sedimentary | 2,650 | 1,900 | 150,000 | 9,000 | 9,000 | 30,000 | No | Sharp microcrystalline quartz |
| **Bituminous Coal**| Sedimentary | 1,340 | 650 | 30,000 | 1,500 | 1,500 | 5,000 | Fuel | Yields 3 units of coke fuel |
| **Lignite** | Sedimentary | 1,200 | 600 | 20,000 | 1,000 | 1,000 | 4,000 | Fuel | Brown coal; yields 2 coke fuel |

---

## 4. Metamorphic & Igneous Host Rocks

| Rock | Category | Density ($\text{kg/m}^3$) | Melt ($K$) | Compr Yield ($kPa$) | Tensile Yield ($kPa$) | Shear Yield ($kPa$) | Max Edge | Mineral Inclusions |
|---|---|---|---|---|---|---|---|---|
| **Quartzite** | Metamorphic | 2,650 | 1,950 | 180,000 | 12,000 | 12,000 | 15,000 | Hard, recrystallized sandstone; gold veins |
| **Slate** | Metamorphic | 2,750 | 1,500 | 100,000 | 6,000 | 6,000 | 12,000 | Foliated, splits into flat sheets |
| **Gneiss** | Metamorphic | 2,800 | 1,550 | 140,000 | 8,000 | 8,000 | 11,000 | High-grade banded rock |
| **Schist** | Metamorphic | 2,750 | 1,520 | 110,000 | 6,500 | 6,500 | 10,000 | Mica-rich metamorphic layer |
| **Granite** | Igneous Intrusive| 2,680 | 1,488 | 130,000 | 4,800 | 4,800 | 10,000 | Malachite, Cassiterite, Bismuthinite |
| **Diorite** | Igneous Intrusive| 2,850 | 1,500 | 140,000 | 5,200 | 5,200 | 10,000 | Intermediate intrusive rock |
| **Gabbro** | Igneous Intrusive| 3,000 | 1,520 | 160,000 | 6,500 | 6,500 | 10,000 | Magnetite, Native Platinum, Kimberlite |
| **Basalt** | Igneous Extrusive| 3,000 | 1,473 | 150,000 | 6,000 | 6,000 | 12,000 | Volcanic cap, dark dense rock |
| **Obsidian** | Igneous Extrusive| 2,600 | 1,373 | 110,000 | 7,000 | 7,000 | 100,000 | Volcanic glass; surgical scalpel sharpness |
| **Andesite** | Igneous Extrusive| 2,700 | 1,450 | 130,000 | 5,500 | 5,500 | 10,000 | Extrusive volcanic rock |
| **Dacite** | Igneous Extrusive| 2,650 | 1,420 | 120,000 | 5,000 | 5,000 | 10,000 | Extrusive volcanic rock |
| **Rhyolite** | Igneous Extrusive| 2,500 | 1,400 | 115,000 | 4,800 | 4,800 | 10,000 | High-silica volcanic rock |

---

## 5. Mineral Ores & Native Deposits

| Mineral Ore | Target Element | Host Rocks | Density ($\text{kg/m}^3$) | Smelt Yield |
|---|---|---|---|---|
| **Hematite** | Iron (Fe) | Sedimentary (Limestone, Sandstone) | 5,260 | 4 Iron Bars per ore rock |
| **Magnetite** | Iron (Fe) | Igneous Intrusive (Gabbro), Sedimentary | 5,180 | 4 Iron Bars; large clusters |
| **Limonite** | Iron (Fe) | Sedimentary (Chalk, Shale) | 3,800 | 4 Iron Bars |
| **Malachite** | Copper (Cu) | Granite, Limestone, Marble | 4,000 | 4 Copper Bars |
| **Tetrahedrite** | Copper + Silver| Metamorphic, Sedimentary | 4,600 | 3-4 Copper Bars + 20% Silver |
| **Cassiterite** | Tin (Sn) | Granite, Alluvial gravel | 6,990 | 4 Tin Bars (crucial for bronze) |
| **Galena** | Lead + Silver | Limestone, Dolomite, Granite | 7,500 | 2-4 Lead Bars + 50% Silver |
| **Sphalerite** | Zinc (Zn) | Limestone, Granite | 4,050 | 4 Zinc Bars (for brass) |
| **Native Gold** | Gold (Au) | Quartzite, Granite, Alluvial | 19,320 | 4 Gold Bars |
| **Native Silver**| Silver (Ag) | Gneiss, Schist, Granite | 10,490 | 4 Silver Bars |
| **Native Platinum**| Platinum (Pt) | Gabbro (exclusively in DF) | 21,450 | 4 Platinum Bars |
| **Kimberlite** | Diamond conduits | Gabbro, Mantle pipes | 2,900 | Hosts Diamond gems |
| **Cinnabar** | Mercury (Hg) | Shale, Quartzite | 8,100 | Red pigment / alchemical ore |
| **Bauxite** | Aluminum / Magma Safe | Sedimentary | 2,500 | Impervious to magma melting |
| **Raw Adamantine**| Adamantine wafer| Hollow spires piercing underworld | 200 | Extractable into divine strands |

---

## 6. Precious Gemstones

All gemstones in Dwarf Fortress have high hardness, brittle fracture, and exceptional edge sharpness:

| Gemstone | Density ($\text{kg/m}^3$) | Hardness (Mohs) | Max Edge | Fracture Stress ($kPa$) | Color / Value |
|---|---|---|---|---|---|
| **Diamond** | 3,510 | 10.0 | 100,000 | 5,000,000 | Clear / 30 Value |
| **Ruby** (Corundum)| 4,000 | 9.0 | 80,000 | 4,000,000 | Crimson / 20 Value |
| **Sapphire** (Corundum)| 4,000 | 9.0 | 80,000 | 4,000,000 | Deep Blue / 20 Value |
| **Emerald** (Beryl)| 2,750 | 7.5 - 8.0 | 70,000 | 3,200,000 | Deep Green / 20 Value |
| **Tourmaline** | 3,100 | 7.0 - 7.5 | 60,000 | 2,800,000 | Multi-color / 10 Value |
| **Amethyst** (Quartz)| 2,650 | 7.0 | 50,000 | 2,500,000 | Violet / 5 Value |
| **Jade** (Nephrite)| 3,000 | 6.0 - 6.5 | 40,000 | 3,500,000 | Green / Tough / 10 Value |
| **Zircon** | 4,670 | 7.5 | 60,000 | 3,000,000 | Brown/Clear / 10 Value |
