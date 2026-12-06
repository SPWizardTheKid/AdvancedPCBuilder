// Load test of the main quality attribute (spec §4, performance):
//   500 concurrent compatibility checks, each a random VALID build of 8–10 components from a random tenant.
//   Pass: p95 of the check requests < 200 ms AND 0 % failed requests.
//
// Run through Docker (no k6 install needed); perf/run-perf.ps1 runs it with the cache off and on:
//   docker compose --profile perf run --rm k6 run /perf/check-load.js
// Settings (environment variables): BASE_URL, DEMO_PASSWORD, VUS (default 500), DURATION (default 60s).
import http from 'k6/http';
import { check, sleep } from 'k6';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080';
const PASSWORD = __ENV.DEMO_PASSWORD || 'Demo123!';
const VUS = Number(__ENV.VUS || 500);
const DURATION = __ENV.DURATION || '60s';
const TENANTS = ['techshop', 'pcmeistrai'];
const WARMUP_CHECKS_PER_TENANT = 50;

export const options = {
  scenarios: {
    // 500 virtual users, each sends its next check as soon as the previous answer arrives (no pause),
    // so 500 check requests are in progress at the same time during the whole run.
    checks: { executor: 'constant-vus', vus: VUS, duration: DURATION },
  },
  thresholds: {
    // Only the measured check requests (tag name=check), not the logins and the warm-up in setup().
    'http_req_duration{name:check}': ['p(95)<200'],
    'http_req_failed{name:check}': ['rate==0'],
    checks: ['rate==1'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

// Runs once before the load: wait for the API, log in one Builder per tenant, read each tenant's catalog
// (to build valid random requests), and warm up (JIT compilation, connection pools) with a few checks.
export function setup() {
  waitForApi();

  const tenants = TENANTS.map((tenantId) => {
    const login = http.post(`${BASE_URL}/api/auth/login`,
      JSON.stringify({ userName: `builder@${tenantId}`, password: PASSWORD }),
      { headers: { 'Content-Type': 'application/json' }, tags: { name: 'setup' } });
    if (login.status !== 200) {
      throw new Error(`Login of builder@${tenantId} failed with HTTP ${login.status}.`);
    }

    const token = login.json('token');
    const components = http.get(`${BASE_URL}/api/components`,
      { headers: authHeaders(token), tags: { name: 'setup' } }).json();

    // Component IDs grouped by type: { Cpu: [...], Motherboard: [...], ... }
    const ids = {};
    for (const component of components) {
      (ids[component.type] = ids[component.type] || []).push(component.id);
    }
    return { tenantId, token, ids };
  });

  for (const tenant of tenants) {
    for (let i = 0; i < WARMUP_CHECKS_PER_TENANT; i++) {
      sendCheck(tenant, 'warmup');
    }
  }

  return { tenants };
}

// One iteration = one check of a random build of a random tenant.
export default function (data) {
  const tenant = pick(data.tenants);
  const response = sendCheck(tenant, 'check');

  check(response, {
    'HTTP 200': (r) => r.status === 200,
    'report has a status': (r) => r.status === 200
      && ['Approved', 'ApprovedWithWarnings', 'Rejected'].includes(r.json('status')),
  });
}

function sendCheck(tenant, name) {
  return http.post(`${BASE_URL}/api/compatibility/check`, JSON.stringify(randomBuild(tenant.ids)),
    { headers: authHeaders(tenant.token), tags: { name } });
}

// 6 single parts (CPU, motherboard, GPU, cooler, case, PSU) + 1–2 RAM modules + 1–2 drives = 8–10 components.
// Every ID exists in the tenant's catalog with the right type, so the request is valid (HTTP 200); the result may
// still be Approved, ApprovedWithWarnings or Rejected — all three are normal answers.
function randomBuild(ids) {
  return {
    cpuId: pick(ids.Cpu),
    motherboardId: pick(ids.Motherboard),
    ram: { id: pick(ids.Ram), quantity: randomInt(1, 2) },
    gpuId: pick(ids.Gpu),
    cpuCoolerId: pick(ids.Cooler),
    caseId: pick(ids.Case),
    psuId: pick(ids.Psu),
    storage: Array.from({ length: randomInt(1, 2) }, () => ({ id: pick(ids.Storage), quantity: 1 })),
    caseFans: randomInt(0, 4),
  };
}

function waitForApi() {
  for (let attempt = 1; attempt <= 60; attempt++) {
    const health = http.get(`${BASE_URL}/health`, { tags: { name: 'setup' } });
    if (health.status === 200) {
      return;
    }
    sleep(1);
  }
  throw new Error(`The API at ${BASE_URL} did not become healthy within 60 s.`);
}

function authHeaders(token) {
  return { 'Content-Type': 'application/json', Authorization: `Bearer ${token}` };
}

function pick(list) {
  return list[Math.floor(Math.random() * list.length)];
}

function randomInt(min, max) {
  return min + Math.floor(Math.random() * (max - min + 1));
}
