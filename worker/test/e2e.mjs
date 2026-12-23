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
const deviceId = `pc-teste-${randomUUID().slice(0, 8)}`;
const mcpToken = randomBytes(32).toString("hex");
const deviceToken = randomBytes(32).toString("hex");
const seenRequests = new Set();
let commandsIssued = 0;
let port;
let baseUrl;
let workerProcess;
let workerOutput = "";
let client;
let agent;
let approvedRequestId;

const hash = value => createHash("sha256").update(value).digest("hex");

describe("Remote AI E2E", { concurrency: 1, timeout: 120000 }, () => {
  before(async () => {
    port = await freePort();
    baseUrl = `http://127.0.0.1:${port}`;
    writeDevVars();
    await startWorker();
    client = await connectClient();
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

  it("expõe health e rejeita rotas desconhecidas", async () => {
    const health = await fetch(`${baseUrl}/health`);
    assert.equal(health.status, 200);
    assert.equal((await health.json()).ok, true);
    assert.equal((await fetch(`${baseUrl}/desconhecida`)).status, 404);
  });

  it("rejeita autenticação MCP ausente ou inválida", async () => {
    assert.equal((await rawMcp(null, initializeBody())).status, 401);
    assert.equal((await rawMcp(randomBytes(32).toString("hex"), initializeBody())).status, 401);
  });

  it("limita o corpo das requisições MCP", async () => {
    const response = await rawMcp(mcpToken, JSON.stringify({ padding: "x".repeat(33000) }));
    assert.equal(response.status, 413);
  });

  it("inicializa o cliente MCP e lista as ferramentas", async () => {
    const result = await client.listTools();
    assert.deepEqual(result.tools.map(tool => tool.name).sort(), [
      "get_request_status",
      "list_allowed_apps",
      "open_app"
    ]);
  });

  it("rejeita credencial inválida do agente", async () => {
    await expectDeviceRejected(randomBytes(32).toString("hex"));
  });

  it("nega abertura quando o PC está offline", async () => {
    const result = await openApp();
    assert.equal(result.isError, true);
    assert.equal(result.payload.error, "PC offline");
  });

  it("conecta o agente e lista a allowlist", async () => {
    agent = new SimulatedAgent(`${baseUrl.replace("http", "ws")}/agent`, deviceId, deviceToken);
    await agent.start();
    const result = await callTool("list_allowed_apps", {});
    assert.equal(result.isError, false);
    assert.equal(result.payload.online, true);
    assert.equal(result.payload.apps[0].id, "notepad");
  });

  it("mantém pendência, conclui após aprovação e evita duplicidade", async () => {
    approvedRequestId = randomUUID();
    const pending = await openApp({ requestId: approvedRequestId });
    assert.equal(pending.payload.status, "pending");
    assert.equal(agent.commandsFor(approvedRequestId), 1);
    assert.equal((await getStatus(approvedRequestId)).payload.status, "pending");

    agent.complete(approvedRequestId, "succeeded", "Aplicativo aberto.");
    await waitForStatus(approvedRequestId, "succeeded");

    const duplicate = await openApp({ requestId: approvedRequestId });
    assert.equal(duplicate.payload.status, "succeeded");
    assert.equal(agent.commandsFor(approvedRequestId), 1);
  });

  it("registra negação do usuário", async () => {
    const requestId = randomUUID();
    await openApp({ requestId });
    agent.complete(requestId, "denied", "Ação não aprovada no Windows.");
    const result = await waitForStatus(requestId, "denied");
    assert.equal(result.message, "Ação não aprovada no Windows.");
  });

  it("nega aplicativo e argumentos fora da allowlist no agente", async () => {
    const invalidApp = randomUUID();
    await openApp({ appId: "cmd", requestId: invalidApp });
    await waitForStatus(invalidApp, "denied");

    const invalidArguments = randomUUID();
    await openApp({ args: ["/c", "calc"], requestId: invalidArguments });
    await waitForStatus(invalidArguments, "denied");
  });

  it("reconecta o agente sem perder o estado", async () => {
    await agent.stop();
    await waitForPresence(false);
    const offline = await openApp();
    assert.equal(offline.payload.error, "PC offline");

    await agent.start();
    await waitForPresence(true);
    assert.equal((await getStatus(approvedRequestId)).payload.status, "succeeded");
  });

  it("aplica limite de comandos e preserva consulta de status", async () => {
    while (commandsIssued < 30) {
      const result = await openApp();
      assert.notEqual(result.payload.error, "Limite de comandos excedido");
    }
    const limited = await openApp();
    assert.equal(limited.isError, true);
    assert.equal(limited.payload.error, "Limite de comandos excedido");
    assert.equal((await getStatus(approvedRequestId)).payload.status, "succeeded");
  });
});

class SimulatedAgent {
  constructor(url, deviceId, token) {
    this.url = url;
    this.deviceId = deviceId;
    this.token = token;
    this.commands = [];
    this.socket = null;
    this.apps = [{
      id: "notepad",
      name: "Bloco de Notas",
      requiresApproval: true,
      allowedArgumentSets: [[]]
    }];
  }

  async start() {
    this.socket = new WebSocket(this.url, {
      headers: {
        Authorization: `Bearer ${this.token}`,
        "X-RemoteAi-Device": this.deviceId
      }
    });
    this.socket.on("message", data => this.onMessage(JSON.parse(data.toString())));
    await new Promise((resolve, reject) => {
      this.socket.once("open", resolve);
      this.socket.once("error", reject);
    });
    this.send({
      type: "hello",
      deviceId: this.deviceId,
      apps: this.apps.map(({ id, name, requiresApproval }) => ({ id, name, requiresApproval }))
    });
    await delay(50);
  }

  onMessage(payload) {
    if (payload.type !== "command") {
      return;
    }
    this.commands.push(payload);
    const app = this.apps.find(candidate => candidate.id === payload.appId);
    const allowed = app && app.allowedArgumentSets.some(set =>
      set.length === payload.arguments.length && set.every((value, index) => value === payload.arguments[index])
    );
    if (!allowed) {
      setTimeout(() => this.complete(payload.requestId, "denied", "Ação não aprovada no Windows."), 10);
    }
  }

  complete(requestId, status, message) {
    this.send({ type: "commandResult", requestId, status, message });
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

async function callTool(name, args) {
  const result = await client.callTool({ name, arguments: args });
  const content = result.content.find(item => item.type === "text");
  assert.ok(content?.text);
  return { payload: JSON.parse(content.text), isError: result.isError === true };
}

async function openApp({ appId = "notepad", args = [], requestId = randomUUID() } = {}) {
  if (!seenRequests.has(requestId)) {
    seenRequests.add(requestId);
    commandsIssued++;
  }
  return callTool("open_app", { appId, arguments: args, requestId });
}

async function getStatus(requestId) {
  return callTool("get_request_status", { requestId });
}

async function waitForStatus(requestId, expected) {
  let latest;
  for (let attempt = 0; attempt < 50; attempt++) {
    latest = (await getStatus(requestId)).payload;
    if (latest.status === expected) {
      return latest;
    }
    await delay(100);
  }
  assert.fail(`Status esperado ${expected}; último: ${JSON.stringify(latest)}`);
}

async function waitForPresence(expected) {
  for (let attempt = 0; attempt < 50; attempt++) {
    const result = await callTool("list_allowed_apps", {});
    if (result.payload.online === expected) {
      return;
    }
    await delay(100);
  }
  assert.fail(`Presença esperada: ${expected}`);
}

async function expectDeviceRejected(token) {
  const socket = new WebSocket(`${baseUrl.replace("http", "ws")}/agent`, {
    headers: { Authorization: `Bearer ${token}`, "X-RemoteAi-Device": deviceId }
  });
  const outcome = await new Promise(resolve => {
    socket.once("open", () => resolve("open"));
    socket.once("error", () => resolve("error"));
  });
  assert.notEqual(outcome, "open");
  socket.terminate();
}

async function connectClient() {
  const mcpClient = new Client({ name: "remote-ai-e2e", version: "1.0.0" });
  const transport = new StreamableHTTPClientTransport(new URL(`${baseUrl}/mcp`), {
    requestInit: { headers: { Authorization: `Bearer ${mcpToken}` } }
  });
  await mcpClient.connect(transport);
  return mcpClient;
}

function initializeBody() {
  return JSON.stringify({
    jsonrpc: "2.0",
    id: 1,
    method: "initialize",
    params: {
      protocolVersion: "2025-06-18",
      capabilities: {},
      clientInfo: { name: "remote-ai-e2e-raw", version: "1.0.0" }
    }
  });
}

function rawMcp(token, body) {
  const headers = {
    "Content-Type": "application/json",
    Accept: "application/json, text/event-stream"
  };
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }
  return fetch(`${baseUrl}/mcp`, { method: "POST", headers, body });
}

function writeDevVars() {
  const mcpMap = JSON.stringify({ [hash(mcpToken)]: deviceId });
  const deviceMap = JSON.stringify({ [deviceId]: hash(deviceToken) });
  writeFileSync(devVarsPath, `MCP_TOKENS_JSON='${mcpMap}'\nDEVICE_TOKENS_JSON='${deviceMap}'\n`, { mode: 0o600 });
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
