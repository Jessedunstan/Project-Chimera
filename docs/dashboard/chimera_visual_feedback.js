/* Project Chimera — Universal Hub Image Region Annotator & Vision Critic Trainer
 * Works on every image across docs/dashboard/*.html and wiki/index.html.
 * Hover any image for the "Flag Region" button (or Alt+Click any image) to draw a bounding box,
 * mark Local Model / Antigravity failure, query local Ollama for research & prototype ideas,
 * and append to docs/VISION_CRITIC_RUBRIC.json or copy a ready-to-paste /fix-this prompt. */
(() => {
  if (window.__chimeraVisualFeedbackInit) return;
  window.__chimeraVisualFeedbackInit = true;

  const STYLE = `
    .cvf-pill {
      position: fixed; z-index: 9998; display: none; align-items: center; gap: 6px;
      padding: 5px 10px; border-radius: 99px; border: 1px solid #00e5ff;
      background: rgba(8, 12, 20, 0.92); color: #00e5ff; font: 700 11px/1 system-ui, sans-serif;
      cursor: pointer; box-shadow: 0 4px 14px rgba(0,0,0,0.6);
    }
    .cvf-pill:hover { background: #00e5ff; color: #080c14; }
    dialog.cvf-dlg {
      max-width: min(960px, 95vw); width: 920px; max-height: 92vh; overflow: auto;
      background: #0d131f; color: #e6edf3; border: 1px solid #2b3b58; border-radius: 10px;
      padding: 16px; font-family: system-ui, -apple-system, sans-serif;
    }
    dialog.cvf-dlg::backdrop { background: rgba(0, 0, 0, 0.82); }
    .cvf-head { display: flex; justify-content: space-between; align-items: center; gap: 12px; margin-bottom: 10px; }
    .cvf-head h2 { margin: 0; font-size: 16px; color: #00e5ff; }
    .cvf-stage { position: relative; display: inline-block; max-width: 100%; background: #05080f; border: 1px solid #25324a; border-radius: 6px; overflow: hidden; user-select: none; }
    .cvf-stage img { display: block; max-width: 100%; max-height: 52vh; pointer-events: none; }
    .cvf-stage canvas { position: absolute; inset: 0; width: 100%; height: 100%; cursor: crosshair; }
    .cvf-form { display: grid; gap: 10px; margin-top: 12px; }
    .cvf-row { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; font-size: 12px; }
    .cvf-row select, .cvf-form textarea {
      background: #080c14; color: #e6edf3; border: 1px solid #25324a; border-radius: 6px;
      padding: 8px 10px; font-size: 13px; font-family: inherit;
    }
    .cvf-form textarea { width: 100%; min-height: 64px; resize: vertical; }
    .cvf-btn {
      padding: 8px 14px; border-radius: 6px; border: 1px solid #25324a; background: #161f31;
      color: #e6edf3; font-weight: 600; font-size: 12px; cursor: pointer;
    }
    .cvf-btn:hover { border-color: #00e5ff; }
    .cvf-btn-primary { background: #1f6feb; border-color: #1f6feb; color: #fff; }
    .cvf-btn-danger { background: #b62324; border-color: #da3633; color: #fff; }
    .cvf-out {
      background: #080c14; border: 1px solid #25324a; border-radius: 6px; padding: 10px;
      font-size: 12px; white-space: pre-wrap; max-height: 180px; overflow: auto; display: none;
    }
    .cvf-mono { font-family: ui-monospace, Consolas, monospace; font-size: 11px; color: #8b949e; }
  `;
  const st = document.createElement("style");
  st.textContent = STYLE;
  document.head.appendChild(st);

  const pill = document.createElement("button");
  pill.type = "button";
  pill.className = "cvf-pill";
  pill.textContent = "🎯 Flag / Draw Box";
  document.body.appendChild(pill);

  const dlg = document.createElement("dialog");
  dlg.className = "cvf-dlg";
  dlg.innerHTML = `
    <div class="cvf-head">
      <h2>🎯 Flag Image Region — Train Critic &amp; Prototype Fix</h2>
      <button type="button" class="cvf-btn" id="cvfClose">Close [Esc]</button>
    </div>
    <div class="cvf-mono" id="cvfMeta" style="margin-bottom:8px;">Drag a rectangle over the failing area on the image below.</div>
    <div style="text-align:center;">
      <div class="cvf-stage" id="cvfStage">
        <img id="cvfImg" alt="Selected hub image">
        <canvas id="cvfCanvas"></canvas>
      </div>
    </div>
    <div class="cvf-form">
      <div class="cvf-row">
        <label>Who failed:
          <select id="cvfTarget">
            <option value="Both (Local Critic + Antigravity)">Both (Local Vision Critic + Antigravity)</option>
            <option value="Local Vision Critic">Local Vision Critic (false pass / missed defect)</option>
            <option value="Antigravity / Renderer">Antigravity / Renderer (visual defect)</option>
          </select>
        </label>
        <span class="cvf-mono" id="cvfBboxText">Region: full image (drag on image to box)</span>
        <button type="button" class="cvf-btn" id="cvfClearBox">Clear Box</button>
      </div>
      <textarea id="cvfNote" placeholder="Describe what is wrong in the boxed region (e.g. 'Tree looks like a flat mushroom pole', 'Terrain hole', 'HUD occludes subject')..."></textarea>
      <div class="cvf-row">
        <button type="button" class="cvf-btn cvf-btn-primary" id="cvfLocalBtn">🧠 Save to Rubric &amp; Run Local Research/Prototypes</button>
        <button type="button" class="cvf-btn cvf-btn-danger" id="cvfCopyBtn">📋 Copy /fix-this + Rubric Prompt for Antigravity</button>
      </div>
      <pre class="cvf-out" id="cvfOut"></pre>
    </div>
  `;
  document.body.appendChild(dlg);

  const imgEl = dlg.querySelector("#cvfImg");
  const canvas = dlg.querySelector("#cvfCanvas");
  const ctx = canvas.getContext("2d");
  const bboxText = dlg.querySelector("#cvfBboxText");
  const metaEl = dlg.querySelector("#cvfMeta");
  const outEl = dlg.querySelector("#cvfOut");
  const noteEl = dlg.querySelector("#cvfNote");
  const targetEl = dlg.querySelector("#cvfTarget");

  let activeImgSrc = "";
  let bbox = null; // { x, y, w, h } normalized 0..1
  let dragStart = null;
  let hoveredImg = null;
  let hideTimer = null;

  function drawBox() {
    canvas.width = imgEl.clientWidth || 1;
    canvas.height = imgEl.clientHeight || 1;
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    if (!bbox) return;
    const rx = bbox.x * canvas.width, ry = bbox.y * canvas.height;
    const rw = bbox.w * canvas.width, rh = bbox.h * canvas.height;
    ctx.fillStyle = "rgba(0, 0, 0, 0.45)";
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    ctx.clearRect(rx, ry, rw, rh);
    ctx.strokeStyle = "#ff5252";
    ctx.lineWidth = 2.5;
    ctx.strokeRect(rx, ry, rw, rh);
    bboxText.textContent = `Region: x=${bbox.x.toFixed(3)}, y=${bbox.y.toFixed(3)}, w=${bbox.w.toFixed(3)}, h=${bbox.h.toFixed(3)}`;
  }

  function openAnnotator(targetImg) {
    activeImgSrc = targetImg.getAttribute("src") || targetImg.src;
    bbox = null;
    outEl.style.display = "none";
    outEl.textContent = "";
    bboxText.textContent = "Region: full image (drag on image to box)";
    metaEl.textContent = `Image: ${activeImgSrc} (drag a rectangle over the failing region)`;
    imgEl.onload = () => drawBox();
    imgEl.src = targetImg.src;
    dlg.showModal();
    if (imgEl.complete) setTimeout(drawBox, 30);
  }

  document.addEventListener("mouseover", (ev) => {
    const im = ev.target.closest("img");
    if (!im || im.closest("dialog.cvf-dlg")) return;
    clearTimeout(hideTimer);
    hoveredImg = im;
    const r = im.getBoundingClientRect();
    if (r.width < 48 || r.height < 48) return;
    pill.style.left = `${Math.max(8, r.left + 8)}px`;
    pill.style.top = `${Math.max(8, r.top + 8)}px`;
    pill.style.display = "inline-flex";
  });

  document.addEventListener("mouseout", (ev) => {
    if (ev.target === pill || ev.target.closest?.("img") === hoveredImg) {
      hideTimer = setTimeout(() => { pill.style.display = "none"; }, 350);
    }
  });
  pill.addEventListener("mouseenter", () => clearTimeout(hideTimer));
  pill.addEventListener("click", () => { if (hoveredImg) openAnnotator(hoveredImg); });

  document.addEventListener("click", (ev) => {
    if (ev.altKey) {
      const im = ev.target.closest("img");
      if (im && !im.closest("dialog.cvf-dlg")) {
        ev.preventDefault();
        openAnnotator(im);
      }
    }
  });

  canvas.addEventListener("pointerdown", (ev) => {
    const r = canvas.getBoundingClientRect();
    dragStart = { x: (ev.clientX - r.left) / r.width, y: (ev.clientY - r.top) / r.height };
    canvas.setPointerCapture(ev.pointerId);
  });
  canvas.addEventListener("pointermove", (ev) => {
    if (!dragStart) return;
    const r = canvas.getBoundingClientRect();
    const cx = Math.max(0, Math.min(1, (ev.clientX - r.left) / r.width));
    const cy = Math.max(0, Math.min(1, (ev.clientY - r.top) / r.height));
    bbox = {
      x: Math.min(dragStart.x, cx),
      y: Math.min(dragStart.y, cy),
      w: Math.abs(cx - dragStart.x),
      h: Math.abs(cy - dragStart.y)
    };
    drawBox();
  });
  canvas.addEventListener("pointerup", () => { dragStart = null; });

  dlg.querySelector("#cvfClearBox").addEventListener("click", () => {
    bbox = null;
    bboxText.textContent = "Region: full image (drag on image to box)";
    drawBox();
  });
  dlg.querySelector("#cvfClose").addEventListener("click", () => dlg.close());
  dlg.addEventListener("click", (ev) => { if (ev.target === dlg) dlg.close(); });

  function buildPromptPayload() {
    const boxStr = bbox ? `normalized bbox [x=${bbox.x.toFixed(3)}, y=${bbox.y.toFixed(3)}, w=${bbox.w.toFixed(3)}, h=${bbox.h.toFixed(3)}]` : "full image";
    const note = noteEl.value.trim() || "(see boxed region)";
    return [
      `/fix-this Visual Gate & Renderer Defect`,
      `- **Image:** \`${activeImgSrc}\``,
      `- **Flagged Region:** ${boxStr}`,
      `- **Failed Component:** ${targetEl.value}`,
      `- **User Diagnosis:** ${note}`,
      `- **Required Actions:** (1) Append a new \`trainingExamples\` entry to \`docs/VISION_CRITIC_RUBRIC.json\` so the local vision analyzer never false-passes this again, (2) research root cause & prototype/implement the permanent fix, and (3) capture a new screenshot verifying the boxed defect is resolved.`
    ].join("\n");
  }

  dlg.querySelector("#cvfCopyBtn").addEventListener("click", async () => {
    const text = buildPromptPayload();
    try { await navigator.clipboard.writeText(text); } catch {}
    outEl.style.display = "block";
    outEl.textContent = "Copied to clipboard! Paste into Antigravity chat:\n\n" + text;
  });

  dlg.querySelector("#cvfLocalBtn").addEventListener("click", async () => {
    outEl.style.display = "block";
    outEl.textContent = "Contacting local feedback server (127.0.0.1:18999) / Ollama...";
    const payload = {
      image: activeImgSrc,
      bbox: bbox || { x: 0, y: 0, w: 1, h: 1 },
      target: targetEl.value,
      note: noteEl.value.trim() || "Visual defect flagged in boxed region."
    };
    try {
      const res = await fetch("http://127.0.0.1:18999/api/flag", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload)
      });
      const data = await res.json();
      outEl.textContent = `[Saved to VISION_CRITIC_RUBRIC.json as ${data.trainId}]\n\n${data.ideas}`;
      return;
    } catch {}
    // Fallback: query Ollama directly if running on 11434
    try {
      const prompt = `A user flagged a visual defect in Project Chimera.\nImage: ${payload.image}\nRegion: ${JSON.stringify(payload.bbox)}\nFailed: ${payload.target}\nNote: ${payload.note}\n\nProvide: (1) Likely root cause, (2) 3 concrete research/prototype ideas to fix it permanently.`;
      const r2 = await fetch("http://127.0.0.1:11434/api/generate", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ model: "llama3.2:1b", prompt, stream: false })
      });
      const d2 = await r2.json();
      outEl.textContent = `[Ollama Direct Prototype Ideas — start scripts/chimera_visual_feedback_server.ps1 to auto-save to VISION_CRITIC_RUBRIC.json]\n\n${d2.response}`;
    } catch {
      outEl.textContent = "Local feedback server (port 18999) and Ollama (port 11434) are offline.\nUse 'Copy /fix-this + Rubric Prompt for Antigravity' above, or run:\npowershell -ExecutionPolicy Bypass -File scripts/chimera_visual_feedback_server.ps1";
    }
  });
})();
