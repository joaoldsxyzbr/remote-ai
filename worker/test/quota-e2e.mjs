import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { createHash, randomBytes, randomUUID } from "node:crypto";
import { rmSync, writeFileSync } from "node:fs";
import { createServer } from "node:net";
import path from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import { after, before, describe, it } from "node:test";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StreamableHTTPClientTransport } from "@modelcontextprotocol/sdk/client/streamableHttp.js";
import WebSocket from "ws";

const workerDirectory = fileURLToPath(new URL("..", import.meta.url));
const wranglerPath = fileURLToPath(new URL("../node_modules/wrangler/wrangler-dist/cli.js", import.meta.url));
const devVarsPath = path.join(workerDirectory, ".dev.vars");
const deviceId = `pc-cotas-${randomUUID().slice(0, 8)}`;
const mcpToken = randomBytes(32).toString("hex");
const deviceToken = randomBytes(32).toString("hex");
const limits = {
  maxRequests: 2,
  maxPending: 1,
  maxPayloadBytes: 4096,
  requestTtlMs: 5000,
  cleanupIntervalMs: 1000
};
const hash = value => createHash("sha256").update(value).digest("hex");
let port;
let baseUrl;
let workerProcess;
let workerOutput = "";
let client;
let agent;

describe("Remote AI quotas E2E", { concurrency: 1, timeout: 120000 }, () => {
  before(async () => {
    port = await freePort();
    baseUrl = `http://127.0.0.1:${port}`;
    writeDevVars();
    await startWorker();
    client = await connectClient();
    agent = new SimulatedAgent(`${baseUrl.replace("http", "ws")}/agent`);
    await agent.start();
  }, { timeout: 90000 });

  after(async () => {
    if (agent) {
      await agent.stop();
    }
    if (client) {
      await client.close();
    }
    await stopWorker();
    rmSync(devVarsPath, { force: true });
  });

  it("rejeita payload acima da cota sem enviar ao agente", async () => {
    const requestId = randomUUID();
    const result = await openApp(["x".repeat(5000)], requestId);

    assert.equal(result.isError, true);
    assert.equal(result.payload.error, "Limite de armazenamento excedido");
    assert.equal(agent.commandsFor(requestId), 0);
  });

  it("limita pendências, total e resultado sem quebrar idempotência", async () => {
    const firstId = randomUUID();
    const secondId = randomUUID();
    const thirdId = randomUUID();
    const fourthId = randomUUID();

    const first = await openApp([], firstId);
    assert.equal(first.payload.status, "pending");
    const second = await openApp([], secondId);
    assert.equal(second.isError, true);
    assert.equal(second.payload.error, "Limite de armazenamento excedido");
    assert.equal(agent.commandsFor(secondId), 0);

    agent.complete(firstId, "succeeded", "Concluído.");
    await waitForStatus(firstId, "succeeded");

    const third = await openApp([], thirdId);
    assert.equal(third.payload.status, "pending");
    const fourth = await openApp([], fourthId);
    assert.equal(fourth.isError, true);
    assert.equal(fourth.payload.error, "Limite de armazenamento excedido");
    assert.equal(agent.commandsFor(fourthId), 0);

    agent.complete(thirdId, "succeeded", "Resultado grande.", { content: "x".repeat(5000) });
    const failed = await waitForStatus(thirdId, "failed");
    assert.equal(failed.message, "Limite de armazenamento excedido.");

    const duplicate = await openApp([], firstId);
    assert.equal(duplicate.isError, false);
    assert.equal(duplicate.payload.status, "succeeded");
    assert.equal(agent.commandsFor(firstId), 1);
  });

  it("marca pendência expirada como failed sem apagar o registro", async () => {
    await waitForUsageCount(0, 12000);
    const requestId = randomUUID();
    const accepted = await openApp([], requestId);
    assert.equal(accepted.payload.status, "pending");

    const failed = await waitForStatus(requestId, "failed", 15000);
    assert.match(failed.message, /expirada/i);
    const presence = await callTool("list_allowed_apps");
    assert.equal(presence.usage.count, 1);
    assert.equal(presence.usage.pending, 0);

    const secondId = randomUUID();
    const second = await openApp([], secondId);
    assert.equal(second.payload.status, "pending");
    agent.complete(secondId, "succeeded", "Concluído.");
    await waitForStatus(secondId, "succeeded");
  });

  it("expira registros por alarm e libera a cota", async () => {
    await waitForUsageCount(0, 12000);

    const requestId = randomUUID();
    const accepted = await openApp([], requestId);
    assert.equal(accepted.payload.status, "pending");
    agent.complete(requestId, "succeeded", "Concluído.");
    await waitForStatus(requestId, "succeeded");
  });
});

class SimulatedAgent {
  constructor(url) {
    this.url = url;
    this.commands = [];
    this.socket = null;
  }

  async start() {
    this.socket = new WebSocket(this.url, {
      headers: {
        Authorization: `Bearer ${deviceToken}`,
        "X-RemoteAi-Device": deviceId
      }
    });
    this.socket.on("message", data => {
      const payload = JSON.parse(data.toString());
      if (payload.type === "command") {
        this.commands.push(payload);
      }
    });
    await new Promise((resolve, reject) => {
      this.socket.once("open", resolve);
      this.socket.once("error", reject);
    });
    this.send({
      type: "hello",
      deviceId,
      apps: [{ id: "notepad", name: "Bloco de Notas", requiresApproval: true }],
      operations: [],
      fileRoots: []
    });
    await delay(50);
  }

