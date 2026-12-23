import assert from "node:assert/strict";
import { setTimeout as delay } from "node:timers/promises";
import WebSocket from "ws";

const mcpToken = "m".repeat(64);
const deviceToken = "d".repeat(64);
const requestId = crypto.randomUUID();
const socket = new WebSocket("ws://127.0.0.1:8787/agent", {
  headers: {
    Authorization: `Bearer ${deviceToken}`,
    "X-RemoteAi-Device": "pc-teste"
  }
});
let commandCount = 0;
const timeout = setTimeout(() => {
  socket.close();
  console.error("Smoke test excedeu o tempo limite");
  process.exit(1);
}, 10000);

socket.on("message", data => {
  const payload = JSON.parse(data.toString());
  if (payload.type !== "command") {
    return;
  }
  commandCount++;
  setTimeout(() => {
    socket.send(JSON.stringify({
      type: "commandResult",
      requestId: payload.requestId,
      status: "succeeded",
      message: "Aplicativo aberto."
    }));
  }, 500);
});

try {
  await new Promise((resolve, reject) => {
    socket.once("open", resolve);
    socket.once("error", reject);
  });
  socket.send(JSON.stringify({
    type: "hello",
    deviceId: "pc-teste",
    apps: [{ id: "notepad", name: "Bloco de Notas", requiresApproval: true }]
  }));
  await delay(100);

  const apps = await callTool(1, "list_allowed_apps", {});
  assert.equal(apps.online, true);
  assert.equal(apps.apps[0].id, "notepad");

  const pending = await callTool(2, "open_app", {
    appId: "notepad",
    arguments: [],
    requestId
  });
  assert.equal(pending.status, "pending");

  let completed;
  for (let attempt = 0; attempt < 40; attempt++) {
    await delay(100);
    completed = await callTool(30 + attempt, "get_request_status", { requestId });
    if (completed.status === "succeeded") {
      break;
    }
  }
  assert.equal(completed.status, "succeeded");

  const duplicate = await callTool(4, "open_app", {
    appId: "notepad",
    arguments: [],
    requestId
  });
  assert.equal(duplicate.status, "succeeded");
  assert.equal(commandCount, 1);
  console.log("Smoke test aprovado: conexão, pendência, resultado e idempotência.");
} finally {
  clearTimeout(timeout);
  socket.close();
}

async function callTool(id, name, args) {
  const response = await fetch("http://127.0.0.1:8787/mcp", {
    method: "POST",
    headers: {
      Authorization: `Bearer ${mcpToken}`,
      "Content-Type": "application/json",
      Accept: "application/json, text/event-stream",
      "MCP-Protocol-Version": "2025-06-18"
    },
    body: JSON.stringify({
      jsonrpc: "2.0",
      id,
      method: "tools/call",
      params: { name, arguments: args }
    })
  });
  assert.equal(response.status, 200);
  const text = await response.text();
  const data = text.split(/\r?\n/).find(line => line.startsWith("data:"));
  assert.ok(data, text);
  const message = JSON.parse(data.slice(5).trim());
  assert.equal(message.result.isError, false, text);
  return JSON.parse(message.result.content[0].text);
}
