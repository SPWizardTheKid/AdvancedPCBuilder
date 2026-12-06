// Talking to the API: the JSON shapes it sends and receives, and one function that sends a request.
// The frontend never decides compatibility itself; it only shows what the server answers.

// ---- JSON shapes (mirror src/AdvancedPCBuilder.Api/Contracts; enums arrive as strings) ----

export type Role = "Admin" | "Builder";
export type ComponentType = "Cpu" | "Motherboard" | "Ram" | "Gpu" | "Cooler" | "Case" | "Psu" | "Storage";
export type CompatibilityStatus = "Approved" | "ApprovedWithWarnings" | "Rejected";
export type Severity = "Warning" | "Error";

/** POST /api/auth/login answer. Kept in sessionStorage as the "session" of this browser tab. */
export interface LoginResponse {
  token: string;
  expiresAt: string;
  userName: string;
  tenantId: string;
  role: Role;
}

/** One component of the caller's tenant catalog, with this tenant's price. */
export interface Component {
  id: string;
  name: string;
  type: ComponentType;
  priceEur: number;
  specs: Record<string, unknown>;
}

export interface ComponentQuantity {
  id: string | null;
  quantity: number;
}

/** Body of POST /api/compatibility/check (and "request" of a saved build). null = not selected. */
export interface BuildRequest {
  cpuId: string | null;
  motherboardId: string | null;
  ram: ComponentQuantity | null;
  gpuId: string | null;
  cpuCoolerId: string | null;
  caseId: string | null;
  psuId: string | null;
  storage: ComponentQuantity[];
  caseFans: number;
}

export interface Issue {
  rule: string;
  severity: Severity;
  message: string;
  actual: number | null;
  limit: number | null;
  difference: number | null;
}

export interface CompatibilityReport {
  status: CompatibilityStatus;
  requiredPsuWatts: number;
  issues: Issue[];
}

/** POST /api/compatibility/check answer: the report plus the build's price with this tenant's prices. */
export interface CheckResponse extends CompatibilityReport {
  totalPriceEur: number;
}

export interface SavedBuild {
  id: string;
  name: string;
  request: BuildRequest;
  report: CompatibilityReport;
  updatedAt: string;
}

export interface TenantSettings {
  safetyMarginPercent: number;
  warningHeadroomPercent: number;
}

/** Body of POST /api/ai/generate. */
export interface GenerateBuildRequest {
  purpose: string;
  budgetEur: number;
}

export type GenerationStatus = "Accepted" | "Failed";
export type AttemptOutcome = "Accepted" | "InvalidFormat" | "InvalidComponents" | "Rejected" | "OverBudget";

/** One answer of the AI model and why the server did or did not accept it. */
export interface GenerationAttempt {
  number: number;
  outcome: AttemptOutcome;
  problems: string[];
  answer: string;
  build: BuildRequest | null;
}

/**
 * POST /api/ai/generate answer. Accepted: the build and the engine's report of exactly that build.
 * Failed: no build; the attempts say why each answer was not accepted.
 */
export interface GenerateBuildResponse {
  status: GenerationStatus;
  build: BuildRequest | null;
  check: CheckResponse | null;
  explanation: string | null;
  attempts: GenerationAttempt[];
}

/** ProblemDetails (RFC 7807): the body of every 4xx/5xx answer. "errors" lists invalid fields (400). */
export interface Problem {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

// ---- Sending a request ----

/**
 * The outcome of one request: either the data (2xx) or the problem (anything else), always with
 * the HTTP status, the round-trip time and the API instance that answered (X-Instance-Id header).
 * status 0 = the API could not be reached at all.
 */
export type ApiResult<T> =
  | { ok: true; status: number; data: T; elapsedMs: number; instanceId: string | null }
  | { ok: false; status: number; problem: Problem; elapsedMs: number; instanceId: string | null };

/**
 * Sends one request to the API (same origin: nginx in Docker, the Vite proxy in development).
 * Never throws: network failures and error statuses come back as { ok: false }.
 * The data is trusted to have the type T; the API is the only source of it.
 */
export async function apiRequest<T>(
  method: string,
  path: string,
  token: string | null,
  body?: unknown,
): Promise<ApiResult<T>> {
  const headers: Record<string, string> = {};
  if (token !== null) headers["Authorization"] = `Bearer ${token}`;
  if (body !== undefined) headers["Content-Type"] = "application/json";

  const started = performance.now();
  let response: Response;
  let text: string;
  try {
    response = await fetch(path, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    text = await response.text();
  } catch {
    const elapsedMs = Math.round(performance.now() - started);
    return { ok: false, status: 0, problem: { title: "API not reachable." }, elapsedMs, instanceId: null };
  }
  const elapsedMs = Math.round(performance.now() - started);
  const instanceId = response.headers.get("X-Instance-Id");
  const json = parseJson(text);   // 204 No Content has an empty body

  if (response.ok) {
    return { ok: true, status: response.status, data: json as T, elapsedMs, instanceId };
  }
  const problem = (json as Problem | null) ?? { title: `HTTP ${response.status} ${response.statusText}` };
  return { ok: false, status: response.status, problem, elapsedMs, instanceId };
}

/** JSON text → value; empty or non-JSON text (e.g. an nginx error page) → null. */
function parseJson(text: string): unknown {
  if (text === "") return null;
  try {
    return JSON.parse(text);
  } catch {
    return null;
  }
}

/** apiRequest with the logged-in user's token already filled in. Every page receives one of these. */
export type Send = <T>(method: string, path: string, body?: unknown) => Promise<ApiResult<T>>;

/**
 * Creates the Send function for a token. A 401 answer means the token expired or is no longer
 * valid (e.g. the signing key changed): the user is logged out and has to log in again.
 */
export function createSend(token: string, onUnauthorized: () => void): Send {
  return async function send<T>(method: string, path: string, body?: unknown): Promise<ApiResult<T>> {
    const result = await apiRequest<T>(method, path, token, body);
    if (result.status === 401) onUnauthorized();
    return result;
  };
}
