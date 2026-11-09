#!/usr/bin/env python3
"""
Project Chimera -- Local Embodied Vision Agent Controller
Model: Qwen 2.5-VL (via Local Offline Ollama on NVIDIA RTX 3060 Ti)
Zero cloud tokens, 100% private, air-gapped robotics-style visual agent.

Reads in-game visual proof frame, inspects scene via local multimodal Qwen 2.5-VL,
and outputs grounding spatial action commands (WASD locomotion, aim angles, mining targets).
"""

import os
import sys
import json
import base64
import urllib.request

OLLAMA_API_URL = "http://localhost:11434/api/generate"
MODEL_NAME = "qwen2.5-vl:7b"
PROOF_IMAGE_PATH = os.path.join(
    os.path.dirname(__file__),
    "..", "docs", "dashboard", "design_lab", "testing",
    "01_pressurized_hydrology_and_dams", "screenshot_automated_proof.png"
)

SYSTEM_PROMPT = """You are Antigravity's Embodied In-Game Avatar Agent in Project Chimera.
You perceive the 3D voxel world through the hero camera.
Your task is to analyze the current visual state of the world, locate water dams, identify terrain blocks to mine or reinforce, and output tactical gameplay actions.

Output strictly valid JSON with the following schema:
{
  "scene_perception": "<concise description of what you see: water pressure, dam breach, terrain>",
  "breach_detected": true/false,
  "recommended_action": "mine" | "build" | "inspect" | "retreat",
  "target_pixel": [x, y],
  "locomotion": "forward" | "strafe_left" | "strafe_right" | "jump" | "none",
  "tactical_rationale": "<1 sentence reasoning>"
}
"""

def encode_image(image_path: str) -> str:
    with open(image_path, "rb") as f:
        return base64.b64encode(f.read()).decode("utf-8")

def query_local_qwen_vl(image_path: str) -> dict:
    if not os.path.exists(image_path):
        raise FileNotFoundError(f"Image not found at {image_path}")

    b64_image = encode_image(image_path)
    
    payload = {
        "model": MODEL_NAME,
        "prompt": "Analyze this in-game frame and decide the hero's next tactical movement and mining action.",
        "system": SYSTEM_PROMPT,
        "images": [b64_image],
        "format": "json",
        "stream": False
    }

    req = urllib.request.Request(
        OLLAMA_API_URL,
        data=json.dumps(payload).encode("utf-8"),
        headers={"Content-Type": "application/json"}
    )

    try:
        with urllib.request.urlopen(req, timeout=30) as response:
            result = json.loads(response.read().decode("utf-8"))
            return json.loads(result.get("response", "{}"))
    except urllib.error.URLError as e:
        return {
            "error": f"Failed to connect to local Ollama ({e}). Is Ollama running on port 11434?",
            "setup_hint": "Run `ollama run qwen2.5-vl` in a terminal to spin up the local model on your RTX 3060 Ti."
        }

if __name__ == "__main__":
    abs_path = os.path.abspath(PROOF_IMAGE_PATH)
    print(f"[Embodied Agent] Inspecting in-game proof: {abs_path}")
    if os.path.exists(abs_path):
        res = query_local_qwen_vl(abs_path)
        print(json.dumps(res, indent=2))
    else:
        print(f"[!] Proof image does not exist yet. Run `scripts/run_headless_visual_proof.ps1` first.")
