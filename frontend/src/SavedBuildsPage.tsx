import { useCallback, useEffect, useState } from "react";
import type { ApiResult, SavedBuild, Send } from "./api";
import { ProblemView, StatusBadge } from "./ReportView";

interface Props {
  send: Send;
  onOpen: (build: SavedBuild) => void;
}

/**
 * The tenant's saved builds (GET /api/builds): open one in the check form, or delete it.
 * "Open by ID" asks the server for any ID; another tenant's build gives 404, the same as an
 * ID that does not exist — the server decides, not this page.
 */
export function SavedBuildsPage({ send, onOpen }: Props) {
  const [builds, setBuilds] = useState<ApiResult<SavedBuild[]> | null>(null);
  const [failure, setFailure] = useState<ApiResult<unknown> | null>(null);
  const [buildId, setBuildId] = useState("");

  const load = useCallback(async () => {
    setBuilds(await send<SavedBuild[]>("GET", "/api/builds"));
  }, [send]);

  useEffect(() => {
    void load();
  }, [load]);

  async function remove(build: SavedBuild) {
    if (!window.confirm(`Delete the saved build "${build.name}"?`)) return;
    const result = await send<null>("DELETE", `/api/builds/${build.id}`);
    setFailure(result.ok ? null : result);
    await load();
  }

  async function openById() {
    const result = await send<SavedBuild>("GET", `/api/builds/${encodeURIComponent(buildId.trim())}`);
    if (result.ok) onOpen(result.data);
    else setFailure(result);
  }

  return (
    <main>
      <section>
        <h2>Saved builds</h2>
        {builds === null && <p className="muted">Loading…</p>}
        {builds && !builds.ok && <ProblemView status={builds.status} problem={builds.problem} />}
        {builds?.ok && builds.data.length === 0 && <p>No saved builds yet. Save one from the Check page.</p>}
        {builds?.ok && builds.data.length > 0 && (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Name</th>
                  <th>Status (last check)</th>
                  <th>Required PSU</th>
                  <th>Updated</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {builds.data.map((build) => (
                  <tr key={build.id}>
                    <td>
                      {build.name}
                      <div className="muted">{build.id}</div>
                    </td>
                    <td><StatusBadge status={build.report.status} /></td>
                    <td>{build.report.requiredPsuWatts} W</td>
                    <td>{new Date(build.updatedAt).toLocaleString()}</td>
                    <td className="actions">
                      <button onClick={() => onOpen(build)}>Open</button>
                      <button onClick={() => remove(build)}>Delete</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <h2>Open by ID</h2>
        <div className="row">
          <input value={buildId} onChange={(e) => setBuildId(e.target.value)} aria-label="Build ID"
            placeholder="e.g. 11111111-1111-1111-1111-111111111111" />
          <button onClick={openById} disabled={buildId.trim() === ""}>Open</button>
        </div>
        {failure && !failure.ok && <ProblemView status={failure.status} problem={failure.problem} />}
      </section>
    </main>
  );
}
