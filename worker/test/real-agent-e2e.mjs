import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { createHash, randomBytes, randomUUID } from "node:crypto";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from "node:fs";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import path from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import { after, before, describe, it } from "node:test";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StreamableHTTPClientTransport } from "@modelcontextprotocol/sdk/client/streamableHttp.js";

const workerDirectory = fileURLToPath(new URL("..", import.meta.url));
const wranglerPath = fileURLToPath(new URL("../node_modules/wrangler/wrangler-dist/cli.js", import.meta.url));
const devVarsPath = path.join(workerDirectory, ".dev.vars");
const harnessPath = process.env.REMOTE_AI_AGENT_HARNESS;
const enabled = process.platform === "win32" && Boolean(harnessPath);
const deviceId = `pc-real-${randomUUID().slice(0, 8)}`;
const mcpToken = randomBytes(32).toString("hex");
const deviceToken = randomBytes(32).toString("hex");
const executableName = harnessPath ? path.basename(harnessPath, ".exe") : "RemoteAi.AgentHarness";
const baselineProcessIds = new Set();
const hash = value => createHash("sha256").update(value).digest("hex");
let temporaryDirectory;
let dataDirectory;
let rootDirectory;
let executablePath;
let port;
let baseUrl;
let workerProcess;
let workerOutput = "";
let client;
let harnessProcess;
let harnessOutput = "";
let openedProcessId;

