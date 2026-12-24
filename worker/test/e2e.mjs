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
const otherDeviceId = `pc-outro-${randomUUID().slice(0, 8)}`;
const mcpToken = randomBytes(32).toString("hex");
const deviceToken = randomBytes(32).toString("hex");
const otherDeviceToken = randomBytes(32).toString("hex");
const seenRequests = new Set();
const operations = [
  "delete_file",
  "get_system_info",
  "list_directory",
  "list_processes",
  "open_app",
  "read_file",
  "stop_process",
  "write_file"
];
const fileRoots = ["C:\\RemoteAiTestes"];
const maxTransportBytes = 6 * 1048576 + 65536;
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
    const response = await rawMcp(mcpToken, JSON.stringify({ padding: "x".repeat(maxTransportBytes) }));
    assert.equal(response.status, 413);
  });

  it("inicializa o cliente MCP e lista as ferramentas", async () => {
    const result = await client.listTools();
    assert.deepEqual(result.tools.map(tool => tool.name).sort(), [
      "delete_file",
      "get_request_status",
      "get_system_info",
      "list_allowed_apps",
      "list_directory",
      "list_processes",
      "open_app",
      "read_file",
      "stop_process",
      "write_file"
    ]);
  });

  it("rejeita credencial inválida do agente", async () => {
    await expectDeviceRejected(randomBytes(32).toString("hex"));
  });

  it("rejeita handshake com dispositivo diferente da conexão", async () => {
    await expectHelloDeviceRejected();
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
    assert.deepEqual(result.payload.operations, operations);
    assert.deepEqual(result.payload.fileRoots, fileRoots);
  });

  it("rejeita capacidade que o agente não anunciou", async () => {
    await agent.stop();
    agent.advertisedOperations = operations.filter(operation => operation !== "read_file");
    await agent.start();
    try {
      const requestId = randomUUID();
      const result = await callOperation("read_file", { path: `${fileRoots[0]}\\arquivo.txt` }, requestId);
      assert.equal(result.isError, true);
      assert.equal(result.payload.error, "Capacidade não anunciada pelo PC");
      assert.equal(agent.commandsFor(requestId), 0);
    } finally {
      agent.advertisedOperations = operations;
      await agent.stop();
      await agent.start();
      await waitForPresence(true);
    }
  });

  it("executa consultas de sistema, processos e diretório", async () => {
    const system = await callOperation("get_system_info");
    assert.equal(system.payload.status, "succeeded");
    assert.equal(system.payload.result.machineName, "PC-TESTE");

    const processes = await callOperation("list_processes");
    assert.equal(processes.payload.status, "succeeded");
    assert.equal(processes.payload.result.processes[0].name, "notepad");
    assert.equal("commandLine" in processes.payload.result.processes[0], false);

    const directory = await callOperation("list_directory", { path: fileRoots[0] });
    assert.equal(directory.payload.status, "succeeded");
    assert.equal(directory.payload.result.truncated, false);
  });

  it("exige aprovação para encerrar processo e excluir arquivo", async () => {
    const stopId = randomUUID();
    const stop = await callOperation("stop_process", { processId: 1234 }, stopId);
    assert.equal(stop.payload.status, "pending");
    agent.complete(stopId, "succeeded", "Processo encerrado.", { processId: 1234, stopped: true });
    assert.equal((await waitForStatus(stopId, "succeeded")).result.stopped, true);

    const deleteId = randomUUID();
    const removal = await callOperation("delete_file", { path: `${fileRoots[0]}\\arquivo.txt` }, deleteId);
    assert.equal(removal.payload.status, "pending");
    agent.complete(deleteId, "succeeded", "Arquivo excluído.", { deleted: true });
    assert.equal((await waitForStatus(deleteId, "succeeded")).result.deleted, true);
  });

  it("reconstrói argumentos grandes fragmentados", async () => {
    const requestId = randomUUID();
    const content = `a${"😀".repeat(9000)}fim`;
    const pending = await callOperation("write_file", {
      path: `${fileRoots[0]}\\grande.txt`,
      content
    }, requestId);
    assert.equal(pending.payload.status, "pending");
    const command = agent.commands.find(item => item.requestId === requestId);
    assert.equal(command.arguments[1], content);
    agent.complete(requestId, "succeeded", "Arquivo gravado.", { sizeBytes: Buffer.byteLength(content) });
    assert.equal((await waitForStatus(requestId, "succeeded")).result.sizeBytes, Buffer.byteLength(content));
  });

  it("reconstrói resultados grandes fragmentados", async () => {
    const requestId = randomUUID();
    const content = `${"😀".repeat(9000)}á`;
    const pending = await callOperation("read_file", {
      path: `${fileRoots[0]}\\grande.txt`
    }, requestId);
    assert.equal(pending.payload.status, "pending");
    agent.complete(requestId, "succeeded", "Arquivo lido.", {
      path: `${fileRoots[0]}\\grande.txt`,
      sizeBytes: Buffer.byteLength(content),
      content
    });
    const result = await waitForStatus(requestId, "succeeded");
    assert.equal(result.result.content, content);
    assert.equal(result.result.sizeBytes, Buffer.byteLength(content));
  });

  it("preserva o limite exato de 1 MiB na escrita e na leitura", async () => {
    const content = "\u0001".repeat(1048576);
    const writeId = randomUUID();
    const write = await callOperation("write_file", {
      path: `${fileRoots[0]}\\limite.txt`,
      content
    }, writeId);
    assert.equal(write.payload.status, "pending");
    const command = agent.commands.find(item => item.requestId === writeId);
    assert.equal(command.arguments[1], content);
    agent.complete(writeId, "succeeded", "Arquivo gravado.", { sizeBytes: Buffer.byteLength(content) });
    assert.equal((await waitForStatus(writeId, "succeeded")).result.sizeBytes, Buffer.byteLength(content));

    const readId = randomUUID();
    const read = await callOperation("read_file", {
      path: `${fileRoots[0]}\\limite.txt`
    }, readId);
    assert.equal(read.payload.status, "pending");
    agent.complete(readId, "succeeded", "Arquivo lido.", {
      path: `${fileRoots[0]}\\limite.txt`,
      sizeBytes: Buffer.byteLength(content),
      content
    });
    const result = await waitForStatus(readId, "succeeded");
    assert.equal(result.result.content, content);
    assert.equal(result.result.sizeBytes, Buffer.byteLength(content));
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

  it("rejeita aplicativo no Worker e argumentos fora da allowlist no agente", async () => {
    const invalidApp = randomUUID();
    const rejected = await openApp({ appId: "cmd", requestId: invalidApp });
    assert.equal(rejected.isError, true);
    assert.equal(rejected.payload.error, "Capacidade não anunciada pelo PC");
    assert.equal(agent.commandsFor(invalidApp), 0);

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
    this.advertisedOperations = operations;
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
      apps: this.apps.map(({ id, name, requiresApproval }) => ({ id, name, requiresApproval })),
      operations: this.advertisedOperations,
      fileRoots
    });
    await delay(50);
  }

  onMessage(payload) {
    if (payload.type !== "command") {
      return;
    }
    this.commands.push(payload);
    if (operations.includes(payload.appId)) {
      if (payload.appId === "get_system_info") {
        setTimeout(() => this.complete(payload.requestId, "succeeded", "Sistema consultado.", {
          machineName: "PC-TESTE",
          osVersion: "Windows 11",
          processorCount: 8
        }), 10);
      } else if (payload.appId === "list_processes") {
        setTimeout(() => this.complete(payload.requestId, "succeeded", "Processos listados.", {
          processes: [{ id: 123, name: "notepad", sessionId: 1 }],
          truncated: false
        }), 10);
      } else if (payload.appId === "list_directory") {
        setTimeout(() => this.complete(payload.requestId, "succeeded", "Diretório listado.", {
          path: payload.arguments[0],
          entries: [],
          truncated: false
        }), 10);
      }
      return;
    }
    const app = this.apps.find(candidate => candidate.id === payload.appId);
    const allowed = app && app.allowedArgumentSets.some(set =>
      set.length === payload.arguments.length && set.every((value, index) => value === payload.arguments[index])
    );
    if (!allowed) {
      setTimeout(() => this.complete(payload.requestId, "denied", "Ação não aprovada no Windows."), 10);
    }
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

async function callOperation(name, args = {}, requestId = randomUUID()) {
  if (!seenRequests.has(requestId)) {
    seenRequests.add(requestId);
    commandsIssued++;
  }
  return callTool(name, { ...args, requestId });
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

async function expectHelloDeviceRejected() {
  const socket = new WebSocket(`${baseUrl.replace("http", "ws")}/agent`, {
    headers: { Authorization: `Bearer ${otherDeviceToken}`, "X-RemoteAi-Device": otherDeviceId }
  });
  try {
    await new Promise((resolve, reject) => {
      socket.once("open", resolve);
      socket.once("error", reject);
    });
    socket.send(JSON.stringify({
      type: "hello",
      deviceId,
      apps: [],
      operations: [],
      fileRoots: []
    }));
    const outcome = await Promise.race([
      new Promise(resolve => socket.once("close", () => resolve("closed"))),
      delay(750).then(() => "open")
    ]);
    assert.equal(outcome, "closed");
  } finally {
    socket.terminate();
  }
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
  const deviceMap = JSON.stringify({
    [deviceId]: hash(deviceToken),
    [otherDeviceId]: hash(otherDeviceToken)
  });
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
