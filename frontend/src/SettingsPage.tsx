import { useEffect, useState } from "react";
import type { ApiResult, Role, Send, TenantSettings } from "./api";
import { ProblemView } from "./ReportView";

interface Props {
  send: Send;
  role: Role;
}

/**
 * The tenant's PSU policy (GET/PUT /api/tenant/settings). Everyone can read it; only an Admin may
 * change it. The form is shown to a Builder too on purpose: pressing Save shows the server's 403.
 */
export function SettingsPage({ send, role }: Props) {
  const [loaded, setLoaded] = useState<ApiResult<TenantSettings> | null>(null);
  const [margin, setMargin] = useState(0);
  const [headroom, setHeadroom] = useState(0);
  const [saved, setSaved] = useState<ApiResult<TenantSettings> | null>(null);

  useEffect(() => {
    send<TenantSettings>("GET", "/api/tenant/settings").then((result) => {
      setLoaded(result);
      if (result.ok) {
        setMargin(result.data.safetyMarginPercent);
        setHeadroom(result.data.warningHeadroomPercent);
      }
    });
  }, [send]);

  async function save() {
    const body: TenantSettings = { safetyMarginPercent: margin, warningHeadroomPercent: headroom };
    setSaved(await send<TenantSettings>("PUT", "/api/tenant/settings", body));
  }

  if (loaded === null) {
    return <main><p className="muted">Loading…</p></main>;
  }

  return (
    <main>
      <section className="narrow">
        <h2>PSU policy of this shop</h2>
        {!loaded.ok && <ProblemView status={loaded.status} problem={loaded.problem} />}
        <p className="muted">
          Required PSU power = ⌈estimated power × (100 + safety margin) / 100⌉. A build gets a warning when less
          than the warning headroom (% of the PSU) is left. Other shops are not affected.
        </p>

        <label htmlFor="margin">Safety margin, % (0–100)</label>
        <input id="margin" type="number" value={margin} onChange={(e) => setMargin(Number(e.target.value))} />

        <label htmlFor="headroom">Warning headroom, % (0–50)</label>
        <input id="headroom" type="number" value={headroom} onChange={(e) => setHeadroom(Number(e.target.value))} />

        <div className="buttons">
          <button className="primary" onClick={save}>Save</button>
        </div>
        {role !== "Admin" && (
          <p className="muted">You are logged in as a {role}: the server only lets an Admin change these settings.</p>
        )}

        {saved?.ok && <p className="notice">Saved. The next check of this shop uses the new values.</p>}
        {saved && !saved.ok && <ProblemView status={saved.status} problem={saved.problem} />}
      </section>
    </main>
  );
}
