---
name: chimera-do-all
description: Autonomous Multi-Sprint Relay Pipeline for Project Chimera. Triggered whenever the user says "DO ALL". Sequentially plans, executes, verifies, and confirms each milestone in the ordered backlog before automatically advancing to the next.
---

# Chimera Autonomous Multi-Sprint Relay ("DO ALL")

When the user says **"DO ALL"**, Antigravity executes an autonomous sprint relay across the prioritized backlog of milestones without stalling or requiring redundant prompt confirmation between completed tasks.

## The DO ALL Operational Protocol

1. **Active Milestone Identification:**
   - Read the current backlog order and determine the currently active milestone $N$.
2. **Sprint Formulation & Execution:**
   - Define a clear, scoped Mini Design Lab sprint for Milestone $N$.
   - Implement the Core contract + unit tests (pure C#, 0 alloc).
   - Implement the Godot presentation / consumer.
   - Run tests (`dotnet test Chimera.sln`) and capture visual proof screenshot to `docs/dashboard/design_lab/testing/<feature>/`.
3. **Completion & Convergence Audit:**
   - Audit whether Milestone $N$ is 100% complete and satisfies its Definition of Done.
   - Confirm explicitly: *"Sprint for Milestone N complete. No additional sprint required for Milestone N."*
4. **Autonomous Advancement:**
   - Advance immediately to Milestone $N+1$, formulate its sprint, and proceed.
   - Continue sequentially until all items in the backlog are fully resolved.

## Identity Resolution Rule
- Specialized sprint and tool chats must strictly declare their real identity:
  `**Chat Identity:** LAB: <Feature Name>` (e.g. `LAB: Chimera Seed Cartographer & Horizon Relay`).
- Only the root mainline chat pinned as `1 - COMMANDER` may use the identity `1 - COMMANDER`.
