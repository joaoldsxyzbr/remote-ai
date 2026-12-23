import { describe, expect, it } from "vitest";
import { defaultDeviceLimits, parseDeviceLimits } from "../src/limits";

describe("limites do dispositivo", () => {
  it("usa padrões seguros sem configuração", () => {
    expect(parseDeviceLimits(undefined)).toEqual(defaultDeviceLimits);
  });

  it("aceita limites válidos dentro dos intervalos", () => {
    expect(parseDeviceLimits(JSON.stringify({
      maxRequests: 2,
      maxPending: 1,
      maxPayloadBytes: 4096,
      requestTtlMs: 1000,
      cleanupIntervalMs: 1000
    }))).toEqual({
      maxRequests: 2,
      maxPending: 1,
      maxPayloadBytes: 4096,
      requestTtlMs: 1000,
      cleanupIntervalMs: 1000
    });
  });

  it("volta aos padrões para configuração inválida", () => {
    expect(parseDeviceLimits("{invalid")).toEqual(defaultDeviceLimits);
    expect(parseDeviceLimits(JSON.stringify({ maxRequests: 0 }))).toEqual(defaultDeviceLimits);
    expect(parseDeviceLimits(JSON.stringify({ maxRequests: 2, maxPending: 3 }))).toEqual(defaultDeviceLimits);
    expect(parseDeviceLimits(JSON.stringify({ requestTtlMs: 1 }))).toEqual(defaultDeviceLimits);
  });
});
