// SanctionScreen demo page — plain JS, no framework, no build step.
//
// API-key handling (see docs/DECISIONS.md "Phase 5: demo page API key"):
// this page first tries GET /demo/config, a Development-only, same-origin
// convenience endpoint that hands back the server's own configured
// X-Api-Key value so the demo works with zero manual setup. If that
// endpoint isn't available (e.g. the API isn't running in Development), the
// "Use a different API key…" link reveals a plain text box so a key can be
// pasted in by hand instead. Neither path is a security boundary — this is
// a demo page, not a deployed client.

(() => {
  const nameInput = document.getElementById("nameInput");
  const thresholdSlider = document.getElementById("thresholdSlider");
  const thresholdValue = document.getElementById("thresholdValue");
  const entityTypeSelect = document.getElementById("entityTypeSelect");
  const maxResultsInput = document.getElementById("maxResultsInput");
  const screenBtn = document.getElementById("screenBtn");
  const btnSpinner = screenBtn.querySelector(".btn-spinner");
  const btnLabel = screenBtn.querySelector(".btn-label");
  const apiKeyToggle = document.getElementById("apiKeyToggle");
  const apiKeyPanel = document.getElementById("apiKeyPanel");
  const apiKeyInput = document.getElementById("apiKeyInput");
  const messageBanner = document.getElementById("messageBanner");
  const resultsCard = document.getElementById("resultsCard");
  const resultsTitle = document.getElementById("resultsTitle");
  const resultsMeta = document.getElementById("resultsMeta");
  const resultsBody = document.getElementById("resultsBody");
  const apiStatusDot = document.getElementById("apiStatusDot");
  const apiStatusLabel = document.getElementById("apiStatusLabel");

  let autoDetectedApiKey = "";

  function effectiveApiKey() {
    const manual = apiKeyInput.value.trim();
    return manual.length > 0 ? manual : autoDetectedApiKey;
  }

  function showBanner(kind, text) {
    messageBanner.className = `banner banner-${kind}`;
    messageBanner.textContent = text;
    messageBanner.hidden = false;
  }

  function hideBanner() {
    messageBanner.hidden = true;
    messageBanner.textContent = "";
  }

  function setLoading(isLoading) {
    screenBtn.disabled = isLoading;
    btnSpinner.hidden = !isLoading;
    btnLabel.textContent = isLoading ? "Screening…" : "Screen";
  }

  function scoreBand(score) {
    if (score >= 0.95) return "band-high";
    if (score >= 0.85) return "band-mid";
    return "band-low";
  }

  function formatPct(score) {
    return `${Math.round(score * 1000) / 10}%`;
  }

  function clearResults() {
    resultsBody.innerHTML = "";
    resultsCard.hidden = true;
  }

  function renderExplanation(explanation) {
    if (!explanation || explanation.length === 0) {
      return '<p style="color:var(--ink-faint);font-size:0.84rem;margin:8px 10px 0;">No token-level explanation available.</p>';
    }

    const rows = explanation
      .map((entry) => {
        const similarityPct = typeof entry.similarity === "number" ? formatPct(entry.similarity) : "—";
        return `
          <tr>
            <td>${escapeHtml(entry.input ?? "—")}</td>
            <td>${escapeHtml(entry.candidate ?? "—")}</td>
            <td>${similarityPct}</td>
            <td><span class="rule-tag">${escapeHtml(entry.rule ?? "—")}</span></td>
          </tr>`;
      })
      .join("");

    return `
      <table class="explain-table">
        <thead>
          <tr><th>Input token</th><th>Candidate token</th><th>Similarity</th><th>Rule</th></tr>
        </thead>
        <tbody>${rows}</tbody>
      </table>`;
  }

  function escapeHtml(value) {
    return String(value)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function renderResults(result) {
    resultsBody.innerHTML = "";
    resultsTitle.textContent = `Results for "${result.queryName}"`;
    resultsMeta.textContent =
      `${result.matches.length} match(es) above threshold ${result.thresholdUsed} · ${result.durationMs} ms`;

    if (result.matches.length === 0) {
      resultsBody.innerHTML = `<tr class="empty-row"><td colspan="6">No matches found above the selected threshold.</td></tr>`;
      resultsCard.hidden = false;
      return;
    }

    result.matches.forEach((match, index) => {
      const row = document.createElement("tr");
      row.className = "result-row";
      row.innerHTML = `
        <td>${index + 1}</td>
        <td>
          <span class="matched-name">${escapeHtml(match.matchedName)}</span>
          <span class="matched-name-sub">${escapeHtml(match.sourceList)} · ${escapeHtml(match.sourceId)}</span>
        </td>
        <td>${escapeHtml(match.sourceList)}</td>
        <td><span class="type-badge">${escapeHtml(match.entityType)}</span></td>
        <td>
          <div class="score-cell">
            <div class="score-track"><div class="score-fill ${scoreBand(match.score)}" style="width:${match.score * 100}%"></div></div>
            <span class="score-pct">${formatPct(match.score)}</span>
          </div>
        </td>
        <td><button type="button" class="expand-btn" aria-label="Show explanation">▶</button></td>
      `;

      const detailRow = document.createElement("tr");
      detailRow.className = "detail-row";
      detailRow.hidden = true;
      const detailCell = document.createElement("td");
      detailCell.colSpan = 6;
      detailCell.innerHTML = renderExplanation(match.explanation);
      detailRow.appendChild(detailCell);

      const expandBtn = row.querySelector(".expand-btn");
      expandBtn.addEventListener("click", () => {
        detailRow.hidden = !detailRow.hidden;
        expandBtn.classList.toggle("expanded", !detailRow.hidden);
      });

      resultsBody.appendChild(row);
      resultsBody.appendChild(detailRow);
    });

    resultsCard.hidden = false;
  }

  async function screenName() {
    const name = nameInput.value.trim();
    if (!name) {
      showBanner("error", "Enter a name to screen.");
      nameInput.focus();
      return;
    }

    hideBanner();
    clearResults();
    setLoading(true);

    const body = {
      name,
      threshold: Number(thresholdSlider.value),
      entityType: entityTypeSelect.value || null,
      maxResults: Number(maxResultsInput.value) || null,
    };

    try {
      const response = await fetch("/api/v1/screening/name", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Api-Key": effectiveApiKey(),
        },
        body: JSON.stringify(body),
      });

      if (!response.ok) {
        await handleErrorResponse(response);
        return;
      }

      const result = await response.json();
      renderResults(result);
    } catch (err) {
      showBanner("error", `Could not reach the API: ${err.message}`);
    } finally {
      setLoading(false);
    }
  }

  async function handleErrorResponse(response) {
    let detail = `Request failed with status ${response.status}.`;
    try {
      const problem = await response.json();
      if (problem.title || problem.detail) {
        detail = [problem.title, problem.detail].filter(Boolean).join(" — ");
      }
      if (problem.errors) {
        const fieldErrors = Object.entries(problem.errors)
          .map(([field, messages]) => `${field}: ${[].concat(messages).join(" ")}`)
          .join(" | ");
        if (fieldErrors) {
          detail += ` (${fieldErrors})`;
        }
      }
    } catch {
      // Response wasn't JSON — fall back to the generic status-based message.
    }

    if (response.status === 401 || response.status === 403) {
      detail += " Check the API key (see “Use a different API key…” below the Screen button).";
    }

    showBanner("error", detail);
  }

  async function detectApiKey() {
    try {
      const response = await fetch("/demo/config");
      if (response.ok) {
        const config = await response.json();
        autoDetectedApiKey = config.apiKey || "";
      }
    } catch {
      // Not reachable (e.g. not running in Development) — the manual
      // "Use a different API key…" box covers this case.
    }
  }

  async function checkHealth() {
    try {
      const response = await fetch("/health");
      if (response.ok) {
        apiStatusDot.className = "status-dot status-ok";
        apiStatusLabel.textContent = "API connected";
      } else {
        apiStatusDot.className = "status-dot status-bad";
        apiStatusLabel.textContent = "API unhealthy";
      }
    } catch {
      apiStatusDot.className = "status-dot status-bad";
      apiStatusLabel.textContent = "API unreachable";
    }
  }

  thresholdSlider.addEventListener("input", () => {
    thresholdValue.textContent = Number(thresholdSlider.value).toFixed(2);
  });

  document.querySelectorAll(".chip").forEach((chip) => {
    chip.addEventListener("click", () => {
      nameInput.value = chip.dataset.example;
      nameInput.focus();
    });
  });

  apiKeyToggle.addEventListener("click", (event) => {
    event.preventDefault();
    apiKeyPanel.hidden = !apiKeyPanel.hidden;
  });

  screenBtn.addEventListener("click", screenName);
  nameInput.addEventListener("keydown", (event) => {
    if (event.key === "Enter") {
      screenName();
    }
  });

  detectApiKey();
  checkHealth();
})();
