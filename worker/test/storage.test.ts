import { describe, expect, it } from "vitest";
import { chunkString, deleteChunks, readChunks, writeChunks } from "../src/storage";

describe("armazenamento fragmentado", () => {
  it("preserva string vazia e limites exatos", () => {
    expect(chunkString("", 16000)).toEqual([]);
    expect(chunkString("a".repeat(16000), 16000)).toEqual(["a".repeat(16000)]);
    expect(chunkString("a".repeat(32000), 16000)).toEqual([
      "a".repeat(16000),
      "a".repeat(16000)
    ]);
  });

  it("reconstrói múltiplos fragmentos sem dividir pares surrogate", () => {
    const value = `a${"😀".repeat(9000)}fim`;
    const chunks = chunkString(value, 16000);
    expect(chunks.length).toBeGreaterThan(1);
    expect(chunks.every(chunk => chunk.length <= 16000)).toBe(true);
    expect(chunks.join("")).toBe(value);
    expect(chunks.some((chunk, index) =>
      /[\uD800-\uDBFF]$/.test(chunk) && /^[\uDC00-\uDFFF]/.test(chunks[index + 1] ?? "")
    )).toBe(false);
  });

  it("preserva surrogates isolados e texto acentuado", () => {
    const value = `ação\uD800${"😀".repeat(8000)}\uDC00`;
    expect(chunkString(value, 127).join("")).toBe(value);
  });

  it("grava, lê e remove fragmentos no storage", async () => {
    const values = new Map<string, string>();
    const storage = {
      get: async (key: string) => values.get(key),
      put: async (key: string, value: string) => { values.set(key, value); },
      delete: async (key: string) => values.delete(key)
    } as unknown as DurableObjectStorage;
    const value = `ç😀${"x".repeat(40000)}`;

    const count = await writeChunks(storage, "command:1:arguments", value);
    expect(count).toBe(3);
    expect(values.has("command:1:arguments")).toBe(false);
    expect(await readChunks(storage, "command:1:arguments", count)).toBe(value);

    await deleteChunks(storage, "command:1:arguments", count);
    expect([...values.keys()].some(key => key.startsWith("command:1:arguments:"))).toBe(false);
  });

  it("rejeita contagens inválidas ao remover fragmentos", async () => {
    const storage = { delete: async () => true } as unknown as DurableObjectStorage;
    for (const count of [Number.NaN, -1, 1.5, 1025]) {
      await expect(deleteChunks(storage, "command:1:result", count)).rejects.toThrow("Quantidade de blocos inválida");
    }
  });

  it("remove fragmentos parciais quando uma gravação falha", async () => {
    const values = new Map<string, string>();
    const storage = {
      put: async (key: string, value: string) => {
        if (key.endsWith(":1")) {
          throw new Error("Falha injetada");
        }
        values.set(key, value);
      },
      delete: async (key: string) => values.delete(key)
    } as unknown as DurableObjectStorage;

    await expect(writeChunks(storage, "command:2:arguments", "x".repeat(40000))).rejects.toThrow("Falha injetada");
    expect(values.size).toBe(0);
  });
});
