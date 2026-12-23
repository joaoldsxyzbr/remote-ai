import { describe, expect, it } from "vitest";
import {
  authenticateDevice,
  authenticateMcp,
  constantTimeEqual,
  parseBearer,
  sha256Hex
} from "../src/auth";
import type { Env } from "../src/types";

function createEnv(mcpTokens: Record<string, string>, deviceTokens: Record<string, string>): Env {
  return {
    MCP_TOKENS_JSON: JSON.stringify(mcpTokens),
    DEVICE_TOKENS_JSON: JSON.stringify(deviceTokens),
    DEVICE: {}
  } as Env;
}

describe("autenticação", () => {
  it("calcula SHA-256 em hexadecimal", async () => {
    expect(await sha256Hex("abc")).toBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
  });

  it("aceita somente Bearer tokens com formato válido", () => {
    const token = "a".repeat(64);
    expect(parseBearer(`Bearer ${token}`)).toBe(token);
    expect(parseBearer(`Basic ${token}`)).toBeNull();
    expect(parseBearer("Bearer curto")).toBeNull();
    expect(parseBearer(null)).toBeNull();
  });

  it("compara valores com e sem correspondência", () => {
    expect(constantTimeEqual("abc", "abc")).toBe(true);
    expect(constantTimeEqual("abc", "abd")).toBe(false);
    expect(constantTimeEqual("abc", "abcd")).toBe(false);
  });

  it("autentica o cliente MCP e seleciona o dispositivo", async () => {
    const token = "m".repeat(64);
    const hash = await sha256Hex(token);
    const env = createEnv({ [hash]: "pc-trabalho" }, {});
    const request = new Request("https://worker.example/mcp", {
      headers: { Authorization: `Bearer ${token}` }
    });

    await expect(authenticateMcp(request, env)).resolves.toBe("pc-trabalho");
  });

  it("rejeita token MCP inválido", async () => {
    const env = createEnv({}, {});
    const request = new Request("https://worker.example/mcp", {
      headers: { Authorization: `Bearer ${"x".repeat(64)}` }
    });

    await expect(authenticateMcp(request, env)).resolves.toBeNull();
  });

  it("falha fechado com configuração de tokens inválida", async () => {
    const env = createEnv({}, {});
    env.MCP_TOKENS_JSON = "{invaldo";
    const request = new Request("https://worker.example/mcp", {
      headers: { Authorization: `Bearer ${"x".repeat(64)}` }
    });

    await expect(authenticateMcp(request, env)).resolves.toBeNull();
  });

  it("autentica o dispositivo com credencial própria", async () => {
    const token = "d".repeat(64);
    const hash = await sha256Hex(token);
    const env = createEnv({}, { "pc-pessoal": hash });
    const request = new Request("https://worker.example/agent", {
      headers: { Authorization: `Bearer ${token}`, "X-RemoteAi-Device": "pc-pessoal" }
    });

    await expect(authenticateDevice(request, env)).resolves.toBe("pc-pessoal");
  });

  it("rejeita credencial de dispositivo divergente", async () => {
    const token = "d".repeat(64);
    const hash = await sha256Hex(token);
    const env = createEnv({}, { "pc-pessoal": hash });
    const request = new Request("https://worker.example/agent", {
      headers: { Authorization: `Bearer ${"x".repeat(64)}`, "X-RemoteAi-Device": "pc-pessoal" }
    });

    await expect(authenticateDevice(request, env)).resolves.toBeNull();
  });
});
