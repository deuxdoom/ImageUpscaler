import { lstat, readdir, rm } from "node:fs/promises";
import path from "node:path";

export const taskTemp = process.env.IMAGEUPSCALER_TEMP;
if (!taskTemp || !path.isAbsolute(taskTemp) || path.basename(taskTemp) !== "ImageUpscaler") {
  throw Error("Load tools/Environment.ps1 before running browser tools.");
}

export async function assertWorkspacePath(target, boundary = taskTemp) {
  const full = path.resolve(target), root = path.resolve(boundary);
  if (root === path.parse(root).root || !full.toLowerCase().startsWith(root.toLowerCase() + path.sep)) throw Error(`Unsafe workspace path: ${full}`);
  for (let current = full; ; current = path.dirname(current)) {
    try { if ((await lstat(current)).isSymbolicLink()) throw Error(`Linked workspace path: ${current}`); }
    catch (error) { if (error.code !== "ENOENT") throw error; }
    if (current === path.dirname(current)) break;
  }
  return full;
}

export async function removeWorkspace(target, boundary) {
  const full = await assertWorkspacePath(target, boundary);
  async function inspect(folder) {
    const info = await lstat(folder);
    if (info.isSymbolicLink()) throw Error(`Linked workspace content: ${folder}`);
    if (info.isDirectory()) for (const entry of await readdir(folder)) await inspect(path.join(folder, entry));
  }
  try { await inspect(full); } catch (error) { if (error.code === "ENOENT") return; throw error; }
  await rm(full, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 });
}
