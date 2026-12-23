import { describe, expect, it } from "vitest";
import {
  isRateLimited,
  isValidAppId,
  isValidArguments,
  isValidFileRoots,
  isValidOperation,
  isValidOperations,
  isValidRequestId,
  isValidStatus,
  parseAppSummaries,
  toolText
} from "../src/protocol";
import { chunkString } from "../src/storage";

function createRandom(seed: number) {
  let state = seed >>> 0;
  return () => {
    state = (Math.imul(state, 1664525) + 1013904223) >>> 0;
    return state / 4294967296;
  };
}

function arbitraryString(random: () => number, maxLength = 64) {
  const length = Math.floor(random() * (maxLength + 1));
  let value = "";
  for (let index = 0; index < length; index++) {
    value += String.fromCharCode(Math.floor(random() * 65536));
  }
  return value;
}

function arbitraryJson(random: () => number, depth = 0): unknown {
  const kind = Math.floor(random() * (depth > 2 ? 5 : 7));
  if (kind === 0) return null;
  if (kind === 1) return random() >= 0.5;
  if (kind === 2) return (random() - 0.5) * Number.MAX_SAFE_INTEGER;
  if (kind === 3) return arbitraryString(random);
  if (kind === 4) return Math.floor(random() * 200);
  if (kind === 5) {
    return Array.from({ length: Math.floor(random() * 8) }, () => arbitraryJson(random, depth + 1));
  }
  const keys = ["id", "name", "type", "requiresApproval", "__proto__", "constructor", ""];
  return Object.fromEntries(
    Array.from({ length: Math.floor(random() * 8) }, () => [
      keys[Math.floor(random() * keys.length)],
      arbitraryJson(random, depth + 1)
    ])
  );
}

describe("fuzzing determinístico do protocolo", () => {
  it("nunca lança nem valida valores fora dos limites documentados", () => {
    const random = createRandom(0x52e107e);
    const validators = [
      isValidRequestId,
      isValidAppId,
      isValidArguments,
      isValidOperation,
      isValidOperations,
      isValidFileRoots,
      isValidStatus
    ];

    for (let index = 0; index < 1000; index++) {
      const value = arbitraryJson(random);
      for (const validate of validators) {
        const result = validate(value);
        expect(typeof result).toBe("boolean");
      }
      if (isValidArguments(value)) {
        expect(value.length).toBeLessThanOrEqual(32);
        expect(value.every(argument =>
          typeof argument === "string" && argument.length <= 1048576 && !argument.includes("\0")
        )).toBe(true);
      }
      if (isValidOperations(value)) {
        expect(value.length).toBeLessThanOrEqual(50);
        expect(value.every(operation => /^[a-z0-9][a-z0-9_]{0,63}$/.test(operation))).toBe(true);
      }
      if (isValidFileRoots(value)) {
        expect(value.length).toBeLessThanOrEqual(20);
        expect(value.every(root =>
          typeof root === "string" && root.length > 0 && root.length <= 1024 && !root.includes("\0")
        )).toBe(true);
      }
      const apps = parseAppSummaries(value);
      if (apps) {
        expect(apps.length).toBeLessThanOrEqual(100);
        expect(apps.every(app => isValidAppId(app.id) && app.name.length > 0 && app.name.length <= 200)).toBe(true);
      }
      const serialized = toolText(value);
      expect(() => JSON.parse(serialized.content[0].text)).not.toThrow();
      const now = Math.floor(random() * Number.MAX_SAFE_INTEGER);
      const timestamps = Array.from({ length: Math.floor(random() * 40) }, () =>
        now - Math.floor(random() * 120000)
      );
      expect(typeof isRateLimited(timestamps, now)).toBe("boolean");
    }
  });

  it("serializa valor ausente como JSON nulo", () => {
    expect(toolText(undefined).content[0].text).toBe("null");
  });
});

describe("fuzzing determinístico da fragmentação", () => {
  it("preserva qualquer sequência UTF-16 sem dividir pares surrogate", () => {
    const random = createRandom(0xc0ffee);
    const sizes = [2, 3, 7, 16, 127, 1024, 16000];
    for (let index = 0; index < 150; index++) {
      const value = arbitraryString(random, 40000);
      const size = sizes[Math.floor(random() * sizes.length)];
      const chunks = chunkString(value, size);
      expect(chunks.join("")).toBe(value);
      expect(chunks.every(chunk => chunk.length > 0 && chunk.length <= size)).toBe(true);
      expect(chunks.some((chunk, chunkIndex) =>
        /[\uD800-\uDBFF]$/.test(chunk) && /^[\uDC00-\uDFFF]/.test(chunks[chunkIndex + 1] ?? "")
      )).toBe(false);
    }
  });

  it("rejeita tamanhos não finitos ou não inteiros", () => {
    for (const size of [Number.NaN, Number.POSITIVE_INFINITY, Number.NEGATIVE_INFINITY, -1, 0, 1, 1.5, 2.5]) {
      expect(() => chunkString("conteúdo😀", size)).toThrow("Tamanho de bloco inválido");
    }
  });
});