  complete(requestId, status, message, data) {
    this.send({ type: "commandResult", requestId, status, message, data });
  }

  commandsFor(requestId) {
    return this.commands.filter(command => command.requestId === requestId).length;
  }

  send(payload) {
    if (this.socket?.readyState === WebSocket.OPEN) {
      this.socket.send(JSON.stringify(payload));
    }
  }

  async stop() {
    if (!this.socket) {
      return;
    }
    const socket = this.socket;
    this.socket = null;
    const closed = new Promise(resolve => socket.once("close", () => resolve(true)));
    socket.close();
    const closedCleanly = await Promise.race([closed, delay(2000).then(() => false)]);
    if (!closedCleanly) {
      socket.terminate();
    }
  }
}

async function openApp(args, requestId) {
  const result = await client.callTool({
    name: "open_app",
    arguments: { appId: "notepad", arguments: args, requestId }
  });
  const content = result.content.find(item => item.type === "text");
  assert.ok(content?.text);
  return { payload: JSON.parse(content.text), isError: result.isError === true };
}

async function callTool(name, args = {}) {
  const result = await client.callTool({ name, arguments: args });
  const content = result.content.find(item => item.type === "text");
  assert.ok(content?.text);
  return JSON.parse(content.text);
}

async function waitForStatus(requestId, expected, timeoutMs = 5000) {
  let latest;
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    latest = await callTool("get_request_status", { requestId });
    if (latest.status === expected) {
      return latest;
    }
    await delay(100);
  }
  assert.fail(`Status esperado ${expected}; último: ${JSON.stringify(latest)}`);
}

async function waitForUsageCount(expected, timeoutMs) {
  const deadline = Date.now() + timeoutMs;
  let latest;
  while (Date.now() < deadline) {
    latest = await callTool("list_allowed_apps");
    if (latest.usage.count === expected) {
      return;
    }
    await delay(250);
  }
  assert.fail(`Contagem esperada ${expected}; última: ${JSON.stringify(latest?.usage)}`);
}

async function connectClient() {
  const mcpClient = new Client({ name: "remote-ai-quota-e2e", version: "1.0.0" });
  const transport = new StreamableHTTPClientTransport(new URL(`${baseUrl}/mcp`), {
    requestInit: { headers: { Authorization: `Bearer ${mcpToken}` } }
  });
  await mcpClient.connect(transport);
  return mcpClient;
}

function writeDevVars() {
  const mcpMap = JSON.stringify({ [hash(mcpToken)]: deviceId });
  const deviceMap = JSON.stringify({ [deviceId]: hash(deviceToken) });
  const limitsJson = JSON.stringify(limits);
  writeFileSync(
    devVarsPath,
    `MCP_TOKENS_JSON='${mcpMap}'\nDEVICE_TOKENS_JSON='${deviceMap}'\nREMOTE_AI_LIMITS_JSON='${limitsJson}'\n`,
    { mode: 0o600 }
  );
}

async function startWorker() {
  workerProcess = spawn(process.execPath, [
    wranglerPath,
    "dev",
    "--local",
    "--ip",
    "127.0.0.1",
    "--port",
    String(port)
  ], {
    cwd: workerDirectory,
    env: { ...process.env, WRANGLER_SEND_METRICS: "false" },
    detached: process.platform !== "win32",
    stdio: ["ignore", "pipe", "pipe"]
  });
  workerProcess.stdout.on("data", data => { workerOutput += data.toString(); });
  workerProcess.stderr.on("data", data => { workerOutput += data.toString(); });
  const deadline = Date.now() + 60000;
  while (Date.now() < deadline) {
    if (workerProcess.exitCode !== null) {
      throw new Error(`Wrangler encerrou antes do teste: ${workerOutput}`);
    }
    try {
      const response = await fetch(`${baseUrl}/health`);
      if (response.ok) {
        return;
      }
    } catch {
    }
    await delay(250);
  }
  throw new Error(`Wrangler não iniciou: ${workerOutput}`);
}

async function stopWorker() {
  if (!workerProcess || workerProcess.exitCode !== null) {
    return;
  }
  const exited = new Promise(resolve => workerProcess.once("exit", resolve));
  if (process.platform !== "win32" && workerProcess.pid) {
    try {
      process.kill(-workerProcess.pid, "SIGTERM");
    } catch {
      workerProcess.kill("SIGTERM");
    }
  } else {
    workerProcess.kill("SIGTERM");
  }
  await Promise.race([exited, delay(5000)]);
  if (workerProcess.exitCode === null && workerProcess.pid) {
    try {
      process.kill(-workerProcess.pid, "SIGKILL");
    } catch {
      workerProcess.kill("SIGKILL");
    }
  }
}

async function freePort() {
  const server = createServer();
  await new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(0, "127.0.0.1", resolve);
  });
  const address = server.address();
  assert.ok(address && typeof address === "object");
  const selectedPort = address.port;
  await new Promise(resolve => server.close(resolve));
  return selectedPort;
}
