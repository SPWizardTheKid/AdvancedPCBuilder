import type { BuildRequest } from "./api";

/**
 * What the check form holds. Dropdowns use "" for "nothing selected"; toRequest turns that into
 * null, so the API sees a really missing component and answers 400 for a required one.
 */
export interface BuildForm {
  cpuId: string;
  motherboardId: string;
  ramId: string;
  ramQuantity: number;
  gpuId: string;
  cpuCoolerId: string;
  caseId: string;
  psuId: string;
  /** Storage component ID → number of drives (missing or 0 = not used). */
  storage: Record<string, number>;
  caseFans: number;
}

export const emptyForm: BuildForm = {
  cpuId: "",
  motherboardId: "",
  ramId: "",
  ramQuantity: 2,
  gpuId: "",
  cpuCoolerId: "",
  caseId: "",
  psuId: "",
  storage: {},
  caseFans: 0,
};

/** Form → request body, exactly as POST /api/compatibility/check expects it. */
export function toRequest(form: BuildForm): BuildRequest {
  const orNull = (id: string) => (id === "" ? null : id);
  return {
    cpuId: orNull(form.cpuId),
    motherboardId: orNull(form.motherboardId),
    ram: form.ramId === "" ? null : { id: form.ramId, quantity: form.ramQuantity },
    gpuId: orNull(form.gpuId),
    cpuCoolerId: orNull(form.cpuCoolerId),
    caseId: orNull(form.caseId),
    psuId: orNull(form.psuId),
    storage: Object.entries(form.storage)
      .filter(([, quantity]) => quantity > 0)
      .map(([id, quantity]) => ({ id, quantity })),
    caseFans: form.caseFans,
  };
}

/** Request of a saved build → form (to open the build in the check form). */
export function fromRequest(request: BuildRequest): BuildForm {
  const storage: Record<string, number> = {};
  for (const item of request.storage) {
    if (item.id !== null) storage[item.id] = item.quantity;
  }
  return {
    cpuId: request.cpuId ?? "",
    motherboardId: request.motherboardId ?? "",
    ramId: request.ram?.id ?? "",
    ramQuantity: request.ram?.quantity ?? 2,
    gpuId: request.gpuId ?? "",
    cpuCoolerId: request.cpuCoolerId ?? "",
    caseId: request.caseId ?? "",
    psuId: request.psuId ?? "",
    storage,
    caseFans: request.caseFans,
  };
}

/**
 * Demo scenarios of the Stage 1 design (spec §3.5) with techshop component IDs, plus "R9 demo" (Stage 3):
 * S1 with the 425 W 16-pin GPU on the 600 W PSU (2 × 8-pin) → Rejected by R5 and R9.
 */
export const TECHSHOP_PRESETS: Record<string, BuildForm> = {
  S1: {
    cpuId: "ts-cpu-65-am5", motherboardId: "ts-mb-matx-am5", ramId: "ts-ram-ddr5-34", ramQuantity: 2,
    gpuId: "ts-gpu-200-270", cpuCoolerId: "ts-cool-air-155", caseId: "ts-case-mid-360", psuId: "ts-psu-600",
    storage: { "ts-ssd-m2-1tb": 1 }, caseFans: 3,
  },
  S7: {
    cpuId: "ts-cpu-170-am5", motherboardId: "ts-mb-atx-am5", ramId: "ts-ram-ddr5-34", ramQuantity: 2,
    gpuId: "ts-gpu-250-280", cpuCoolerId: "ts-cool-air-170", caseId: "ts-case-mid-360", psuId: "ts-psu-450",
    storage: { "ts-ssd-m2-1tb": 1 }, caseFans: 2,
  },
  "S7 fixed": {
    cpuId: "ts-cpu-170-am5", motherboardId: "ts-mb-atx-am5", ramId: "ts-ram-ddr5-34", ramQuantity: 2,
    gpuId: "ts-gpu-250-280", cpuCoolerId: "ts-cool-air-155-dual", caseId: "ts-case-mid-360", psuId: "ts-psu-750",
    storage: { "ts-ssd-m2-1tb": 1 }, caseFans: 2,
  },
  "R9 demo": {
    cpuId: "ts-cpu-65-am5", motherboardId: "ts-mb-matx-am5", ramId: "ts-ram-ddr5-34", ramQuantity: 2,
    gpuId: "ts-gpu-425-300", cpuCoolerId: "ts-cool-air-155", caseId: "ts-case-mid-360", psuId: "ts-psu-600",
    storage: { "ts-ssd-m2-1tb": 1 }, caseFans: 3,
  },
};
