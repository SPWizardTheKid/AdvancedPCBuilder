import { useEffect, useState } from "react";
import type { ApiResult, BuildRequest, CheckResponse, Component, ComponentType, SavedBuild, Send } from "./api";
import { TECHSHOP_PRESETS, toRequest, type BuildForm } from "./buildForm";
import { IssuesTable, ProblemView, ResponseInfo, StatusBadge } from "./ReportView";

/** The saved build that is open in the form (Save then updates it instead of creating a new one). */
export interface OpenedBuild {
  id: string;
  name: string;
}

interface Props {
  send: Send;
  tenantId: string;
  form: BuildForm;
  onFormChange: (form: BuildForm) => void;
  openedBuild: OpenedBuild | null;
  onOpenedBuildChange: (build: OpenedBuild | null) => void;
}

/** The last check: what was sent and what came back (shown in the result panel). */
interface CheckOutcome {
  request: BuildRequest;
  result: ApiResult<CheckResponse>;
}

/**
 * The core scenario: choose components from the tenant's catalog, press Check, see the report of
 * POST /api/compatibility/check. All rules run on the server; this page only collects the IDs.
 */
export function CheckPage({ send, tenantId, form, onFormChange, openedBuild, onOpenedBuildChange }: Props) {
  const [catalog, setCatalog] = useState<Component[] | null>(null);
  const [catalogFailure, setCatalogFailure] = useState<ApiResult<Component[]> | null>(null);
  const [outcome, setOutcome] = useState<CheckOutcome | null>(null);
  const [checking, setChecking] = useState(false);

  // The catalog of the logged-in user's tenant: one request, then grouped by type for the component cards.
  useEffect(() => {
    send<Component[]>("GET", "/api/components").then((result) => {
      if (result.ok) setCatalog(result.data);
      else setCatalogFailure(result);
    });
  }, [send]);

  if (catalogFailure && !catalogFailure.ok) {
    return (
      <main>
        <section>
          <ProblemView status={catalogFailure.status} problem={catalogFailure.problem} />
        </section>
      </main>
    );
  }
  if (catalog === null) {
    return <main><p className="muted">Loading the catalog…</p></main>;
  }

  const ofType = (type: ComponentType) => catalog.filter((component) => component.type === type);
  const update = (changes: Partial<BuildForm>) => onFormChange({ ...form, ...changes });

  async function check(formToCheck: BuildForm) {
    const request = toRequest(formToCheck);
    setChecking(true);
    const result = await send<CheckResponse>("POST", "/api/compatibility/check", request);
    setChecking(false);
    setOutcome({ request, result });
  }

  function applyPreset(preset: BuildForm) {
    onFormChange(preset);
    onOpenedBuildChange(null);
    void check(preset);
  }

  return (
    <main className="two-columns">
      <section>
        <h2>Build</h2>

        <ComponentCards name="cpu" label="CPU *" value={form.cpuId} options={ofType("Cpu")}
          onChange={(cpuId) => update({ cpuId })} />
        <ComponentCards name="motherboard" label="Motherboard *" value={form.motherboardId} options={ofType("Motherboard")}
          onChange={(motherboardId) => update({ motherboardId })} />

        <ComponentCards name="ram" label="RAM *" value={form.ramId} options={ofType("Ram")}
          onChange={(ramId) => update({ ramId })} />
        <div className="row">
          <label htmlFor="ramQuantity">Number of RAM modules</label>
          <input id="ramQuantity" type="number" min={1} value={form.ramQuantity}
            onChange={(e) => update({ ramQuantity: Number(e.target.value) })} />
        </div>

        <ComponentCards name="gpu" label="GPU (optional)" optional value={form.gpuId} options={ofType("Gpu")}
          onChange={(gpuId) => update({ gpuId })} />
        <ComponentCards name="cooler" label="CPU cooler (optional)" optional value={form.cpuCoolerId} options={ofType("Cooler")}
          onChange={(cpuCoolerId) => update({ cpuCoolerId })} />
        <ComponentCards name="case" label="Case *" value={form.caseId} options={ofType("Case")}
          onChange={(caseId) => update({ caseId })} />
        <ComponentCards name="psu" label="PSU *" value={form.psuId} options={ofType("Psu")}
          onChange={(psuId) => update({ psuId })} />

        <label>Storage (number of drives, 0 = not used)</label>
        {ofType("Storage").map((drive) => (
          <div className="row storage-item" key={drive.id}>
            <span>{optionText(drive)}</span>
            <input type="number" min={0} value={form.storage[drive.id] ?? 0} aria-label={drive.name}
              onChange={(e) => update({ storage: { ...form.storage, [drive.id]: Number(e.target.value) } })} />
          </div>
        ))}

        <label htmlFor="caseFans">Case fans (0–10)</label>
        <input id="caseFans" type="number" min={0} max={10} value={form.caseFans}
          onChange={(e) => update({ caseFans: Number(e.target.value) })} />

        <div className="buttons">
          <button className="primary" onClick={() => check(form)} disabled={checking}>
            Check
          </button>
          {tenantId === "techshop" && (
            <>
              <span className="muted">Scenarios:</span>
              {Object.entries(TECHSHOP_PRESETS).map(([name, preset]) => (
                <button key={name} onClick={() => applyPreset(preset)} disabled={checking}>
                  {name}
                </button>
              ))}
            </>
          )}
        </div>
        <p className="muted">* required. Prices are this shop's prices.</p>

        <SaveBuild send={send} form={form} openedBuild={openedBuild} onOpenedBuildChange={onOpenedBuildChange} />
      </section>

      <section className="result-panel">
        <h2>Result</h2>
        {outcome === null ? (
          <p className="muted">Choose components and press "Check".</p>
        ) : (
          <CheckResultView outcome={outcome} />
        )}
      </section>
    </main>
  );
}

