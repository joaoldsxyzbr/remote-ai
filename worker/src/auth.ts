import type { Env } from "./types";

const encoder = new TextEncoder();

export async function sha256Hex(value: string): Promise<string> {
  const digest = await crypto.subtle.digest("SHA-256", encoder.encode(value));
  return Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, "0")).join("");
}

export function constantTimeEqual(left: string, right: string): boolean {
  if (left.length !== right.length) {
    return false;
  }

  let difference = 0;
  for (let index = 0; index < left.length; index++) {
    difference |= left.charCodeAt(index) ^ right.charCodeAt(index);
  }
  return difference === 0;
}

export function parseBearer(header: string | null): string | null {
  if (!header) {
    return null;
  }
  const match = /^Bearer ([A-Za-z0-9._~-]{32,512})$/.exec(header);
  return match?.[1] ?? null;
}

export function isValidDeviceId(value: unknown): value is string {
  return typeof value === "string" && /^[a-z0-9][a-z0-9-]{0,63}$/.test(value);
}

function parseTokenMap(value: string | undefined): Record<string, string> {
  if (!value || value.length > 16384) {
    return {};
  }
  try {
    const parsed: unknown = JSON.parse(value);
    if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) {
      return {};
    }
    const entries = Object.entries(parsed);
    if (entries.length > 100) {
      return {};
    }
    return Object.fromEntries(entries.filter((entry): entry is [string, string] => typeof entry[1] === "string"));
  } catch {
    return {};
  }
}

export async function authenticateMcp(request: Request, env: Env): Promise<string | null> {
  const token = parseBearer(request.headers.get("Authorization"));
  if (!token) {
    return null;
  }
  const hash = await sha256Hex(token);
  for (const [expectedHash, deviceId] of Object.entries(parseTokenMap(env.MCP_TOKENS_JSON))) {
    if (constantTimeEqual(hash, expectedHash) && isValidDeviceId(deviceId)) {
      return deviceId;
    }
  }
  return null;
}

export async function authenticateDevice(request: Request, env: Env): Promise<string | null> {
  const deviceId = request.headers.get("X-RemoteAi-Device");
  const token = parseBearer(request.headers.get("Authorization"));
  if (!isValidDeviceId(deviceId) || !token) {
    return null;
  }
  const expectedHash = parseTokenMap(env.DEVICE_TOKENS_JSON)[deviceId];
  if (!expectedHash) {
    return null;
  }
  const hash = await sha256Hex(token);
  return constantTimeEqual(hash, expectedHash) ? deviceId : null;
}

export function unauthorized(): Response {
  return Response.json(
    { error: "Não autorizado" },
    { status: 401, headers: { "WWW-Authenticate": "Bearer" } }
  );
}
