# Scenario 14: In-World Physical Workstations & Dwarven Tool Forging

## Mission & Architecture
- **In-World Physical Workstations (Anti-Fake-Menu Mandate):** Replacing abstract 2D crafting popups with physical stations in real 3D space.
- **Physical Metallurgy & Thermodynamics:**
  - **Forge Hearth:** Glowing magma/coal fire transfers heat via conduction/radiation ($dQ/dt = h A (T_{\text{hearth}} - T_{\text{workpiece}})$), transforming BCC ferrite to FCC austenite at 1,150K (877°C).
  - **Heavy Cast Bronze/Iron Anvil:** Austenitic workpieces undergo plastic deformation under hammer blows ($W = F \cdot \Delta x$), forging raw ingots into shaped tool blanks.
  - **Water Quench Trough:** Submerging glowing hot tools into cold water produces rapid martensitic phase transformation, freezing crystalline dislocation lattices at 62 HRC while vaporizing steam ($L_v = 2.26\text{ MJ/kg}$).
  - **Rotating Sandstone Grindstone:** Grinds micro-voxels inward along the tool edge, reducing tip contact area ($A_{\text{tip}}: 45\text{mm}^2 \rightarrow 12\text{mm}^2$) and raising sharpness ratio ($0.20 \rightarrow 1.85$) while throwing kinetic sparks.
- **Verification:**
  - 5/5 xUnit unit tests green in `AnvilForgingAndSharpeningTests.cs`.
  - 0-byte steady-state GC allocation across 1,000 discrete 60Hz ticks.
