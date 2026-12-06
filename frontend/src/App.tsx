import { useCallback, useEffect, useMemo, useState } from "react";
import { AiPage } from "./AiPage";
import { createSend, type BuildRequest, type LoginResponse, type SavedBuild } from "./api";
import { emptyForm, fromRequest, type BuildForm } from "./buildForm";
import { CheckPage, type OpenedBuild } from "./CheckPage";
import { LoginPage } from "./LoginPage";
import { SavedBuildsPage } from "./SavedBuildsPage";
import { SettingsPage } from "./SettingsPage";
import { clearSession, loadSession, saveSession } from "./session";
import { applyTheme, loadTheme, type Theme } from "./theme";

type Page = "check" | "builds" | "ai" | "settings";

/**
 * The whole app: the login page until someone logs in, then a header with four pages.
 * The check form lives here (not in CheckPage) so it survives switching pages and so a saved
 * build can be opened into it from the "Saved builds" and "AI generator" pages.
 */
export default function App() {
  const [session, setSession] = useState<LoginResponse | null>(loadSession);
  const [loginMessage, setLoginMessage] = useState<string | null>(null);
  const [page, setPage] = useState<Page>("check");
  const [form, setForm] = useState<BuildForm>(emptyForm);
  const [openedBuild, setOpenedBuild] = useState<OpenedBuild | null>(null);
  const [theme, setTheme] = useState<Theme>(loadTheme);

  // Light/dark colours for every page, the login page included.
  useEffect(() => applyTheme(theme), [theme]);

  function login(newSession: LoginResponse) {
    saveSession(newSession);
    setSession(newSession);
    setLoginMessage(null);
  }

  // Only setters inside, so one function for the whole lifetime of the app (useCallback with no dependencies).
  const logout = useCallback((message: string | null) => {
    clearSession();
    setSession(null);
    setLoginMessage(message);
    setPage("check");
    setForm(emptyForm);
    setOpenedBuild(null);
  }, []);

  // A new Send function only when the token changes, so pages do not reload their data on every render.
  const send = useMemo(
    () => (session === null ? null : createSend(session.token, () => logout("Your login has expired. Please log in again."))),
    [session, logout],
  );

  if (session === null || send === null) {
    return <LoginPage onLogin={login} message={loginMessage} />;
  }

  function openBuild(build: SavedBuild) {
    setForm(fromRequest(build.request));
    setOpenedBuild({ id: build.id, name: build.name });
    setPage("check");
  }

  /** A build proposed by the AI generator: into the form as a new, unsaved build. */
  function openGenerated(build: BuildRequest) {
    setForm(fromRequest(build));
    setOpenedBuild(null);
    setPage("check");
  }

  const tabs: { page: Page; title: string }[] = [
    { page: "check", title: "Check" },
    { page: "builds", title: "Saved builds" },
    { page: "ai", title: "AI generator" },
    { page: "settings", title: "Settings" },
  ];

  return (
    <>
      <header>
        <h1>AdvancedPCBuilder</h1>
        <nav>
          {tabs.map((tab) => (
            <button key={tab.page} className={page === tab.page ? "tab active" : "tab"} onClick={() => setPage(tab.page)}>
              {tab.title}
            </button>
          ))}
        </nav>
        <span className="user">
          {session.userName} · tenant <strong>{session.tenantId}</strong> · {session.role}
        </span>
        <button onClick={() => setTheme(theme === "dark" ? "light" : "dark")}>
          {theme === "dark" ? "Light mode" : "Dark mode"}
        </button>
        <button onClick={() => logout(null)}>Log out</button>
        <a href="/scalar" target="_blank" rel="noreferrer">
          API reference
        </a>
      </header>

      {page === "check" && (
        <CheckPage
          send={send}
          tenantId={session.tenantId}
          form={form}
          onFormChange={setForm}
          openedBuild={openedBuild}
          onOpenedBuildChange={setOpenedBuild}
        />
      )}
      {page === "builds" && <SavedBuildsPage send={send} onOpen={openBuild} />}
      {page === "ai" && <AiPage send={send} onOpen={openGenerated} />}
      {page === "settings" && <SettingsPage send={send} role={session.role} />}
    </>
  );
}
