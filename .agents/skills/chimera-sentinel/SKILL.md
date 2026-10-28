---
name: chimera-sentinel
description: >-
  The Project Immune System and Adaptive Safeguard Advisor. Dynamically analyzes incoming prompts,
  chats, and side projects to provision required skills and swarm roles, synthesizes domain-specific
  quality control gates (memory, encoding, physics, presentation), and learns from defects by generating
  permanent automated regression tests into ContractsAndArchitectureTests.cs.
---

# Chimera Sentinel Skill (`chimera-sentinel`)

The **Sentinel** is the living quality control engine and adaptive learning advisor for Project Chimera. It ensures that every subsystem (Core DoD, Presentation, Shaders, Tooling, Web Docs, and Multi-Agent Handoffs) is guarded by automated test gates, and transforms every discovered defect into an indestructible, permanent regression guardrail.

```mermaid
flowchart TD
    UserPrompt[New Chat / Subsystem / Side Project] --> AssessDomain[1. Domain & Risk Assessment]
    
    AssessDomain --> ProvisionSkills[2. Dynamic Skill & Swarm Provisioning]
    ProvisionSkills --> InjectGuards[3. Synthesize Invariant Gates & Safeguards]
    
    InjectGuards --> ExecuteWork[4. Isolated Execution & Staging]
    ExecuteWork --> VerifyGates{5. Full Automated Test Verification}
    
    VerifyGates -->|Pass| Commit[6. Merge & Living Wiki Sync]
    VerifyGates -->|Defect / Drift Detected| ImmuneLoop[7. Sentinel Learning Loop]
    
    ImmuneLoop --> LogFailure[Log to wiki/meta/failure_modes_and_safeguards.md]
    LogFailure --> AddRegressionTest[Write Automated Test to ContractsAndArchitectureTests.cs]
    AddRegressionTest --> UpdateAgentsRules[Codify Prevention Rule in AGENTS.md]
    UpdateAgentsRules --> ReVerify[Re-Verify with 100% Test Gate]
```

---

## 1. Dynamic Skill & Role Provisioning Matrix

When a new chat, feature, or side project is initiated, `chimera-sentinel` inspects the domain and provisions the exact stack:

| Domain / Target | Recommended Skills | Swarm Roles Required | Model Tier | Mandatory Safeguard Gate |
|---|---|---|---|---|
| **Simulation Core (`src/Chimera.Core/`)** | `chimera-invariants`, `chimera-core-integrator`, `chimera-flow` | `qa-peer-auditor`, `slider-math-engine`, domain specialist | `pro` | 0 Godot refs, 0 heap allocs in 60Hz tick, unmanaged structs |
| **Presentation / Godot (`Chimera.Presentation.Godot/`)** | `chimera-toolchain`, `chimera-invariants` | `qa-peer-auditor` | `pro` / `flash` | Headless boot exit code 0, DoubleBufferedSnapshot reader only |
| **Math & Sliders (`MathEngine/`)** | `chimera-invariants` | `slider-math-engine` | `pro` | Continuous normalized $[0, 1]$ transfer curves, no discrete if-else cliffs |
| **Living Wiki & Web Docs (`wiki/`, `docs/`)** | `chimera-wiki-manager`, `generative_ui` | `reference-coordinator` | `flash` | UTF-8 Mojibake regex test, relative links valid, zero-CORS |
| **Multi-Agent Handoffs** | `chimera-checkpoint-handoff`, `chimera-flow` | Orchestrator | `pro` | Multi-stream non-clobber check in `HANDOFF_STATE.md`, 25-35 turn limit |

---

## 2. Comprehensive Quality Control Safeguards by Subsystem

### A. Core DoD Simulation Loops
* **Memory Allocation:** Zero GC heap allocations inside 60Hz micro-ticks. Verified via `GC.GetAllocatedBytesForCurrentThread()` assertions in test suite.
* **Deterministic Ticks:** Core functions take `ulong microTickIndex` @ 60Hz; zero variable float `deltaTime` allowed in inner simulation loops.
* **Model-View Isolation:** Core assembly has 0 references to Godot runtimes. Verified by `ModelViewIsolation_CoreAssemblyHasZeroGodotReferences`.

### B. Godot Presentation & Shaders
* **Thread Boundary:** Presentation threads never mutate Core data; reads occur strictly across lock-free `DoubleBufferedSnapshot<T>`.
* **Headless Smoke Test:** Run `godot --headless --quit --verbose` on presentation modifications to verify shader compilation and scene tree integrity without UI hangs.

