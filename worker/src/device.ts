import { DurableObject } from "cloudflare:workers";
import { isValidDeviceId } from "./auth";
import {
  isRateLimited,
  isValidAppId,
  isValidArguments,
  isValidRequestId,
  isValidStatus,
  parseAppSummaries
} from "./protocol";
import type { AppSummary, Env, StoredCommand } from "./types";

const requestTtlMs = 86400000;
const onlineTimeoutMs = 45000;

export class DeviceDurableObject extends DurableObject<Env> {
  private readonly sockets = new Set<WebSocket>();

  constructor(ctx: DurableObjectState, env: Env) {
    super(ctx, env);
    for (const socket of this.ctx.getWebSockets("agent")) {
      this.sockets.add(socket);
    }
  }

  async fetch(request: Request): Promise<Response> {
    const url = new URL(request.url);
    if (url.pathname === "/agent") {
      return this.acceptAgent(request);
    }
    if (url.pathname === "/apps") {
      return Response.json({
        online: await this.isOnline(Date.now()),
        apps: await this.ctx.storage.get<AppSummary[]>("apps") ?? []
      });
    }
    if (url.pathname === "/commands") {
      return this.openCommand(request);
    }
    if (url.pathname.startsWith("/requests/")) {
      return this.getCommand(decodeURIComponent(url.pathname.slice("/requests/".length)));
    }
    return Response.json({ error: "Rota não encontrada" }, { status: 404 });
  }

  private async acceptAgent(request: Request): Promise<Response> {
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") {
      return new Response("WebSocket esperado", { status: 426 });
    }
    const pair = new WebSocketPair();
    const [client, server] = Object.values(pair) as [WebSocket, WebSocket];
    this.ctx.acceptWebSocket(server, ["agent"]);
    this.sockets.add(server);
    await this.ctx.storage.put("lastSeen", Date.now());
    return new Response(null, { status: 101, webSocket: client });
  }

  async webSocketMessage(socket: WebSocket, message: string | ArrayBuffer): Promise<void> {
    try {
      const text = typeof message === "string" ? message : new TextDecoder().decode(message);
      if (text.length > 65536) {
        socket.close(1009, "Mensagem acima do limite");
        return;
      }
      const payload = JSON.parse(text) as Record<string, unknown>;
      await this.ctx.storage.put("lastSeen", Date.now());
      if (payload.type === "hello") {
        await this.handleHello(socket, payload);
        return;
      }
      if (payload.type === "commandResult") {
        await this.handleResult(payload);
      }
    } catch {
      socket.close(1008, "Mensagem inválida");
    }
  }

  webSocketClose(socket: WebSocket): void {
    this.sockets.delete(socket);
  }

  webSocketError(socket: WebSocket): void {
    this.sockets.delete(socket);
  }

  private async handleHello(socket: WebSocket, payload: Record<string, unknown>): Promise<void> {
    if (!isValidDeviceId(payload.deviceId)) {
      throw new Error("Dispositivo inválido");
    }
    const expectedDeviceId = await this.ctx.storage.get<string>("deviceId");
    if (expectedDeviceId && expectedDeviceId !== payload.deviceId) {
      socket.close(1008, "Dispositivo divergente");
      return;
    }
    const apps = parseAppSummaries(payload.apps);
    if (!apps) {
      throw new Error("Allowlist inválida");
    }
    await this.ctx.storage.put("deviceId", payload.deviceId);
    await this.ctx.storage.put("apps", apps);
  }

  private async handleResult(payload: Record<string, unknown>): Promise<void> {
    if (!isValidRequestId(payload.requestId) || !isValidStatus(payload.status) ||
        typeof payload.message !== "string" || payload.message.length > 2000) {
      throw new Error("Resultado inválido");
    }
    const key = requestKey(payload.requestId);
    const stored = await this.ctx.storage.get<StoredCommand>(key);
    if (!stored || stored.status !== "pending") {
      return;
    }
    const updated: StoredCommand = {
      ...stored,
      status: payload.status,
      message: payload.message,
      updatedAt: Date.now()
    };
    await this.ctx.storage.put(key, updated);
  }

  private async openCommand(request: Request): Promise<Response> {
    if (request.method !== "POST") {
      return Response.json({ error: "Método não permitido" }, { status: 405 });
    }
    const text = await request.text();
    if (text.length > 16384) {
      return Response.json({ error: "Requisição acima do limite" }, { status: 413 });
    }
    let payload: Record<string, unknown>;
    try {
      payload = JSON.parse(text) as Record<string, unknown>;
    } catch {
      return Response.json({ error: "JSON inválido" }, { status: 400 });
    }
    if (!isValidRequestId(payload.requestId) || !isValidAppId(payload.appId) || !isValidArguments(payload.arguments)) {
      return Response.json({ error: "Comando inválido" }, { status: 400 });
    }

    const now = Date.now();
    const key = requestKey(payload.requestId);
    const existing = await this.ctx.storage.get<StoredCommand>(key);
    if (existing && now - existing.updatedAt < requestTtlMs) {
      return Response.json(existing, { status: existing.status === "pending" ? 202 : 200 });
    }
    if (existing) {
      await this.ctx.storage.delete(key);
    }

    const timestamps = (await this.ctx.storage.get<number[]>("rateLimit") ?? [])
      .filter(timestamp => now - timestamp < 60000);
    if (isRateLimited(timestamps, now)) {
      return Response.json({ error: "Limite de comandos excedido" }, { status: 429 });
    }
    await this.ctx.storage.put("rateLimit", [...timestamps, now]);

    if (!await this.isOnline(now)) {
      return Response.json({ error: "PC offline" }, { status: 503 });
    }

    const stored: StoredCommand = {
      requestId: payload.requestId,
      appId: payload.appId,
      arguments: payload.arguments,
      status: "pending",
      message: "Aguardando aprovação no Windows.",
      createdAt: now,
      updatedAt: now
    };
    await this.ctx.storage.put(key, stored);
    const command = JSON.stringify({
      type: "command",
      requestId: stored.requestId,
      appId: stored.appId,
      arguments: stored.arguments
    });
    for (const socket of this.sockets) {
      if (socket.readyState !== 1) {
        continue;
      }
      try {
        socket.send(command);
        return Response.json(stored, { status: 202 });
      } catch {
      }
    }

    const failed: StoredCommand = { ...stored, status: "failed", message: "PC offline.", updatedAt: Date.now() };
    await this.ctx.storage.put(key, failed);
    return Response.json(failed, { status: 503 });
  }

  private async getCommand(requestId: string): Promise<Response> {
    if (!isValidRequestId(requestId)) {
      return Response.json({ error: "Requisição inválida" }, { status: 400 });
    }
    const key = requestKey(requestId);
    const stored = await this.ctx.storage.get<StoredCommand>(key);
    if (!stored) {
      return Response.json({ error: "Requisição não encontrada" }, { status: 404 });
    }
    if (Date.now() - stored.updatedAt >= requestTtlMs) {
      await this.ctx.storage.delete(key);
      return Response.json({ error: "Requisição expirada" }, { status: 404 });
    }
    return Response.json(stored);
  }

  private async isOnline(now: number): Promise<boolean> {
    const lastSeen = await this.ctx.storage.get<number>("lastSeen") ?? 0;
    return this.sockets.size > 0 && now - lastSeen <= onlineTimeoutMs;
  }
}

function requestKey(requestId: string): string {
  return `request:${requestId}`;
}
