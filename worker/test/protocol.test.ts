import { describe, expect, it } from "vitest";
import {
  isRateLimited,
  isValidAppId,
  isValidArguments,
  isValidRequestId,
  isValidStatus,
  parseAppSummaries,
  toolText
} from "../src/protocol";

describe("protocolo", () => {
  it("aceita IDs de requisição válidos", () => {
    expect(isValidRequestId("req-1")).toBe(true);
    expect(isValidRequestId(crypto.randomUUID())).toBe(true);
  });

  it("rejeita IDs de requisição inseguros", () => {
    expect(isValidRequestId("../req")).toBe(false);
    expect(isValidRequestId("")).toBe(false);
    expect(isValidRequestId("a".repeat(129))).toBe(false);
  });

  it("valida IDs de aplicativo", () => {
    expect(isValidAppId("notepad")).toBe(true);
    expect(isValidAppId("Notepad")).toBe(false);
    expect(isValidAppId("../cmd")).toBe(false);
  });

  it("valida argumentos e limites", () => {
    expect(isValidArguments([])).toBe(true);
    expect(isValidArguments(["arquivo.txt"])).toBe(true);
    expect(isValidArguments(["a\0b"])).toBe(false);
    expect(isValidArguments(Array.from({ length: 33 }, () => "x"))).toBe(false);
  });

  it("valida status do comando", () => {
    expect(isValidStatus("pending")).toBe(true);
    expect(isValidStatus("succeeded")).toBe(true);
    expect(isValidStatus("denied")).toBe(true);
    expect(isValidStatus("failed")).toBe(true);
    expect(isValidStatus("approved")).toBe(false);
  });

  it("converte a lista de aplicativos do agente", () => {
    expect(parseAppSummaries([{ id: "notepad", name: "Bloco de Notas", requiresApproval: true }])).toEqual([
      { id: "notepad", name: "Bloco de Notas", requiresApproval: true }
    ]);
  });

  it("rejeita lista de aplicativos inválida", () => {
    expect(parseAppSummaries([{ id: "../cmd", name: "Cmd", requiresApproval: false }])).toBeNull();
    expect(parseAppSummaries([{ id: "notepad", name: "", requiresApproval: true }])).toBeNull();
  });

  it("aplica limite de comandos por janela", () => {
    const now = 100000;
    expect(isRateLimited([now - 1, now - 2], now, 2)).toBe(true);
    expect(isRateLimited([now - 60001], now, 1)).toBe(false);
    expect(isRateLimited([now - 1], now, 2)).toBe(false);
  });

  it("serializa respostas das ferramentas", () => {
    expect(toolText({ ok: true })).toEqual({
      content: [{ type: "text", text: "{\"ok\":true}" }],
      isError: false
    });
    expect(toolText({ error: "falha" }, true).isError).toBe(true);
  });
});
