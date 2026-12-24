import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";

function readConfig(): Record<string, unknown> {
  return JSON.parse(readFileSync("wrangler.jsonc", "utf8")) as Record<string, unknown>;
}

describe("configuração do Worker", () => {
  it("permite previews herdando a configuração de produção", () => {
    const config = readConfig();

    expect(config).toHaveProperty("previews");
    expect(config.previews).toEqual({});
  });
});
