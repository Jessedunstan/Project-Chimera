# Dwarf Fortress Syndromes, Venoms & Pathogens
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/dwarf_fortress/`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Executive Summary & Raw Token Mapping

In Dwarf Fortress, syndromes (`[SYNDROME]`) govern all biological poisons, venomous beast bites, contact hazards (evil weather like thrilling sludge and foul rot), toxic cavern spore inhalations, and extraction reactions. Rather than scripted events, syndromes are simulated as **continuous mathematical envelopes** over discrete 60Hz ticks, tracking transmission vectors, incubation delays, symptom ramp-ups, peak plateaus, and metabolic clearance.

### Raw Token Equivalents
| Dwarf Fortress Raw Token | Chimera Staging Concept | Representation in Chimera |
|---|---|---|
| `SYN_CONTACT` | Contact Transmission | `DfTransmissionVector.Contact` |
| `SYN_INHALED` | Airborne Inhalation | `DfTransmissionVector.Inhaled` |
| `SYN_INGESTED` | Ingestion / Poisoning | `DfTransmissionVector.Ingested` |
| `SYN_INJECTED` | Sting / Bite Injection | `DfTransmissionVector.Injected` |
| `CE_PARALYSIS` | Motor System Lockdown | `DfSymptomFlags.Paralysis` |
| `CE_FEVER` | Metabolic Hyperthermia | `DfSymptomFlags.Fever` |
| `CE_BLEEDING` | Hemorrhage Enhancement | `DfSymptomFlags.Bleeding` |
| `CE_BLISTERS` | Dermal Lesions | `DfSymptomFlags.Blisters` |
| `CE_NECROSIS` | Tissue Putrefaction | `DfSymptomFlags.Necrosis` (damages `DfBodyPartAnatomy`) |
| `CE_COUGH_BLOOD` | Pulmonary Hemorrhage | `DfSymptomFlags.CoughBlood` |
| `CE_VOMIT_BLOOD` | Gastrointestinal Rupture | `DfSymptomFlags.VomitBlood` |
| `CE_NAUSEA` | Gastric Dysfunction | `DfSymptomFlags.Nausea` |
| `START / PEAK / END` | Progression Envelope | `IncubationTicks`, `PeakStartTicks`, `PeakEndTicks`, `TotalDurationTicks` |

---

## 2. Mathematical Progression Envelope

A syndrome's progression curve follows a 4-phase piecewise linear envelope modulated by continuous sliders:

```mermaid
xychart-beta
    title "Syndrome Severity Envelope Over Ticks"
    x-axis ["0", "Incubation", "Peak Start", "Peak Plateau", "Peak End", "Recovery", "Resolved"]
    y-axis "Severity [0..1]" 0 --> 1
    line [0, 0, 0.95, 0.95, 0.95, 0.25, 0]
```

### Formulae
1. **Incubation Phase ($t < t_{\text{incub}}$):**
   $$\text{Severity}(t) = 0, \quad \text{Symptoms} = \emptyset$$
2. **Onset Ramp ($t_{\text{incub}} \le t < t_{\text{peak\_start}}$):**
   $$\text{Severity}(t) = \text{Clamp}\left(\frac{t - t_{\text{incub}}}{t_{\text{peak\_start}} - t_{\text{incub}}} \cdot S_{\text{peak}} \cdot M_{\text{sev}}, 0, 1\right)$$
3. **Peak Plateau ($t_{\text{peak\_start}} \le t < t_{\text{peak\_end}}$):**
   $$\text{Severity}(t) = S_{\text{peak}} \cdot M_{\text{sev}}, \quad \text{All symptoms active}$$
4. **Metabolic Clearance ($t_{\text{peak\_end}} \le t < t_{\text{end}}$):**
   $$\text{Decay} = \text{Clamp}\left(\frac{t - t_{\text{peak\_end}}}{t_{\text{end}} - t_{\text{peak\_end}}} \cdot M_{\text{clearance}}, 0, 1\right)$$
   $$\text{Severity}(t) = (1 - \text{Decay}) \cdot S_{\text{peak}} \cdot M_{\text{sev}}$$

---

## 3. Continuous Slider Integration

| Slider ID | Name | Physical Range | Behavioral Effect |
|---|---|---|---|
| `519` | `SyndromeIncubationRateSliderId` | `0.1x .. 5.0x` | Accelerates or delays latency before first symptoms appear. |
| `520` | `SyndromeSeverityMultiplierSliderId` | `0.2x .. 3.0x` | Scales intensity of all symptoms and rate of tissue necrosis. |
| `521` | `MetabolicClearanceRateSliderId` | `0.1x .. 3.0x` | Modulates the speed at which the creature's liver/immune system purges toxins. |

---

## 4. Architectural Invariants
- **Unmanaged Memory:** `DfActiveSyndrome` and `DfSyndromeDefinition` are sequential packed unmanaged structs.
- **Zero Allocations:** Evaluated at 60Hz via `Span<DfActiveSyndrome>` with no GC allocations.
- **Cross-Subsystem Coupling:** Active necrosis flags can interface directly with `DfBodyPartAnatomy` and `DfTissueLayer` to degrade skin/muscle structural yield strength over time.