describe("Remote AI agente Windows real E2E", {
  concurrency: 1,
  timeout: 240000,
  skip: enabled ? false : "Requer Windows e REMOTE_AI_AGENT_HARNESS"
}, () => {
  before(async () => {
    temporaryDirectory = mkdtempSync(path.join(tmpdir(), "remote-ai-real-"));
    dataDirectory = path.join(temporaryDirectory, "data");
    rootDirectory = path.join(temporaryDirectory, "root");
    mkdirSync(dataDirectory);
    mkdirSync(rootDirectory);
    executablePath = harnessPath;
    port = await freePort();
    baseUrl = `http://127.0.0.1:${port}`;
    writeDevVars();
    await startWorker();
    client = await connectClient();
    await startHarness();
  }, { timeout: 90000 });

  after(async () => {
    let cleanupError;
    for (const cleanup of [
      cleanupOpenedProcess,
      stopHarness,
      async () => { if (client) await client.close(); },
      stopWorker,
      async () => { rmSync(devVarsPath, { force: true }); },
      async () => { if (temporaryDirectory) rmSync(temporaryDirectory, { recursive: true, force: true }); }
    ]) {
      try {
        await cleanup();
      } catch (error) {
        cleanupError ??= error;
      }
    }
    if (cleanupError) {
      throw cleanupError;
    }
  }, { timeout: 90000 });

  it("anuncia capacidades reais e consulta sistema e processos", async () => {
    const presence = await callTool("list_allowed_apps");
    assert.equal(presence.isError, false);
    assert.equal(presence.payload.online, true);
    assert.equal(presence.payload.apps[0].id, "harness");
    assert.ok(presence.payload.operations.includes("read_file"));
    assert.equal(
      realpathSync.native(presence.payload.fileRoots[0]).toLowerCase(),
      realpathSync.native(rootDirectory).toLowerCase()
    );

    const system = await callOperation("get_system_info");
    assert.equal(system.payload.status, "succeeded");
    assert.ok(system.payload.result.machineName.length > 0);
    assert.ok(system.payload.result.totalPhysicalBytes > 0);

    const processes = await callOperation("list_processes");
    assert.equal(processes.payload.status, "succeeded");
    assert.ok(processes.payload.result.processes.length > 0);
    assert.equal("commandLine" in processes.payload.result.processes[0], false);
    assert.equal(existsSync(path.join(dataDirectory, "audit.db")), true);
  });

  it("grava, lista e lê um arquivo real com Unicode", async () => {
    const filePath = path.join(rootDirectory, "arquivo.txt");
    const content = "Olá 😀\nsegunda linha";
    const writeId = randomUUID();
    const write = await callOperation("write_file", { path: filePath, content }, writeId);
    assert.equal(write.payload.status, "pending");
    const written = await waitForStatus(writeId, "succeeded");
    assert.equal(written.result.sizeBytes, Buffer.byteLength(content));
    assert.equal(readFileSync(filePath, "utf8"), content);

    const directory = await callOperation("list_directory", { path: rootDirectory });
    assert.equal(directory.payload.status, "succeeded");
    assert.ok(directory.payload.result.entries.some(entry => entry.name === "arquivo.txt"));

    const readId = randomUUID();
    const read = await callOperation("read_file", { path: filePath }, readId);
    assert.equal(read.payload.status, "pending");
    const readResult = await waitForStatus(readId, "succeeded");
    assert.equal(readResult.result.content, content);
    assert.equal(readResult.result.sizeBytes, Buffer.byteLength(content));
  });

  it("nega acesso fora da root e aliases sensíveis no agente real", async () => {
    const outsidePath = path.join(temporaryDirectory, "fora.txt");
    const outsideId = randomUUID();
    await callOperation("write_file", { path: outsidePath, content: "negado" }, outsideId);
    await waitForStatus(outsideId, "denied");
    assert.equal(existsSync(outsidePath), false);

    const aliasPath = path.join(rootDirectory, ".ssh ", "config");
    const aliasId = randomUUID();
    await callOperation("write_file", { path: aliasPath, content: "negado" }, aliasId);
    await waitForStatus(aliasId, "denied");
    assert.equal(existsSync(aliasPath), false);
  });

  it("registra negação da aprovação sintética sem executar a escrita", async () => {
    const filePath = path.join(rootDirectory, "negado.txt");
    const requestId = `deny-${randomUUID()}`;
    await callOperation("write_file", { path: filePath, content: "não gravar" }, requestId);
    const denied = await waitForStatus(requestId, "denied");
    assert.equal(denied.message, "Ação não aprovada no Windows.");
    assert.equal(existsSync(filePath), false);
  });

  it("exclui somente o arquivo real aprovado", async () => {
    const filePath = path.join(rootDirectory, "arquivo.txt");
    const requestId = randomUUID();
    await callOperation("delete_file", { path: filePath }, requestId);
    const deleted = await waitForStatus(requestId, "succeeded");
    assert.equal(deleted.result.deleted, true);
    assert.equal(existsSync(filePath), false);
  });

  it("abre e encerra somente o processo único criado pelo teste", async () => {
    const baseline = await callOperation("list_processes");
    assert.equal(baseline.payload.status, "succeeded", JSON.stringify(baseline.payload));
    for (const process of baseline.payload.result.processes) {
      if (process.name.toLowerCase() === executableName.toLowerCase()) {
        baselineProcessIds.add(process.id);
      }
    }

    const openId = randomUUID();
    const opened = await callTool("open_app", {
      appId: "harness",
      arguments: ["--sleep"],
      requestId: openId
    });
    assert.equal(opened.payload.status, "pending");
    await waitForStatus(openId, "succeeded");

    let processId;
    let latestProcesses;
    for (let attempt = 0; attempt < 5 && !processId; attempt++) {
      const processes = await callOperation("list_processes");
      latestProcesses = processes.payload;
      assert.equal(processes.payload.status, "succeeded", JSON.stringify(processes.payload));
      processId = processes.payload.result.processes.find(isTestProcess)?.id;
      if (!processId) {
        await delay(250);
      }
    }
    assert.ok(processId, `O processo único não apareceu: ${JSON.stringify(latestProcesses)}`);
    openedProcessId = processId;

    const stopId = randomUUID();
    await callOperation("stop_process", { processId }, stopId);
    const stopped = await waitForStatus(stopId, "succeeded");
    assert.equal(stopped.result.processId, processId);
    assert.equal(stopped.result.stopped, true);
    openedProcessId = undefined;
  });

  it("reconecta o agente real e preserva as capacidades", async () => {
    await stopHarness();
    await waitForPresence(false);
    await startHarness();
    await waitForPresence(true);
    const system = await callOperation("get_system_info");
    assert.equal(system.payload.status, "succeeded", JSON.stringify(system.payload));
  });
});

async function startHarness() {
  harnessOutput = "";
  const child = spawn(harnessPath, [
    "--url", `${baseUrl.replace("http", "ws")}/agent`,
    "--device-id", deviceId,
    "--device-token", deviceToken,
    "--data-directory", dataDirectory,
    "--root", rootDirectory,
    "--executable", executablePath
  ], {
    cwd: workerDirectory,
    env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1" },
    stdio: ["pipe", "pipe", "pipe"]
  });
  harnessProcess = child;
  child.stdout.on("data", data => { harnessOutput += data.toString(); });
  child.stderr.on("data", data => { harnessOutput += data.toString(); });
  await waitFor(() => {
    if (child.exitCode !== null || child.signalCode !== null) {
      throw new Error(`Harness encerrou antes de conectar: ${harnessOutput}`);
    }
    return harnessOutput.includes("STATUS:Conectado");
  }, "Conexão do agente real", 30000);
  await waitForCapabilities();
}

