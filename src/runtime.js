/* YM-MOD START v1.3.0 */
(() => {
  const MOD_VERSION = "1.3.0";
  const modElectron = require("electron");
  const modFs = require("node:fs");
  const modPath = require("node:path");
  const MOD_SCHEME = "ymmod";
  const MOD_DIR = modPath.join(modElectron.app.getPath("appData"), "YandexMusicMod");
  const MOD_BG_DIR = modPath.join(MOD_DIR, "backgrounds");
  const MOD_CONFIG_PATH = modPath.join(MOD_DIR, "config.json");
  const MOD_LOG_PATH = modPath.join(MOD_DIR, "mod.log");
  const MOD_UI_JS = modPath.join(MOD_DIR, "ui.js");
  const MOD_UI_CSS = modPath.join(MOD_DIR, "ui.css");
  const MOD_DEFAULTS = {
    optimize: true,
    hideVisualizer: true,
    hideScrollbars: false,
    randomBackground: false,
    background: "default.jpg",
    dim: 0.30,
    panelOpacity: 0.50
  };
  const MOD_BOOL_KEYS = ["optimize", "hideVisualizer", "hideScrollbars", "randomBackground"];
  const MOD_NUM_KEYS = ["dim", "panelOpacity"];
  const MOD_ALLOWED_KEYS = new Set([...MOD_BOOL_KEYS, ...MOD_NUM_KEYS, "background"]);
  const MOD_IMAGE_TYPES = {
    ".jpg": "image/jpeg",
    ".jpeg": "image/jpeg",
    ".png": "image/png",
    ".webp": "image/webp",
    ".gif": "image/gif",
    ".bmp": "image/bmp",
    ".avif": "image/avif"
  };
  const MOD_CORS_HEADERS = {
    "Access-Control-Allow-Origin": "*",
    "Access-Control-Allow-Methods": "GET, POST, OPTIONS",
    "Access-Control-Allow-Headers": "*",
    "Cache-Control": "no-store"
  };
  let modConfig = { ...MOD_DEFAULTS };
  const modWindowStates = new WeakMap();

  const modLog = (message) => {
    try {
      modFs.mkdirSync(MOD_DIR, { recursive: true });
      const stat = modFs.existsSync(MOD_LOG_PATH) ? modFs.statSync(MOD_LOG_PATH) : null;
      if (stat && stat.size > 200000) {
        modFs.writeFileSync(MOD_LOG_PATH, "", "utf8");
      }
      modFs.appendFileSync(MOD_LOG_PATH, `[${new Date().toISOString()}] [v${MOD_VERSION}] ${message}\n`, "utf8");
    } catch (error) {}
  };

  const modEnsureDirs = () => {
    try {
      modFs.mkdirSync(MOD_BG_DIR, { recursive: true });
    } catch (error) {
      modLog("mkdir: " + error.message);
    }
  };

  const modClamp = (value, min, max, fallback) => {
    const number = typeof value === "number" ? value : Number(value);
    if (!Number.isFinite(number)) {
      return fallback;
    }
    return Math.min(max, Math.max(min, number));
  };

  const modNormalizeConfig = (raw) => {
    const source = raw && typeof raw === "object" ? raw : {};
    return {
      optimize: source.optimize !== false,
      hideVisualizer: source.hideVisualizer !== false,
      hideScrollbars: source.hideScrollbars === true,
      randomBackground: source.randomBackground === true,
      background: typeof source.background === "string" ? source.background.trim() : MOD_DEFAULTS.background,
      dim: modClamp(source.dim, 0, 0.85, MOD_DEFAULTS.dim),
      panelOpacity: modClamp(source.panelOpacity, 0.15, 0.9, MOD_DEFAULTS.panelOpacity)
    };
  };

  const modSaveConfig = () => {
    try {
      modEnsureDirs();
      modFs.writeFileSync(MOD_CONFIG_PATH, JSON.stringify(modConfig, null, 2) + "\n", "utf8");
    } catch (error) {
      modLog("saveCfg: " + error.message);
    }
  };

  const modIsAllowedImage = (name) => {
    if (typeof name !== "string" || !name || name !== modPath.basename(name) || /[\\/]/.test(name)) {
      return false;
    }
    return Object.prototype.hasOwnProperty.call(MOD_IMAGE_TYPES, modPath.extname(name).toLowerCase());
  };

  const modResolveBackground = (name) => {
    if (!modIsAllowedImage(name)) {
      return null;
    }
    const fullPath = modPath.resolve(MOD_BG_DIR, name);
    if (modPath.dirname(fullPath) !== modPath.resolve(MOD_BG_DIR)) {
      return null;
    }
    try {
      const stat = modFs.statSync(fullPath);
      return stat.isFile() ? { fullPath, stat } : null;
    } catch (error) {
      return null;
    }
  };

  const modListBackgrounds = () => {
    modEnsureDirs();
    try {
      return modFs.readdirSync(MOD_BG_DIR, { withFileTypes: true })
        .filter((entry) => entry.isFile() && modIsAllowedImage(entry.name))
        .map((entry) => entry.name)
        .sort((a, b) => a.localeCompare(b, "ru"));
    } catch (error) {
      modLog("listBg: " + error.message);
      return [];
    }
  };

  const modGetBackgroundUrl = (name) => {
    const resolved = modResolveBackground(name);
    if (!resolved) {
      return null;
    }
    return `${MOD_SCHEME}://bg/${encodeURIComponent(name)}?v=${Math.round(resolved.stat.mtimeMs)}`;
  };

  const modLoadConfig = () => {
    modEnsureDirs();
    try {
      if (!modFs.existsSync(MOD_CONFIG_PATH)) {
        modConfig = modNormalizeConfig(MOD_DEFAULTS);
        modSaveConfig();
        return modConfig;
      }
      const text = modFs.readFileSync(MOD_CONFIG_PATH, "utf8").replace(/^\uFEFF/, "");
      modConfig = modNormalizeConfig(JSON.parse(text));
    } catch (error) {
      modLog("loadCfg: " + error.message);
    }
    return modConfig;
  };

  const modApplyStartupRandom = () => {
    if (!modConfig.randomBackground) {
      return;
    }
    const list = modListBackgrounds();
    if (!list.length) {
      return;
    }
    let candidates = list;
    if (list.length > 1 && modConfig.background) {
      const filtered = list.filter((name) => name !== modConfig.background);
      if (filtered.length) {
        candidates = filtered;
      }
    }
    modConfig.background = candidates[Math.floor(Math.random() * candidates.length)];
    modSaveConfig();
  };

  const modGetState = () => ({
    version: MOD_VERSION,
    config: { ...modConfig },
    backgrounds: modListBackgrounds()
      .map((name) => ({ name, url: modGetBackgroundUrl(name) }))
      .filter((item) => item.url)
  });

  const modGetMainWindow = () => {
    try {
      return modElectron.BrowserWindow.getAllWindows().find((window) => window && !window.isDestroyed()) || null;
    } catch (error) {
      return null;
    }
  };

  const modBuildCss = () => {
    const chunks = [];
    if (modConfig.optimize) {
      chunks.push(`
*, *::before, *::after {
  transition-duration: 0.001ms !important;
  transition-delay: 0ms !important;
  animation-delay: 0ms !important;
  scroll-behavior: auto !important;
  backdrop-filter: none !important;
  -webkit-backdrop-filter: none !important;
}
*:not([class*="Spinner"]):not([class*="Loader"]):not([class*="spinner"]):not([class*="loader"]):not([class*="Skeleton"]):not([class*="shimmer"]) {
  animation-duration: 0.001ms !important;
  animation-iteration-count: 1 !important;
}
`);
    }
    if (modConfig.hideVisualizer) {
      chunks.push(`
canvas,
[class*="VibeWidgetAnimation"] {
  display: none !important;
}
`);
    }
    if (modConfig.hideScrollbars) {
      chunks.push(`
* {
  scrollbar-width: none !important;
}
*::-webkit-scrollbar {
  width: 0 !important;
  height: 0 !important;
  display: none !important;
}
`);
    }
    const background = modConfig.background ? modResolveBackground(modConfig.background) : null;
    if (background) {
      const dim = modClamp(modConfig.dim, 0, 0.85, MOD_DEFAULTS.dim).toFixed(2);
      const panel = modClamp(modConfig.panelOpacity, 0.15, 0.9, MOD_DEFAULTS.panelOpacity);
      const strong = Math.min(panel + 0.08, 0.95).toFixed(2);
      const player = Math.min(panel + 0.20, 0.94).toFixed(2);
      const url = `${MOD_SCHEME}://bg/${encodeURIComponent(modConfig.background)}?v=${Math.round(background.stat.mtimeMs)}`;
      chunks.push(`
html {
  background-color: #05070c !important;
}
body.ym-dark-theme {
  background-color: #05070c !important;
  background-image: linear-gradient(rgba(0, 0, 0, ${dim}), rgba(0, 0, 0, ${dim})), url("${url}") !important;
  background-position: center center, center center !important;
  background-size: cover, cover !important;
  background-repeat: no-repeat, no-repeat !important;
  background-attachment: fixed, fixed !important;
  --ymmod-panel: rgba(13, 14, 18, ${panel.toFixed(2)});
  --ymmod-panel-strong: rgba(10, 11, 15, ${strong});
  --ymmod-player: rgba(12, 13, 17, ${player});
  --ym-background-color-primary-enabled-basic: transparent !important;
  --ym-background-color-primary-enabled-content: var(--ymmod-panel) !important;
  --ym-background-color-primary-enabled-popover: rgba(22, 23, 28, 0.92) !important;
  --ym-background-color-primary-enabled-overlay: rgba(0, 0, 0, 0.55) !important;
  --ym-background-color-primary-enabled-header: rgba(10, 11, 15, 0.35) !important;
  --ym-background-color-primary-enabled-player: var(--ymmod-player) !important;
  --ym-background-color-primary-enabled-menu: rgba(22, 23, 28, 0.88) !important;
  --ym-background-color-secondary-enabled-blur: rgba(28, 29, 35, 0.9) !important;
  --ym-controls-color-secondary-card-enabled: rgba(26, 27, 33, 0.72) !important;
  --ym-controls-color-secondary-card-hovered: rgba(42, 43, 52, 0.85) !important;
}
body.ym-dark-theme div[class*="CommonLayout_root"],
body.ym-dark-theme div[class*="WithTopBanner_root"],
body.ym-dark-theme div[class*="WithTopBanner_content"],
body.ym-dark-theme div[class*="DefaultLayout_root"] {
  background-color: transparent !important;
  background-image: none !important;
}
body.ym-dark-theme aside[class*="Navbar_root"] {
  background-color: var(--ymmod-panel-strong) !important;
  border-radius: 14px !important;
  box-shadow: inset 0 0 0 1px rgba(255, 255, 255, 0.06) !important;
}
body.ym-dark-theme div[class*="Content_root"] {
  background-color: transparent !important;
}
body.ym-dark-theme main[class*="Content_main"] {
  background-color: var(--ymmod-panel) !important;
  border-radius: 16px !important;
}
body.ym-dark-theme section[class*="CommonLayout_playerBar"] {
  background-color: var(--ymmod-player) !important;
  background-image: none !important;
  box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.06) !important;
}
body.ym-dark-theme section[class*="VibePlayerBar_root"] {
  background-color: transparent !important;
}
`);
    }
    try {
      if (modFs.existsSync(MOD_UI_CSS)) {
        chunks.push(modFs.readFileSync(MOD_UI_CSS, "utf8"));
      }
    } catch (error) {
      modLog("uiCss: " + error.message);
    }
    return chunks.join("\n");
  };

  const modApply = (window) => {
    const state = modWindowStates.get(window);
    if (!state) {
      return Promise.resolve();
    }
    state.chain = state.chain.then(async () => {
      if (window.isDestroyed() || window.webContents.isDestroyed()) {
        return;
      }
      const webContents = window.webContents;
      if (state.cssKey) {
        const oldKey = state.cssKey;
        state.cssKey = null;
        try {
          await webContents.removeInsertedCSS(oldKey);
        } catch (error) {}
      }
      if (!webContents.getURL().startsWith("music-application://desktop")) {
        return;
      }
      const css = modBuildCss();
      if (!css.trim()) {
        return;
      }
      try {
        state.cssKey = await webContents.insertCSS(css, { cssOrigin: "author" });
      } catch (error) {
        modLog("insertCSS: " + error.message);
      }
    }).catch((error) => {
      modLog("apply: " + error.message);
    });
    return state.chain;
  };

  const modInjectUi = (window) => {
    try {
      if (!window || window.isDestroyed() || window.webContents.isDestroyed()) {
        return;
      }
      if (!window.webContents.getURL().startsWith("music-application://desktop")) {
        return;
      }
      if (!modFs.existsSync(MOD_UI_JS)) {
        modLog("ui.js not found");
        return;
      }
      const uiJs = modFs.readFileSync(MOD_UI_JS, "utf8");
      window.webContents.executeJavaScript(uiJs + "\n//# sourceURL=ymmod-ui.js", true).catch((error) => {
        modLog("ui: " + error.message);
      });
    } catch (error) {
      modLog("ui inject: " + error.message);
    }
  };

  const modBroadcastState = (window) => {
    try {
      const target = window && !window.isDestroyed() ? window : modGetMainWindow();
      if (!target || target.isDestroyed() || target.webContents.isDestroyed()) {
        return;
      }
      const payload = JSON.stringify(modGetState());
      target.webContents.executeJavaScript(
        `window.dispatchEvent(new CustomEvent("ymmod:state", { detail: ${payload} }))`
      ).catch(() => {});
    } catch (error) {
      modLog("broadcast: " + error.message);
    }
  };

  const modRefreshTray = (window) => {
    try {
      if (typeof updateTrayMenu === "function" && window && !window.isDestroyed()) {
        updateTrayMenu(window);
      }
    } catch (error) {
      modLog("tray: " + error.message);
    }
  };

  const modUpdateConfig = (patch, window) => {
    const target = window && !window.isDestroyed() ? window : modGetMainWindow();
    modConfig = modNormalizeConfig({ ...modConfig, ...patch });
    modSaveConfig();
    if (target) {
      modApply(target);
      modRefreshTray(target);
      modBroadcastState(target);
    }
  };

  const modReloadConfig = (window) => {
    const target = window && !window.isDestroyed() ? window : modGetMainWindow();
    modLoadConfig();
    if (target) {
      modApply(target);
      modRefreshTray(target);
      modBroadcastState(target);
    }
  };

  const modCreateSubmenu = (window) => {
    const backgrounds = modListBackgrounds();
    const backgroundItems = [
      {
        label: "Без фона (стандартный вид)",
        type: "radio",
        checked: modConfig.background === "",
        click: () => modUpdateConfig({ background: "" }, window)
      },
      ...backgrounds.map((name) => ({
        label: name,
        type: "radio",
        checked: modConfig.background === name,
        click: () => modUpdateConfig({ background: name }, window)
      }))
    ];
    if (!backgrounds.length) {
      backgroundItems.push({
        label: "Нет изображений в папке backgrounds",
        enabled: false
      });
    }
    const addMenu = (template, targetWindow) => {
      const target = targetWindow && !targetWindow.isDestroyed() ? targetWindow : window;
      const submenu = [
        {
          label: "Экономия ресурсов (меньше анимаций)",
          type: "checkbox",
          checked: modConfig.optimize !== false,
          click: (menuItem) => modUpdateConfig({ optimize: menuItem.checked, hideVisualizer: menuItem.checked }, target)
        },
        { type: "separator" },
        {
          label: "Фон",
          submenu: [
            ...backgroundItems.map((item) => ({
              ...item,
              click: () => {
                if (item.enabled === false) {
                  return;
                }
                const name = item.label === "Без фона (стандартный вид)" ? "" : item.label;
                modUpdateConfig({ background: name }, target);
              }
            })),
            { type: "separator" },
            {
              label: "Обновить список фонов",
              click: () => modRefreshTray(target)
            },
            {
              label: "Открыть папку фонов",
              click: () => {
                modEnsureDirs();
                modElectron.shell.openPath(MOD_BG_DIR);
              }
            }
          ]
        },
        { type: "separator" },
        {
          label: "Открыть папку мода",
          click: () => {
            modEnsureDirs();
            modElectron.shell.openPath(MOD_DIR);
          }
        },
        {
          label: "Перечитать config.json",
          click: () => modReloadConfig(target)
        }
      ];
      const modItems = [
        { type: "separator" },
        {
          label: "Оформление и оптимизация",
          submenu
        }
      ];
      const quitIndex = template.findIndex((item) => item && item.role === "quit");
      if (quitIndex >= 0) {
        template.splice(quitIndex, 0, ...modItems);
      } else {
        template.push(...modItems);
      }
    };
    return addMenu;
  };

  const modAddMenuItems = (template, window) => {
    if (!window || window.isDestroyed()) {
      return;
    }
    const addMenu = modCreateSubmenu(window);
    addMenu(template, window);
  };
  globalThis.__ymModAddMenuItems = modAddMenuItems;

  const modJsonResponse = (payload, status = 200) => new Response(JSON.stringify(payload), {
    status,
    headers: {
      ...MOD_CORS_HEADERS,
      "Content-Type": "application/json; charset=utf-8"
    }
  });

  const modHandleApi = (request, parsed) => {
    if (request.method === "OPTIONS") {
      return new Response(null, { status: 204, headers: MOD_CORS_HEADERS });
    }
    if (parsed.pathname === "/state") {
      return modJsonResponse(modGetState());
    }
    if (parsed.pathname !== "/action") {
      return modJsonResponse({ error: "not found" }, 404);
    }
    const type = parsed.searchParams.get("type") || "";
    const target = modGetMainWindow();
    if (type === "set") {
      const key = parsed.searchParams.get("key") || "";
      if (!MOD_ALLOWED_KEYS.has(key)) {
        return modJsonResponse({ error: "bad key" }, 400);
      }
      const raw = parsed.searchParams.get("value");
      let value;
      if (MOD_BOOL_KEYS.includes(key)) {
        value = raw === "1" || raw === "true";
      } else if (MOD_NUM_KEYS.includes(key)) {
        value = Number(raw);
      } else {
        value = String(raw == null ? "" : raw);
      }
      if (key === "background" && value !== "" && !modResolveBackground(value)) {
        return modJsonResponse(modGetState());
      }
      modUpdateConfig({ [key]: value }, target);
      return modJsonResponse(modGetState());
    }
    if (type === "refresh") {
      return modJsonResponse(modGetState());
    }
    if (type === "reload") {
      modReloadConfig(target);
      return modJsonResponse(modGetState());
    }
    if (type === "openBg") {
      modEnsureDirs();
      modElectron.shell.openPath(MOD_BG_DIR);
      return modJsonResponse(modGetState());
    }
    if (type === "openMod") {
      modEnsureDirs();
      modElectron.shell.openPath(MOD_DIR);
      return modJsonResponse(modGetState());
    }
    return modJsonResponse({ error: "bad action" }, 400);
  };

  const modSetupProtocol = () => {
    try {
      modElectron.session.defaultSession.protocol.handle(MOD_SCHEME, async (request) => {
        try {
          const parsed = new URL(request.url);
          if (parsed.hostname === "api") {
            return modHandleApi(request, parsed);
          }
          if (parsed.hostname !== "bg") {
            return new Response("Not found", { status: 404 });
          }
          const name = decodeURIComponent(parsed.pathname.replace(/^\/+/, ""));
          const resolved = modResolveBackground(name);
          if (!resolved) {
            return new Response("Not found", { status: 404 });
          }
          const data = await modFs.promises.readFile(resolved.fullPath);
          return new Response(data, {
            status: 200,
            headers: {
              "Content-Type": MOD_IMAGE_TYPES[modPath.extname(name).toLowerCase()] || "application/octet-stream",
              "Cache-Control": "no-cache",
              "Access-Control-Allow-Origin": "*"
            }
          });
        } catch (error) {
          modLog("protocol req: " + error.message);
          return new Response("Not found", { status: 404 });
        }
      });
    } catch (error) {
      modLog("protocol: " + error.message);
    }
  };

  modLoadConfig();
  modApplyStartupRandom();
  if (modElectron.app.isReady()) {
    modSetupProtocol();
  } else {
    modElectron.app.whenReady().then(modSetupProtocol).catch((error) => modLog("ready: " + error.message));
  }

  modElectron.app.on("browser-window-created", (event, window) => {
    if (!window || window.isDestroyed()) {
      return;
    }
    if (!modWindowStates.has(window)) {
      modWindowStates.set(window, { cssKey: null, chain: Promise.resolve() });
    }
    const webContents = window.webContents;
    webContents.on("dom-ready", () => {
      modApply(window).then(() => {
        modInjectUi(window);
      });
    });
    webContents.on("did-start-navigation", (navigationEvent, url, isInPlace, isMainFrame) => {
      if (isMainFrame && !isInPlace) {
        const state = modWindowStates.get(window);
        if (state) {
          state.cssKey = null;
        }
      }
    });
    window.on("closed", () => {
      const state = modWindowStates.get(window);
      if (state) {
        state.cssKey = null;
      }
    });
  });
})();
/* YM-MOD END */
