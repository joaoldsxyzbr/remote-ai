import type { DeviceDurableObject } from "./device";

export interface Env {
  MCP_TOKENS_JSON: string;
  DEVICE_TOKENS_JSON: string;
  DEVICE: DurableObjectNamespace<DeviceDurableObject>;
}

export type DeviceStub = DurableObjectStub<DeviceDurableObject>;

export interface AppSummary {
  id: string;
  name: string;
  requiresApproval: boolean;
}

export type CommandStatus = "pending" | "succeeded" | "denied" | "failed";

export interface StoredCommand {
  requestId: string;
  appId: string;
  arguments: string[];
  status: CommandStatus;
  message: string;
  createdAt: number;
  updatedAt: number;
  argumentsChunkCount?: number;
  result?: unknown;
  resultChunkCount?: number;
}
