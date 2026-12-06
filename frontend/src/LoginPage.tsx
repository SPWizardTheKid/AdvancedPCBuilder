import { useState, type FormEvent } from "react";
import { apiRequest, type ApiResult, type LoginResponse } from "./api";
import { ProblemView } from "./ReportView";

/**
 * The four seeded demo users and their public demo password (README, DECISIONS D15). Clicking one fills in
 * both fields; the server still checks the password. If DEMO_PASSWORD was changed in .env, type the real one.
 */
const DEMO_USERS = ["builder@techshop", "admin@techshop", "builder@pcmeistrai", "admin@pcmeistrai"];
const DEMO_PASSWORD = "Demo123!";

interface Props {
  onLogin: (session: LoginResponse) => void;
  /** Shown above the form, e.g. "Your login has expired". */
  message: string | null;
}

/** POST /api/auth/login. The answer (token, tenant, role) becomes the session of this browser tab. */
export function LoginPage({ onLogin, message }: Props) {
  const [userName, setUserName] = useState("");
  const [password, setPassword] = useState("");
  const [failure, setFailure] = useState<ApiResult<LoginResponse> | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();   // stay on the page instead of the browser's own form submit
    setBusy(true);
    const result = await apiRequest<LoginResponse>("POST", "/api/auth/login", null, { userName, password });
    setBusy(false);
    if (result.ok) {
      onLogin(result.data);
    } else {
      setFailure(result);
    }
  }

  return (
    <main className="login">
      <section>
        <h1>AdvancedPCBuilder</h1>
        <p className="muted">PC component compatibility check. Log in to continue.</p>
        {message && <p className="notice">{message}</p>}

        <form onSubmit={submit}>
          <label htmlFor="userName">User name</label>
          <input id="userName" value={userName} onChange={(e) => setUserName(e.target.value)} autoComplete="username" />

          <label htmlFor="password">Password</label>
          <input
            id="password"
            type="password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            autoComplete="current-password"
          />

          <div className="buttons">
            <button className="primary" type="submit" disabled={busy}>
              Log in
            </button>
          </div>
        </form>

        {failure && !failure.ok && <ProblemView status={failure.status} problem={failure.problem} />}

        <p className="muted">Demo users (click to fill in, then Log in):</p>
        <div className="buttons">
          {DEMO_USERS.map((name) => (
            <button key={name} type="button" onClick={() => { setUserName(name); setPassword(DEMO_PASSWORD); }}>
              {name}
            </button>
          ))}
        </div>
      </section>
    </main>
  );
}