async function stopHarness() {
  const child = harnessProcess;
  if (!child) {
    return;
  }
  harnessProcess = undefined;
  if (child.exitCode !== null || child.signalCode !== null) {
    return;
  }
  const exited = new Promise(resolve => child.once("exit", resolve));
  child.stdin.write("exit\n");
  const clean = await Promise.race([exited.then(() => true), delay(5000).then(() => false)]);
  if (!clean) {
    child.kill("SIGTERM");
    await Promise.race([exited, delay(5000)]);
  }
  if (child.exitCode === null && child.signalCode === null) {
    child.kill("SIGKILL");
    await exited;
  }
}

function isTestProcess(process) {
  return process.name.toLowerCase() === executableName.toLowerCase() &&
    !baselineProcessIds.has(process.id) &&
    process.id !== harnessProcess?.pid;
}

async function cleanupOpenedProcess() {
  let processId = openedProcessId;
  openedProcessId = undefined;
  if (!processId && client && harnessProcess) {
    try {
      const processes = await callOperation("list_processes");
      processId = processes.payload.result?.processes?.find(isTestProcess)?.id;
    } catch {
    }
  }
  if (!processId) {
    return;
  }
  if (client && harnessProcess) {
    try {
      const requestId = randomUUID();
      await callOperation("stop_process", { processId }, requestId);
      await waitForStatus(requestId, "succeeded");
      return;
    } catch {
    }
  }
  try {
    process.kill(processId, "SIGTERM");
  } catch {
  }
}

async function waitForCapabilities() {
  await waitFor(async () => {
    const presence = await callTool("list_allowed_apps");
    return presence.payload.online === true &&
      presence.payload.apps?.some(app => app.id === "harness") &&
      presence.payload.operations?.includes("read_file") &&
      presence.payload.fileRoots?.length === 1;
  }, "Capacidades do agente real", 20000);
}

async function waitForPresence(online) {
  await waitFor(async () => {
    const presence = await callTool("list_allowed_apps");
    return presence.payload.online === online;
  }, `Presença online=${online}`, 20000);
}

async function waitForStatus(requestId, expected) {
  let latest;
  const deadline = Date.now() + 20000;
  while (Date.now() < deadline) {
    const response = await callTool("get_request_status", { requestId });
    latest = response.payload;
    if (latest.status === expected) {
      return latest;
    }
    if (["succeeded", "denied", "failed"].includes(latest.status)) {
      assert.fail(`Status esperado ${expected}; recebido: ${JSON.stringify(latest)}`);
    }
    await delay(100);
  }
  assert.fail(`Status esperado ${expected}; último: ${JSON.stringify(latest)}`);
}

async function waitFor(condition, description, timeoutMs) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if (await condition()) {
      return;
    }
    await delay(100);
  }
  assert.fail(`Tempo limite: ${description}. Harness: ${harnessOutput}; Worker: ${workerOutput}`);
}

async function callOperation(name, args = {}, requestId = randomUUID()) {
  return callTool(name, { ...args, requestId });
}

async function callTool(name, args = {}) {
  const result = await client.callTool({ name, arguments: args });
  const content = result.content.find(item => item.type === "text");
  assert.ok(content?.text);
  return { payload: JSON.parse(content.text), isError: result.isError === true };
}

async function connectClient() {
  const mcpClient = new Client({ name: "remote-ai-real-agent-e2e", version: "1.0.0" });
  const transport = new StreamableHTTPClientTransport(new URL(`${baseUrl}/mcp`), {
    requestInit: { headers: { Authorization: `Bearer ${mcpToken}` } }
  });
  await mcpClient.connect(transport);
  return mcpClient;
}

function writeDevVars() {
  const mcpMap = JSON.stringify({ [hash(mcpToken)]: deviceId });
  const deviceMap = JSON.stringify({ [deviceId]: hash(deviceToken) });
  writeFileSync(
    devVarsPath,
    `MCP_TOKENS_JSON='${mcpMap}'\nDEVICE_TOKENS_JSON='${deviceMap}'\n`,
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
  await waitFor(async () => {
    if (workerProcess.exitCode !== null) {
      throw new Error(`Wrangler encerrou antes do teste: ${workerOutput}`);
    }
    try {
      const response = await fetch(`${baseUrl}/health`);
      return response.ok;
    } catch {
      return false;
    }
  }, "Inicialização do Worker", 60000);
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
