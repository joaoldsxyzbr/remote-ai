import type { AppSummary, CommandStatus } from "./types";

export const maxFileBytes = 1048576;
export const maxTransportBytes = 6 * maxFileBytes + 65536;

export function isValidRequestId(value: unknown): value is string {
  return typeof value === "string" && /^[A-Za-z0-9-]{1,128}$/.test(value);
}

export function isValidAppId(value: unknown): value is string {
  return typeof value === "string" && /^[a-z0-9][a-z0-9-]{0,63}$/.test(value);
}

export function isValidArguments(value: unknown): value is string[] {
  return Array.isArray(value) && value.length <= 32 && value.every(argument =>
    typeof argument === "string" && argument.length <= maxFileBytes && !argument.includes("\0")
  );
}

export function isValidStatus(value: unknown): value is CommandStatus {
  return value === "pending" || value === "succeeded" || value === "denied" || value === "failed";
}

export function parseAppSummaries(value: unknown): AppSummary[] | null {
  if (!Array.isArray(value) || value.length > 100) {
    return null;
  }
  const apps: AppSummary[] = [];
  for (const item of value) {
    if (!item || typeof item !== "object") {
      return null;
    }
    const candidate = item as Record<string, unknown>;
    if (!isValidAppId(candidate.id) || typeof candidate.name !== "string" ||
        candidate.name.length === 0 || candidate.name.length > 200 ||
        typeof candidate.requiresApproval !== "boolean") {
      return null;
    }
    apps.push({ id: candidate.id, name: candidate.name, requiresApproval: candidate.requiresApproval });
  }
  return apps;
}

export function isValidOperation(value: unknown): value is string {
  return typeof value === "string" && /^[a-z0-9][a-z0-9_]{0,63}$/.test(value);
}

export function isValidOperations(value: unknown): value is string[] {
  return Array.isArray(value) && value.length <= 50 && value.every(isValidOperation);
}

export function isValidFileRoots(value: unknown): value is string[] {
  return Array.isArray(value) && value.length <= 20 && value.every(root =>
    typeof root === "string" && root.length > 0 && root.length <= 1024 && !root.includes("\0")
  );
}

export function isRateLimited(timestamps: number[], now: number, limit = 30, windowMs = 60000): boolean {
  return timestamps.filter(timestamp => now - timestamp < windowMs).length >= limit;
}

export function toolText(value: unknown, isError = false) {
  return {
    content: [{ type: "text" as const, text: JSON.stringify(value) ?? "null" }],
    isError
  };
}
