import { createHash } from "node:crypto";
import { writeFileSync } from "node:fs";

const mcpToken = "m".repeat(64);
const deviceToken = "d".repeat(64);
const hash = value => createHash("sha256").update(value).digest("hex");
const mcpMap = JSON.stringify({ [hash(mcpToken)]: "pc-teste" });
const deviceMap = JSON.stringify({ "pc-teste": hash(deviceToken) });
const content = `MCP_TOKENS_JSON='${mcpMap}'\nDEVICE_TOKENS_JSON='${deviceMap}'\n`;
writeFileSync(new URL("../.dev.vars", import.meta.url), content, { mode: 0o600 });
console.log("Arquivo .dev.vars sintético criado para uso somente em loopback.");
