import { createMcpHandler, McpServer } from "@modelcontextprotocol/server";
import { z } from "zod";
import { authenticateDevice, authenticateMcp, unauthorized } from "./auth";
import { maxFileBytes, maxTransportBytes, toolText } from "./protocol";
import type { DeviceStub, Env } from "./types";

export { DeviceDurableObject } from "./device";

const requestIdSchema = z.string().regex(/^[A-Za-z0-9-]{1,128}$/);
const appIdSchema = z.string().regex(/^[a-z0-9][a-z0-9-]{0,63}$/);
const pathSchema = z.string().min(1).max(1024).refine(value => !value.includes("\0"));
const contentSchema = z.string().max(maxFileBytes).refine(value => !value.includes("\0"));
const processIdSchema = z.number().int().positive().max(2147483647);
const argumentsSchema = z.array(
  z.string().max(maxFileBytes).refine(value => !value.includes("\0"))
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
    if (contentLength > maxTransportBytes) {
      return Response.json({ error: "Requisição acima do limite" }, { status: 413 });
    }

    const stub = env.DEVICE.getByName(deviceId);
    const handler = createMcpHandler(() => createServer(stub), {
      maxRequestBodySize: maxTransportBytes,
      keepAliveMs: 0
    });
    return handler.fetch(request);
  }
} satisfies ExportedHandler<Env>;

function createServer(stub: DeviceStub): McpServer {
  const server = new McpServer({ name: "remote-ai", version: "0.2.0" });
  server.registerTool(
    "list_allowed_apps",
    {
      title: "Listar capacidades permitidas",
      description: "Lista aplicativos, operações e pastas liberadas no PC, além da presença.",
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
      description: "Solicita a abertura de um aplicativo no PC. A execução depende da allowlist e, quando configurada, da aprovação local.",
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
      title: "Consultar status da operação",
      description: "Consulta o estado e o resultado de uma operação previamente solicitada.",
      inputSchema: z.object({ requestId: requestIdSchema }),
      annotations: { readOnlyHint: true, openWorldHint: false }
    },
    async ({ requestId }) => {
      const response = await stub.fetch(`https://device/requests/${encodeURIComponent(requestId)}`);
      return toolText(await responseJson(response), !response.ok);
    }
  );
  server.registerTool(
    "get_system_info",
    {
      title: "Consultar informações do sistema",
      description: "Obtém SO, CPU, memória e interfaces de rede sem expor credenciais.",
      inputSchema: z.object({ requestId: requestIdSchema.optional() }),
      annotations: { readOnlyHint: true, openWorldHint: false }
    },
    async ({ requestId }) => operate(stub, "get_system_info", [], requestId, true)
  );
  server.registerTool(
    "list_processes",
    {
      title: "Listar processos",
      description: "Lista ID, nome e sessão dos processos, sem linha de comando.",
      inputSchema: z.object({ requestId: requestIdSchema.optional() }),
      annotations: { readOnlyHint: true, openWorldHint: false }
    },
    async ({ requestId }) => operate(stub, "list_processes", [], requestId, true)
  );
  server.registerTool(
    "stop_process",
    {
      title: "Encerrar processo",
      description: "Solicita o encerramento de um processo não protegido, sempre com aprovação local.",
      inputSchema: z.object({ processId: processIdSchema, requestId: requestIdSchema.optional() }),
      annotations: { readOnlyHint: false, destructiveHint: true, idempotentHint: true, openWorldHint: false }
    },
    async ({ processId, requestId }) => operate(stub, "stop_process", [String(processId)], requestId, false)
  );
  server.registerTool(
    "list_directory",
    {
      title: "Listar diretório",
      description: "Lista até 200 entradas de um diretório dentro das pastas liberadas.",
      inputSchema: z.object({ path: pathSchema, requestId: requestIdSchema.optional() }),
      annotations: { readOnlyHint: true, openWorldHint: false }
    },
    async ({ path, requestId }) => operate(stub, "list_directory", [path], requestId, true)
  );
  server.registerTool(
    "read_file",
    {
      title: "Ler arquivo",
      description: "Lê um arquivo UTF-8 de até 1 MiB dentro das pastas liberadas, com aprovação local.",
      inputSchema: z.object({ path: pathSchema, requestId: requestIdSchema.optional() }),
      annotations: { readOnlyHint: true, openWorldHint: false }
    },
    async ({ path, requestId }) => operate(stub, "read_file", [path], requestId, false)
  );
  server.registerTool(
    "write_file",
    {
      title: "Gravar arquivo",
      description: "Cria ou substitui um arquivo UTF-8 de até 1 MiB dentro das pastas liberadas, com aprovação local.",
      inputSchema: z.object({
        path: pathSchema,
        content: contentSchema,
        requestId: requestIdSchema.optional()
      }),
      annotations: { readOnlyHint: false, destructiveHint: true, idempotentHint: true, openWorldHint: false }
    },
    async ({ path, content, requestId }) => operate(stub, "write_file", [path, content], requestId, false)
  );
  server.registerTool(
    "delete_file",
    {
      title: "Excluir arquivo",
      description: "Exclui somente um arquivo dentro das pastas liberadas, com aprovação local e sem recursão.",
      inputSchema: z.object({ path: pathSchema, requestId: requestIdSchema.optional() }),
      annotations: { readOnlyHint: false, destructiveHint: true, idempotentHint: true, openWorldHint: false }
    },
    async ({ path, requestId }) => operate(stub, "delete_file", [path], requestId, false)
  );
  return server;
}

async function operate(
  stub: DeviceStub,
  operation: string,
  args: string[],
  requestId: string | undefined,
  waitForResult: boolean
) {
  const id = requestId ?? crypto.randomUUID();
  const response = await stub.fetch("https://device/commands", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ requestId: id, appId: operation, arguments: args })
  });
  const initial = await responseJson(response);
  if (!waitForResult || !response.ok || !isRecord(initial) || initial.status !== "pending") {
    return toolText(initial, !response.ok);
  }

  for (let attempt = 0; attempt < 40; attempt++) {
    await new Promise(resolve => setTimeout(resolve, 50));
    const statusResponse = await stub.fetch(`https://device/requests/${encodeURIComponent(id)}`);
    const current = await responseJson(statusResponse);
    if (!statusResponse.ok) {
      return toolText(current, true);
    }
    if (isRecord(current) && typeof current.status === "string" && current.status !== "pending") {
      return toolText(current, false);
    }
  }
  return toolText(initial, false);
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

async function responseJson(response: Response): Promise<unknown> {
  try {
    return await response.json();
  } catch {
    return { error: "Resposta inválida do dispositivo" };
  }
}
