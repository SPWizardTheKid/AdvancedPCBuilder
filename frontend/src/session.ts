import type { LoginResponse } from "./api";

// The login answer is kept in sessionStorage: it survives a page reload but not closing the tab.
// The server keeps no session at all; the token itself says who the user is (stateless API).

const KEY = "advancedpcbuilder.session";

/** The saved login of this tab, or null if there is none or its token has expired. */
export function loadSession(): LoginResponse | null {
  const text = sessionStorage.getItem(KEY);
  if (text === null) return null;
  const session = JSON.parse(text) as LoginResponse;
  return new Date(session.expiresAt) > new Date() ? session : null;
}

export function saveSession(session: LoginResponse): void {
  sessionStorage.setItem(KEY, JSON.stringify(session));
}

export function clearSession(): void {
  sessionStorage.removeItem(KEY);
}
