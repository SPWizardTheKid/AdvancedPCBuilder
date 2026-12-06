import { useState } from "react";
import type { ApiResult, BuildRequest, GenerateBuildRequest, GenerateBuildResponse, Send } from "./api";
import { IssuesTable, ProblemView, ResponseInfo, StatusBadge } from "./ReportView";

interface Props {
  send: Send;
  /** Opens the generated build in the check form (App switches to the Check page). */
  onOpen: (build: BuildRequest) => void;
}

/**
 * AI build generator (POST /api/ai/generate): purpose + budget in, a build out. The page only shows what the
 * server decided: the server asks the model, checks every answer with the engine and the budget, and returns
 * either an accepted build with its report or "Failed" with the reason for every attempt.
 */
export function AiPage({ send, onOpen }: Props) {
  const [purpose, setPurpose] = useState("");
  const [budget, setBudget] = useState(1500);
  const [running, setRunning] = useState(false);
  const [result, setResult] = useState<ApiResult<GenerateBuildResponse> | null>(null);

  async function generate() {
    setRunning(true);
    setResult(null);
    const body: GenerateBuildRequest = { purpose, budgetEur: budget };
    setResult(await send<GenerateBuildResponse>("POST", "/api/ai/generate", body));
    setRunning(false);
  }

  return (
    <main className="two-columns">
      <section>
        <h2>AI build generator</h2>
        <label htmlFor="purpose">What is the PC for?</label>
        <textarea id="purpose" rows={3} value={purpose} maxLength={500}
          placeholder="e.g. Gaming PC for 1440p, quiet, with 2 TB of storage"
          onChange={(e) => setPurpose(e.target.value)} />

        <label htmlFor="budget">Budget, € (total price)</label>
        <input id="budget" type="number" min={1} value={budget} onChange={(e) => setBudget(Number(e.target.value))} />

        <div className="buttons">
          <button className="primary" onClick={generate} disabled={running}>
            {running ? "Generating…" : "Generate"}
          </button>
        </div>
        <p className="muted">
          The AI model only proposes a build from this shop's catalog. The server checks every proposal with the
          same compatibility engine as the Check page and against the budget; a failed proposal is sent back to the
          model with the problems, up to 3 times. This can take up to a minute.
        </p>
      </section>

      <section className="result-panel">
        <h2>Result</h2>
        {result === null ? (
          <p className="muted">{running ? "Waiting for the model…" : "Describe the PC and press \"Generate\"."}</p>
        ) : result.ok ? (
          <GenerationView data={result.data} onOpen={onOpen} elapsedMs={result.elapsedMs} instanceId={result.instanceId} />
        ) : (
          <>
            <ProblemView status={result.status} problem={result.problem} />
            <ResponseInfo elapsedMs={result.elapsedMs} instanceId={result.instanceId} />
          </>
        )}
      </section>
    </main>
  );
}

interface GenerationViewProps {
  data: GenerateBuildResponse;
  onOpen: (build: BuildRequest) => void;
  elapsedMs: number;
  instanceId: string | null;
}

function GenerationView({ data, onOpen, elapsedMs, instanceId }: GenerationViewProps) {
  const { build, check } = data;
  return (
    <>
      <div className="summary">
        <span className={`badge ${data.status}`}>{data.status}</span>
        {check && (
          <>
            <StatusBadge status={check.status} />
            <span>Required PSU: {check.requiredPsuWatts} W</span>
            <span>Total price: {check.totalPriceEur} €</span>
          </>
        )}
        <ResponseInfo elapsedMs={elapsedMs} instanceId={instanceId} />
      </div>

      {data.explanation && (
        <p>
          <span className="muted">Model's explanation (its own words, not checked by the server):</span> {data.explanation}
        </p>
      )}

      {build && check && (
        <>
          <BuildParts build={build} />
          <h2>Compatibility report</h2>
          <IssuesTable issues={check.issues} />
          <div className="buttons">
            <button className="primary" onClick={() => onOpen(build)}>Open in the check form</button>
          </div>
        </>
      )}
      {data.status === "Failed" && (
        <p>No proposal of the model passed the checks, so no build is shown. The reasons are below.</p>
      )}

      <h2>Model answers</h2>
      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>#</th>
              <th>Outcome</th>
              <th>Problems found by the server</th>
            </tr>
          </thead>
          <tbody>
            {data.attempts.map((attempt) => (
              <tr key={attempt.number}>
                <td>{attempt.number}</td>
                <td className={attempt.outcome === "Accepted" ? "outcome-ok" : "outcome-bad"}>{attempt.outcome}</td>
                <td>
                  {attempt.problems.length === 0 ? "—" : (
                    <ul className="problems">
                      {attempt.problems.map((problem, index) => <li key={index}>{problem}</li>)}
                    </ul>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <details>
        <summary>Raw model answers</summary>
        {data.attempts.map((attempt) => (
          <pre key={attempt.number}>#{attempt.number}:{"\n" + attempt.answer}</pre>
        ))}
      </details>
    </>
  );
}

/** The parts of the build as component IDs (the IDs encode the important numbers, e.g. ts-gpu-250-280). */
function BuildParts({ build }: { build: BuildRequest }) {
  const rows: [string, string | null][] = [
    ["CPU", build.cpuId],
    ["Motherboard", build.motherboardId],
    ["RAM", build.ram && `${build.ram.id} × ${build.ram.quantity}`],
    ["GPU", build.gpuId],
    ["CPU cooler", build.cpuCoolerId],
    ["Case", build.caseId],
    ["PSU", build.psuId],
    ["Storage", build.storage.map((item) => `${item.id} × ${item.quantity}`).join(", ") || null],
    ["Case fans", String(build.caseFans)],
  ];
  return (
    <div className="table-wrap">
      <table>
        <tbody>
          {rows.map(([part, value]) => (
            <tr key={part}>
              <th>{part}</th>
              <td>{value ?? "—"}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
