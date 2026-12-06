import type { CompatibilityStatus, Issue, Problem } from "./api";

// Small display pieces shared by the pages. They only show what the API answered.

/** "Approved" / "ApprovedWithWarnings" / "Rejected" as a coloured badge (colour classes in styles.css). */
export function StatusBadge({ status }: { status: CompatibilityStatus }) {
  return <span className={`badge ${status}`}>{status}</span>;
}

/** The issues of a report, or a line saying that every rule passed. */
export function IssuesTable({ issues }: { issues: Issue[] }) {
  if (issues.length === 0) {
    return <p>No issues — all rules passed.</p>;
  }
  return (
    <div className="table-wrap">
      <table>
        <thead>
          <tr>
            <th>Rule</th>
            <th>Severity</th>
            <th>Message</th>
          </tr>
        </thead>
        <tbody>
          {issues.map((issue, index) => (
            <tr key={index}>
              <td>{issue.rule}</td>
              <td className={`sev-${issue.severity}`}>{issue.severity}</td>
              <td>{issue.message}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** An error answer: HTTP status, title, detail and the invalid fields (400). status 0 = API not reachable. */
export function ProblemView({ status, problem }: { status: number; problem: Problem }) {
  return (
    <div>
      <div className="summary">
        <span className="badge Rejected">{status === 0 ? "No answer" : `HTTP ${status}`}</span>
        <span>{problem.title ?? "Request failed."}</span>
      </div>
      {problem.detail && <p>{problem.detail}</p>}
      {problem.errors && (
        <ul>
          {Object.entries(problem.errors).map(([field, messages]) => (
            <li key={field}>
              {field}: {messages.join(" ")}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

/** Round-trip time and the API instance that answered (shows statelessness with several instances). */
export function ResponseInfo({ elapsedMs, instanceId }: { elapsedMs: number; instanceId: string | null }) {
  return (
    <span className="muted">
      {elapsedMs} ms{instanceId && ` · instance ${instanceId}`}
    </span>
  );
}
