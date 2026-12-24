export const storageChunkCharacters = 16000;

export function chunkString(value: string, size = storageChunkCharacters): string[] {
  if (!Number.isSafeInteger(size) || size < 2) {
    throw new Error("Tamanho de bloco inválido");
  }
  const chunks: string[] = [];
  let start = 0;
  while (start < value.length) {
    let end = Math.min(start + size, value.length);
    if (end < value.length) {
      const last = value.charCodeAt(end - 1);
      const next = value.charCodeAt(end);
      if (last >= 0xd800 && last <= 0xdbff && next >= 0xdc00 && next <= 0xdfff) {
        end--;
      }
    }
    chunks.push(value.slice(start, end));
    start = end;
  }
  return chunks;
}

export async function writeChunks(
  storage: DurableObjectStorage,
  key: string,
  value: string
): Promise<number> {
  const chunks = chunkString(value);
  if (chunks.length > 1024) {
    throw new Error("Quantidade de blocos excedida");
  }
  const attempted: string[] = [];
  try {
    for (let index = 0; index < chunks.length; index++) {
      const chunkKey = `${key}:${index}`;
      attempted.push(chunkKey);
      await storage.put(chunkKey, chunks[index]);
    }
    return chunks.length;
  } catch (error) {
    for (const chunkKey of attempted) {
      try {
        await storage.delete(chunkKey);
      } catch {
      }
    }
    throw error;
  }
}

export async function readChunks(
  storage: DurableObjectStorage,
  key: string,
  count: number
): Promise<string> {
  if (!Number.isInteger(count) || count < 1 || count > 1024) {
    throw new Error("Quantidade de blocos inválida");
  }
  const parts: string[] = [];
  for (let index = 0; index < count; index++) {
    const part = await storage.get<string>(`${key}:${index}`);
    if (part === undefined) {
      throw new Error("Bloco de dados ausente");
    }
    parts.push(part);
  }
  return parts.join("");
}

export async function deleteChunks(
  storage: DurableObjectStorage,
  key: string,
  count: number | undefined
): Promise<void> {
  if (count === undefined) {
    return;
  }
  if (!Number.isSafeInteger(count) || count < 0 || count > 1024) {
    throw new Error("Quantidade de blocos inválida");
  }
  for (let index = 0; index < count; index++) {
    await storage.delete(`${key}:${index}`);
  }
}
