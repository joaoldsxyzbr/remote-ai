export interface DeviceLimits {
  maxRequests: number;
  maxPending: number;
  maxPayloadBytes: number;
  requestTtlMs: number;
  cleanupIntervalMs: number;
}

export const defaultDeviceLimits: DeviceLimits = {
  maxRequests: 256,
  maxPending: 32,
  maxPayloadBytes: 64 * 1048576,
  requestTtlMs: 86400000,
  cleanupIntervalMs: 900000
};

const ranges = {
  maxRequests: [1, 4096],
  maxPending: [1, 256],
  maxPayloadBytes: [1024, 1073741824],
  requestTtlMs: [1000, 86400000],
  cleanupIntervalMs: [1000, 3600000]
} as const;

export function parseDeviceLimits(value: string | undefined): DeviceLimits {
  if (!value) {
    return { ...defaultDeviceLimits };
  }
  try {
    const parsed: unknown = JSON.parse(value);
    if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) {
      return { ...defaultDeviceLimits };
    }
    const candidate = parsed as Record<string, unknown>;
    const limits = { ...defaultDeviceLimits };
    for (const key of Object.keys(ranges) as (keyof DeviceLimits)[]) {
      const input = candidate[key];
      if (input === undefined) {
        continue;
      }
      const [minimum, maximum] = ranges[key];
      if (typeof input !== "number" || !Number.isInteger(input) || input < minimum || input > maximum) {
        return { ...defaultDeviceLimits };
      }
      limits[key] = input;
    }
    if (limits.maxPending > limits.maxRequests) {
      return { ...defaultDeviceLimits };
    }
    return limits;
  } catch {
    return { ...defaultDeviceLimits };
  }
}
