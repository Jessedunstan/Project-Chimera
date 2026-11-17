# Scenario 20: The Autonomous Level-Testing Golem Guild (AI Testing Bot Swarm)

## Overview
Autonomous population of simulated play-testers ("Testing Golems") that traverse procedural 3D levels to evaluate player experience, pathing bottlenecks, and somatic comfort.

## Architecture
- **Somatic Polar Sliders:** Evaluates continuous gradients across 5 polar axes:
  - `Kinetic Flow vs. Friction` ($S_{\text{flow}} \in [-1.0, 1.0]$)
  - `Safety vs. Lethality` ($S_{\text{danger}} \in [-1.0, 1.0]$)
  - `Novelty vs. Stagnation` ($S_{\text{curiosity}} \in [-1.0, 1.0]$)
  - `Energy vs. Depletion` ($S_{\text{metabolic}} \in [-1.0, 1.0]$)
  - `Spatial Expanse vs. Claustrophobia` ($S_{\text{spatial}} \in [-1.0, 1.0]$)
- **Decaying Carrot Engine:** Solitary goal targets reward rapid arrival ($C(t) = C_0 e^{-\lambda t}$), granting up to 5 offspring for the next generation.
- **Population Flooding & Obligate Mating:** High-performing bots combine genomes via deterministic meiosis (`DwarfGenome.Recombine`), organically flooding feasible level pathways.

## Launch Shortcut
- Protocol URL: `chimera://launch/20_evolutionary_robots` or `chimera://launch/play_testers`
- Batch file: `Launch_DesignLab_Scenario_20_EvolutionaryRobots.bat`
