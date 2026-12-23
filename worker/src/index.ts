import { createMcpHandler, McpServer } from "@modelcontextprotocol/server";
import { z } from "zod";
import { authenticateDevice, authenticateMcp, unauthorized } from "./auth";
import { toolText } from "./protocol";
import type { DeviceStub, Env } from "./types";

export { DeviceDurableObject } from "./device";

const requestIdSchema = z.string().regex(/^[A-Za-z0-9-]{1,128}$/);
const appIdSchema = z.string().regex(/^[a-z0-9][a-z0-9-]{0,63}$/);
const argumentsSchema = z.array(
  z.string().max(1024).refine(value => !value.includes("\0"))
).max(32);

export default {
  async fetch(request: Request, env: Env, _ctx: ExecutionContext): Promise<Response> {
    const url = new URL(request.url);
    if (url.pathname === "/health") {
      return Response.json({ ok: true, service: "remote-ai" });
    }
    if (url.pathname === "/agent") {
      const deviceId = await authenticateDevice(request, env);
      if (!deviceId) {
        return unauthorized();
      }
      return env.DEVICE.getByName(deviceId).fetch(request);
    }
    if (url.pathname !== "/mcp") {
      return Response.json({ error: "Rota não encontrada" }, { status: 404 });
    }

    const deviceId = await authenticateMcp(request, env);
    if (!deviceId) {
      return unauthorized();
    }
    const contentLength = Number(request.headers.get("Content-Length") ?? 0);
    if (contentLength > 32768) {
      return Response.json({ error: "Requisição acima do limite" }, { status: 413 });
    }

    const stub = env.DEVICE.getByName(deviceId);
    const handler = createMcpHandler(() => createServer(stub), {
      maxRequestBodySize: 32768,
      keepAliveMs: 0
    });
    return handler.fetch(request);
  }
} satisfies ExportedHandler<Env>;

function createServer(stub: DeviceStub): McpServer {
  const server = new McpServer({ name: "remote-ai", version: "0.1.0" });
  server.registerTool(
    "list_allowed_apps",
    {
      title: "Listar aplicativos permitidos",
      description: "Lista os aplicativos allowlistados no PC e informa se ele está online.",
      annotations: { readOnlyHint: true, openWorldHint: false }
    },
    async () => {
      const response = await stub.fetch("https://device/apps");
      return toolText(await responseJson(response), !response.ok);
    }
  );
  server.registerTool(
    "open_app",
    {
      title: "Abrir aplicativo allowlistado",
      description: "Solicita a abertura de um aplicativo no PC. A execução depende da allowlist e da aprovação local.",
      inputSchema: z.object({
        appId: appIdSchema,
        arguments: argumentsSchema.optional(),
        requestId: requestIdSchema.optional()
      }),
      annotations: { readOnlyHint: false, destructiveHint: false, idempotentHint: true, openWorldHint: false }
    },
    async ({ appId, arguments: args, requestId }) => {
      const response = await stub.fetch("https://device/commands", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          requestId: requestId ?? crypto.randomUUID(),
          appId,
          arguments: args ?? []
        })
      });
      return toolText(await responseJson(response), !response.ok);
    }
  );
  server.registerTool(
    "get_request_status",
    {
      title: "Consultar status da solicitação",
      description: "Consulta o estado de uma abertura previamente solicitada.",
      inputSchema: z.object({ requestId: requestIdSchema }),
      annotations: { readOnlyHint: true, openWorldHint: false }
    },
    async ({ requestId }) => {
      const response = await stub.fetch(`https://device/requests/${encodeURIComponent(requestId)}`);
      return toolText(await responseJson(response), !response.ok);
    }
  );
  return server;
}

async function responseJson(response: Response): Promise<unknown> {
  try {
    return await response.json();
  } catch {
    return { error: "Resposta inválida do dispositivo" };
  }
}
