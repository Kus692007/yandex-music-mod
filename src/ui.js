(() => {
  if (window.__ymModUiLoaded) {
    try {
      if (typeof window.__ymModUiRefresh === "function") {
        window.__ymModUiRefresh();
      }
    } catch (error) {}
    return;
  }
  window.__ymModUiLoaded = true;

  const API_BASE = "ymmod://api/";

  async function getState() {
    const response = await fetch(API_BASE + "state?_=" + Date.now(), { cache: "no-store" });
    if (!response.ok) {
      throw new Error("HTTP " + response.status);
    }
    return response.json();
  }

  async function callAction(params) {
    const query = new URLSearchParams(params).toString();
    const response = await fetch(API_BASE + "action?" + query + "&_=" + Date.now(), {
      method: "POST",
      cache: "no-store"
    });
    if (!response.ok) {
      throw new Error("HTTP " + response.status);
    }
    return response.json();
  }

  let state = null;
  let gallerySignature = "";
  let overlayOpen = false;

  const root = document.createElement("div");
  root.id = "ymmod-root";
  root.innerHTML = `
    <button id="ymmod-open-btn" type="button" title="Настройки оформления и оптимизации">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true">
        <path d="M4 7h9M19 7h1M4 17h1M11 17h9"></path>
        <circle cx="16" cy="7" r="2.4"></circle>
        <circle cx="8" cy="17" r="2.4"></circle>
      </svg>
      <span class="ymm-open-label">Настройки мода</span>
    </button>
    <div id="ymmod-overlay" aria-hidden="true">
      <div id="ymmod-panel" role="dialog" aria-modal="true" aria-label="Оформление и оптимизация">
        <div class="ymm-head">
          <div>
            <h2 class="ymm-title">Оформление и оптимизация</h2>
            <div class="ymm-sub" id="ymm-sub">Yandex Music Mod · настройки применяются сразу</div>
          </div>
          <button type="button" class="ymm-close" id="ymm-close" aria-label="Закрыть">×</button>
        </div>
        <div class="ymm-error" id="ymm-error" role="alert"></div>

        <div class="ymm-section">
          <div class="ymm-section-title">Оптимизация и эффекты</div>
          <div class="ymm-row">
            <div class="ymm-row-text">
              <div class="ymm-label">Экономия ресурсов</div>
              <div class="ymm-desc">Отключает анимации, переходы и backdrop-blur</div>
            </div>
            <button type="button" class="ymm-switch" role="switch" aria-checked="false" aria-label="Экономия ресурсов" data-key="optimize"></button>
          </div>
          <div class="ymm-row">
            <div class="ymm-row-text">
              <div class="ymm-label">Скрывать визуализатор «Моей волны»</div>
              <div class="ymm-desc">Убирает тяжёлый canvas-фон на главной странице</div>
            </div>
            <button type="button" class="ymm-switch" role="switch" aria-checked="false" aria-label="Скрывать визуализатор" data-key="hideVisualizer"></button>
          </div>
          <div class="ymm-row">
            <div class="ymm-row-text">
              <div class="ymm-label">Скрывать полосы прокрутки</div>
              <div class="ymm-desc">Более чистый вид; прокрутка колесом работает</div>
            </div>
            <button type="button" class="ymm-switch" role="switch" aria-checked="false" aria-label="Скрывать полосы прокрутки" data-key="hideScrollbars"></button>
          </div>
          <div class="ymm-row">
            <div class="ymm-row-text">
              <div class="ymm-label">Случайный фон при запуске</div>
              <div class="ymm-desc">Каждый запуск — случайный фон из папки backgrounds</div>
            </div>
            <button type="button" class="ymm-switch" role="switch" aria-checked="false" aria-label="Случайный фон при запуске" data-key="randomBackground"></button>
          </div>
        </div>

        <div class="ymm-section">
          <div class="ymm-section-title">Фон</div>
          <div class="ymm-gallery" id="ymm-gallery"></div>
          <div class="ymm-actions">
            <button type="button" class="ymm-btn" id="ymm-refresh-bg">Обновить список</button>
            <button type="button" class="ymm-btn ymm-btn-accent" id="ymm-open-bg">Открыть папку фонов</button>
            <span class="ymm-hint">JPG · PNG · WebP · GIF · BMP · AVIF</span>
          </div>
        </div>

        <div class="ymm-section" id="ymm-tune-section">
          <div class="ymm-section-title">Настройки фона</div>
          <div class="ymm-slider-row">
            <div class="ymm-slider-top">
              <span class="ymm-label">Затемнение фона</span>
              <span class="ymm-value" id="ymm-dim-val">30%</span>
            </div>
            <input type="range" class="ymm-range" id="ymm-dim" min="0" max="0.85" step="0.01" aria-label="Затемнение фона">
          </div>
          <div class="ymm-slider-row">
            <div class="ymm-slider-top">
              <span class="ymm-label">Плотность панелей</span>
              <span class="ymm-value" id="ymm-panel-val">50%</span>
            </div>
            <input type="range" class="ymm-range" id="ymm-panel" min="0.15" max="0.90" step="0.01" aria-label="Плотность панелей">
          </div>
          <div class="ymm-desc" id="ymm-tune-hint">Выберите фон, чтобы настроить затемнение и плотность панелей.</div>
        </div>

        <div class="ymm-foot">
          <div class="ymm-note">Настройки сохраняются в config.json. После обновления Яндекс Музыки запустите install.bat в папке мода.</div>
          <div class="ymm-actions">
            <button type="button" class="ymm-btn" id="ymm-open-mod">Открыть папку мода</button>
            <button type="button" class="ymm-btn" id="ymm-reload">Перечитать config.json</button>
          </div>
        </div>
      </div>
    </div>
  `;
  document.body.appendChild(root);

  const $ = (id) => root.querySelector("#" + id);
  const openBtn = $("ymmod-open-btn");
  const overlay = $("ymmod-overlay");
  const gallery = $("ymm-gallery");
  const errorEl = $("ymm-error");
  const subEl = $("ymm-sub");
  const tuneSection = $("ymm-tune-section");
  const tuneHint = $("ymm-tune-hint");
  const dimInput = $("ymm-dim");
  const dimVal = $("ymm-dim-val");
  const panelInput = $("ymm-panel");
  const panelVal = $("ymm-panel-val");
  const switches = Array.from(root.querySelectorAll(".ymm-switch"));
  const switchMap = {};
  switches.forEach((el) => {
    switchMap[el.getAttribute("data-key")] = el;
  });

  function showError(message) {
    errorEl.textContent = message;
    errorEl.classList.add("is-visible");
  }

  function hideError() {
    errorEl.textContent = "";
    errorEl.classList.remove("is-visible");
  }

  function formatPercent(value) {
    return Math.round(value * 100) + "%";
  }

  function buildGallery() {
    gallery.textContent = "";
    const items = [{ name: "", url: null }].concat(
      (state && state.backgrounds ? state.backgrounds : []).map((item) => ({ name: item.name, url: item.url }))
    );
    const selected = state && state.config ? state.config.background : "";
    items.forEach((item) => {
      const card = document.createElement("button");
      card.type = "button";
      card.className = "ymm-bg-card";
      if (item.name === "") {
        card.classList.add("is-none");
        card.title = "Без фона (стандартный вид)";
      } else {
        card.title = item.name;
        const safeUrl = String(item.url || "").replace(/"/g, "%22").replace(/\s/g, "%20");
        card.style.backgroundImage = 'url("' + safeUrl + '")';
        const label = document.createElement("span");
        label.className = "ymm-bg-name";
        label.textContent = item.name;
        card.appendChild(label);
      }
      if (item.name === selected) {
        card.classList.add("is-selected");
      }
      card.setAttribute("aria-pressed", item.name === selected ? "true" : "false");
      const check = document.createElement("span");
      check.className = "ymm-bg-check";
      check.textContent = "✓";
      card.appendChild(check);
      card.addEventListener("click", () => {
        if (!state || state.config.background === item.name) {
          return;
        }
        selectBackground(item.name);
      });
      gallery.appendChild(card);
    });
  }

  function applyState(next) {
    if (!next || !next.config) {
      return;
    }
    state = next;
    const config = state.config;
    const backgrounds = state.backgrounds || [];
    const bgActive = backgrounds.some((item) => item.name === config.background);

    subEl.textContent = "Yandex Music Mod v" + (state.version || "") + " · настройки применяются сразу";

    switches.forEach((el) => {
      const key = el.getAttribute("data-key");
      const value = !!config[key];
      el.classList.toggle("is-on", value);
      el.setAttribute("aria-checked", value ? "true" : "false");
    });

    if (document.activeElement !== dimInput) {
      dimInput.value = String(config.dim);
    }
    if (document.activeElement !== panelInput) {
      panelInput.value = String(config.panelOpacity);
    }
    dimVal.textContent = formatPercent(Number(config.dim));
    panelVal.textContent = formatPercent(Number(config.panelOpacity));
    dimInput.disabled = !bgActive;
    panelInput.disabled = !bgActive;
    tuneSection.classList.toggle("ymm-tune-disabled", !bgActive);
    if (bgActive) {
      tuneHint.style.display = "none";
    } else {
      tuneHint.style.display = "block";
      tuneHint.textContent = config.background
        ? "Файл фона не найден в папке backgrounds — выберите фон из галереи."
        : "Выберите фон, чтобы настроить затемнение и плотность панелей.";
    }

    const signature = JSON.stringify([config.background, backgrounds.map((item) => [item.name, item.url])]);
    if (signature !== gallerySignature) {
      gallerySignature = signature;
      buildGallery();
    }
  }

  async function refreshState() {
    try {
      hideError();
      applyState(await getState());
    } catch (error) {
      showError("Не удалось получить настройки мода: " + (error && error.message ? error.message : error));
    }
  }

  async function runAction(params) {
    try {
      hideError();
      applyState(await callAction(params));
    } catch (error) {
      showError("Не удалось применить настройку: " + (error && error.message ? error.message : error));
    }
  }

  function selectBackground(name) {
    if (!state || state.config.background === name) {
      return;
    }
    const optimistic = {
      ...state,
      config: { ...state.config, background: name }
    };
    applyState(optimistic);
    runAction({ type: "set", key: "background", value: name });
  }

  switches.forEach((el) => {
    el.addEventListener("click", () => {
      if (!state) {
        return;
      }
      const key = el.getAttribute("data-key");
      const nextValue = !state.config[key];
      applyState({
        ...state,
        config: { ...state.config, [key]: nextValue }
      });
      runAction({ type: "set", key, value: nextValue ? "1" : "0" });
    });
  });

  function setupSlider(input, valueEl, key, formatter) {
    let timer = null;
    let pending = null;
    const send = () => {
      if (pending === null) {
        return;
      }
      const value = pending;
      pending = null;
      runAction({ type: "set", key, value: String(value) });
    };
    input.addEventListener("input", () => {
      if (!state) {
        return;
      }
      const value = Number(input.value);
      valueEl.textContent = formatter(value);
      pending = value;
      clearTimeout(timer);
      timer = setTimeout(send, 90);
    });
    input.addEventListener("change", () => {
      clearTimeout(timer);
      send();
    });
  }
  setupSlider(dimInput, dimVal, "dim", formatPercent);
  setupSlider(panelInput, panelVal, "panelOpacity", formatPercent);

  function setOverlay(open) {
    overlayOpen = !!open;
    overlay.classList.toggle("is-open", overlayOpen);
    overlay.setAttribute("aria-hidden", overlayOpen ? "false" : "true");
    if (overlayOpen) {
      hideError();
      refreshState();
    }
  }

  openBtn.addEventListener("click", () => setOverlay(!overlayOpen));
  $("ymm-close").addEventListener("click", () => setOverlay(false));
  overlay.addEventListener("mousedown", (event) => {
    if (event.target === overlay) {
      setOverlay(false);
    }
  });
  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape" && overlayOpen) {
      setOverlay(false);
    }
  });

  $("ymm-refresh-bg").addEventListener("click", () => runAction({ type: "refresh" }));
  $("ymm-open-bg").addEventListener("click", () => runAction({ type: "openBg" }));
  $("ymm-open-mod").addEventListener("click", () => runAction({ type: "openMod" }));
  $("ymm-reload").addEventListener("click", () => runAction({ type: "reload" }));

  window.addEventListener("ymmod:state", (event) => {
    if (event && event.detail) {
      applyState(event.detail);
    }
  });

  window.__ymModUiRefresh = refreshState;
  refreshState();
})();