### C. Web Documentation & Tooling Scripts
* **Character Encoding (Anti-Mojibake):** All `.ps1`, `.html`, `.md`, and `.json` files must use UTF-8 with BOM or pure numeric escapes (`&#x...;`, `\u{...}`).
* **Automated Regression Linter:** `RepositoryIntegrity_NoMojibakeOrCorruptedEncodingInDocsOrWeb` in `ContractsAndArchitectureTests.cs` fails the build if any corrupted ANSI sequences (`ðŸ`, `â€”`, `Ã©`, `Â§`, `\uFFFD`) are detected.

---

## 3. The Sentinel Learning Loop ("Project Immune System")

Whenever any defect, regression, or environment drift occurs in ANY chat:
1. **Capture:** Document the incident in `wiki/meta/failure_modes_and_safeguards.md`.
2. **Automate:** Write an immediate automated xUnit test into `src/Chimera.Tests/ContractsAndArchitectureTests.cs` that simulates or checks for the failure condition.
3. **Immunize:** Update `AGENTS.md` and toolchain defaults so every existing and future chat automatically inherits the protection.
4. **Enforce:** The milestone cannot be closed until `dotnet test Chimera.sln` passes with the new regression guard active.

---

## 4. The Panel of Experts Review Protocol

Every proposed optimization, tool modification, or new skill must receive unanimous or reasoned consensus across 5 specialized expert seats before enactment:

```mermaid
graph TD
    Proposal[Proposed Upgrade / Skill / Guardrail] --> P1[1. Safety & Invariant Officer]
    Proposal --> P2[2. Agent Velocity & Ergonomics Specialist]
    Proposal --> P3[3. Cognitive Budget & Anti-Hallucination Auditor]
    Proposal --> P4[4. Architectural & Design Aligner]
    Proposal --> P5[5. Pragmatic Risk-Reward Evaluator]

    P1 -->|Veto on Data/Code Safety Risk| Reject[Rejected / Remediation Required]
    P2 -->|Blocks on High Agent Friction| Reject
    P3 -->|Blocks on Token Fatigue / Bloat| Reject
    P4 -->|Blocks on PRD / Slider Misalignment| Reject
    P5 -->|Blocks on Low Value / Over-Engineering| Reject

    P1 & P2 & P3 & P4 & P5 -->|Cleared| Approved[Approved & Codified in System]
```

### The 5 Expert Seats & Evaluation Questions:
1. **Safety & Invariant Officer (Safety First):**
   - *Core Priority:* Eliminates bugs, memory corruption, encoding failures, and broken builds.
   - *Question:* Does this proposal provably increase safety? Does it introduce hidden failure modes or regressions?
2. **Agent Velocity & Ergonomics Specialist:**
   - *Core Priority:* High developer/agent throughput with low friction.
   - *Question:* Does this guardrail slow down agents, add repetitive manual steps, or cause tool loop stalls? (Safeguards must be fast, automated, and passive).
3. **Cognitive Budget & Anti-Hallucination Auditor:**
   - *Core Priority:* Zero hallucination, minimal context bloat, compact token economy.
   - *Question:* Does this add unnecessary prompt tokens, cause context fatigue, or invite hallucinated logic?
4. **Architectural & Design Aligner:**
   - *Core Priority:* PRD Master fidelity, 4 Pillars, 60Hz discrete ticks, pure C# Core, continuous sliders.
   - *Question:* Does this adhere strictly to the foundational invariants and long-term project vision?
5. **Pragmatic Risk-Reward Evaluator:**
   - *Core Priority:* Anti-overengineering, maximum return on implementation complexity.
   - *Question:* Is the added complexity worth the safety return, or is a simpler, lighter approach superior?

---

## 5. Per-Prompt Scanning & Research Self-Assessment Procedure

On **every user prompt and turn**, the orchestrator executes a two-phase active audit:
1. **Safety Improvement Scan:**
   - Scan recently changed files, tests, scripts, and staging packages for subtle corruption risks, fragile edge cases, missing test bounds, or unmonitored code paths.
2. **Scanning & Research Self-Assessment:**
   - Audit own search and inspection efficiency:
     - Were file reads targeted with line ranges, or was full context bloated?
     - Were search queries specific and minimal, avoiding 429 rate limit triggers?
     - Are findings synthesized with high density and zero hallucination?
   - Identify continuous upgrades to make scanning faster, safer, and less token-draining.
