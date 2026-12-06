// Light or dark colours. Only the look of this browser: nothing is sent to the server.
// The colours themselves are in styles.css (:root and :root[data-theme="dark"]).

export type Theme = "light" | "dark";

const KEY = "advancedpcbuilder.theme";

/** The user's last choice in this browser, otherwise the operating system's setting. */
export function loadTheme(): Theme {
  const saved = localStorage.getItem(KEY);
  if (saved === "light" || saved === "dark") return saved;
  return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
}

/** Switches the page's colours (data-theme on <html>) and remembers the choice. */
export function applyTheme(theme: Theme): void {
  document.documentElement.dataset.theme = theme;
  localStorage.setItem(KEY, theme);
}