/** "Name (id) — 199 €": the ID is shown because it encodes the important numbers (e.g. ts-gpu-250-280). */
function optionText(component: Component): string {
  return `${component.name} (${component.id}) — ${component.priceEur} €`;
}

interface ComponentCardsProps {
  /** Name of the radio group, e.g. "cpu" (one group per component type). */
  name: string;
  label: string;
  optional?: boolean;
  value: string;
  options: Component[];
  onChange: (id: string) => void;
}

/**
 * One component type as a group of cards. Each card is a radio button (so the keyboard works as usual).
 * The first card means "nothing": "None" for optional parts, "Not selected" for required parts — choosing it
 * and pressing Check shows the server's 400 answer.
 */
function ComponentCards({ name, label, optional = false, value, options, onChange }: ComponentCardsProps) {
  return (
    <fieldset className="cards">
      <legend>{label}</legend>
      <div className="card-grid">
        <label className={value === "" ? "card-option empty selected" : "card-option empty"}>
          <input type="radio" name={name} value="" checked={value === ""} onChange={() => onChange("")} />
          <span className="card-name">{optional ? "None" : "Not selected"}</span>
        </label>
        {options.map((component) => (
          <label key={component.id} className={value === component.id ? "card-option selected" : "card-option"}>
            <input type="radio" name={name} value={component.id} checked={value === component.id}
              onChange={() => onChange(component.id)} />
            <span className="card-name">{component.name}</span>
            <span className="card-id">{component.id}</span>
            <span className="card-price">{component.priceEur} €</span>
          </label>
        ))}
      </div>
    </fieldset>
  );
}

/** 200: status, required PSU, total price, issues. 400/401/…: the problem. Plus the raw JSON for the demo. */
function CheckResultView({ outcome }: { outcome: CheckOutcome }) {
  const { request, result } = outcome;
  return (
    <>
      {result.ok ? (
        <>
          <div className="summary">
            <StatusBadge status={result.data.status} />
            <span>Required PSU: {result.data.requiredPsuWatts} W</span>
            <span>Total price: {result.data.totalPriceEur} €</span>
            <ResponseInfo elapsedMs={result.elapsedMs} instanceId={result.instanceId} />
          </div>
          <IssuesTable issues={result.data.issues} />
        </>
      ) : (
        <>
          <ProblemView status={result.status} problem={result.problem} />
          <ResponseInfo elapsedMs={result.elapsedMs} instanceId={result.instanceId} />
        </>
      )}
      <details>
        <summary>Raw request / response JSON</summary>
        <pre>Request:{"\n" + JSON.stringify(request, null, 2)}</pre>
        <pre>Response:{"\n" + JSON.stringify(result.ok ? result.data : result.problem, null, 2)}</pre>
      </details>
    </>
  );
}

interface SaveBuildProps {
  send: Send;
  form: BuildForm;
  openedBuild: OpenedBuild | null;
  onOpenedBuildChange: (build: OpenedBuild | null) => void;
}

/**
 * Saves the form as a build of this tenant (POST /api/builds), or, when a saved build is open,
 * replaces it (PUT /api/builds/{id}). The server checks the build again and stores its report.
 */
function SaveBuild({ send, form, openedBuild, onOpenedBuildChange }: SaveBuildProps) {
  const [name, setName] = useState(openedBuild?.name ?? "");
  const [result, setResult] = useState<ApiResult<SavedBuild> | null>(null);

  async function save(asNew: boolean) {
    const body = { name, request: toRequest(form) };
    const saved = asNew || openedBuild === null
      ? await send<SavedBuild>("POST", "/api/builds", body)
      : await send<SavedBuild>("PUT", `/api/builds/${openedBuild.id}`, body);
    setResult(saved);
    if (saved.ok) onOpenedBuildChange({ id: saved.data.id, name: saved.data.name });
  }

  return (
    <div className="save-build">
      <h2>Save build</h2>
      {openedBuild && <p className="muted">Open saved build: {openedBuild.name}</p>}
      <label htmlFor="buildName">Name</label>
      <input id="buildName" value={name} onChange={(e) => setName(e.target.value)} />
      <div className="buttons">
        {openedBuild && <button onClick={() => save(false)}>Save changes</button>}
        <button onClick={() => save(true)}>Save as new build</button>
      </div>
      {result?.ok && (
        <p>
          Saved "{result.data.name}" — <StatusBadge status={result.data.report.status} />
        </p>
      )}
      {result && !result.ok && <ProblemView status={result.status} problem={result.problem} />}
    </div>
  );
}
