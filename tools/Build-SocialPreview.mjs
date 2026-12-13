// Renders the GitHub social preview (1280x640) from tools/social-preview.html with headless Chrome.
// Inputs are the app's real 2x UI captures from the UI tests; browser state stays in the temporary folder.
import { spawn } from "node:child_process";
import { readFile, writeFile, mkdir, rm, stat } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { taskTemp, assertWorkspacePath, removeWorkspace } from "./WorkspacePaths.mjs";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const scratch = path.join(taskTemp, "social-preview");
const profile = path.join(scratch, `profile-${Date.now()}`);
const media = path.join(root, "docs", "site", "media");
await assertWorkspacePath(media, root);
await assertWorkspacePath(scratch);
const version = (await readFile(path.join(root, "src", "ImageUpscaler.csproj"), "utf8")).match(/<Version>([^<]+)<\/Version>/)[1];
const check = '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x=".5" y=".5" width="23" height="23" rx="7" fill="#20242D" stroke="#2B303B"/><path d="M7 12.4l3.1 3.1L17.2 8.4" fill="none" stroke="#8AE2C6" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"/></svg>';
const variants = [
  { lang: "en", output: "social-preview", shot: "ui-english.png", tagline: "Small images, made sharper.", sub: "AI image upscaler for Windows",
    features: ["Up to 8× AI upscaling", "Photo · Illustration · Faithful · Pixel art", "Transparency preserved", "Offline, one portable EXE"] },
  { lang: "ko", output: "social-preview-ko", shot: "ui-korean.png", tagline: "작은 이미지, 더 선명하게.", sub: "Windows용 AI 이미지 업스케일러",
    features: ["최대 8배 AI 업스케일링", "사진 · 일러스트 · 원본 보존 · 픽셀아트", "투명 배경까지 그대로", "오프라인 · 단일 포터블 EXE"] }
];
const escape = text => text.replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

await mkdir(profile, { recursive: true });
const template = await readFile(path.join(root, "tools", "social-preview.html"), "utf8");
const icon = "data:image/svg+xml;base64," + (await readFile(path.join(root, "assets", "branding", "app-icon.svg"))).toString("base64");
const env = { ...process.env, TEMP: scratch, TMP: scratch, TMPDIR: scratch, APPDATA: path.join(scratch, "appdata"), LOCALAPPDATA: path.join(scratch, "localappdata") };
await Promise.all([mkdir(env.APPDATA, {recursive:true}), mkdir(env.LOCALAPPDATA, {recursive:true})]);
const browser = spawn(process.env.CHROME_PATH || "C:/Program Files/Google/Chrome/Application/chrome.exe", [
  "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-background-networking",
  "--disable-component-update", "--disable-sync", "--disable-extensions", "--disable-breakpad", "--disable-crash-reporter", "--no-service-autorun", "--allow-file-access-from-files",
  "--remote-debugging-port=0", `--user-data-dir=${profile}`, "about:blank"
], { env, windowsHide: true, stdio: "ignore" });
let socket;
let launchError;
browser.on("error", error => { launchError = error; });
const results = [];
try {
  let port;
  for (const deadline = Date.now() + 15000; !port && Date.now() < deadline;) {
    if (launchError) throw launchError;
    if (browser.exitCode !== null) throw Error(`Chrome exited with ${browser.exitCode}`);
    try { port = (await readFile(path.join(profile, "DevToolsActivePort"), "utf8")).split("\n")[0]; }
    catch { await new Promise(resolve => setTimeout(resolve, 100)); }
  }
  if (!port) throw Error("Chrome did not provide a debug port");
  const pages = await (await fetch(`http://127.0.0.1:${port}/json/list`, {signal:AbortSignal.timeout(10000)})).json();
  socket = new WebSocket(pages.find(page => page.type === "page").webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { const timer=setTimeout(()=>reject(Error("CDP connection timeout")),15000); socket.addEventListener("open", () => {clearTimeout(timer);resolve();}, { once: true }); socket.addEventListener("error", error => {clearTimeout(timer);reject(error);}, { once: true }); });
  let sequence = 0; const pending = new Map();
  socket.addEventListener("message", event => {
    const message = JSON.parse(event.data); const request = pending.get(message.id);
    if (!request) return; pending.delete(message.id); clearTimeout(request.timer);
    if (message.error) request.reject(Error(message.error.message)); else request.resolve(message.result);
  });
  const call = (method, params = {}) => new Promise((resolve, reject) => { const id = ++sequence; const timer=setTimeout(()=>{pending.delete(id);reject(Error(`CDP timeout: ${method}`));},15000); pending.set(id, { resolve, reject, timer }); socket.send(JSON.stringify({ id, method, params })); });
  const evaluate = async expression => { const result = await call("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true }); if (result.exceptionDetails) throw Error(JSON.stringify(result.exceptionDetails)); return result.result.value; };
  await call("Page.enable"); await call("Runtime.enable");
  await call("Emulation.setDeviceMetricsOverride", { width: 1280, height: 640, deviceScaleFactor: 1, mobile: false });
  for (const variant of variants) {
    const html = template
      .replaceAll("@@LANG@@", variant.lang)
      .replaceAll("@@FONT_REGULAR@@", pathToFileURL(path.join(root, "assets", "fonts", "Pretendard-Regular.otf")).href)
      .replaceAll("@@FONT_SEMIBOLD@@", pathToFileURL(path.join(root, "assets", "fonts", "Pretendard-SemiBold.otf")).href)
      .replaceAll("@@ICON@@", icon)
      .replaceAll("@@SHOT@@", pathToFileURL(path.join(root, "tools", "reports", variant.shot)).href)
      .replaceAll("@@TAGLINE@@", escape(variant.tagline))
      .replaceAll("@@SUB@@", escape(variant.sub))
      .replaceAll("@@FEATURES@@", variant.features.map(text => `<li>${check}<span>${escape(text)}</span></li>`).join(""))
      .replaceAll("@@META@@", `WINDOWS 10/11 · X64 · V${escape(version)}`);
    const page = path.join(scratch, `${variant.output}.html`);
    await writeFile(page, html);
    await call("Page.navigate", { url: pathToFileURL(page).href });
    await evaluate("new Promise(resolve => { const ready = () => Promise.all([document.fonts.ready, ...[...document.images].map(image => image.decode())]).then(() => resolve(true)); document.readyState === 'complete' ? ready() : addEventListener('load', ready, { once: true }); })");
    // Every visible element of the card must sit inside the template's 80px safe border.
    const layout = await evaluate(`(() => { const outside = [...document.querySelectorAll('.safe *')].map(element => [element, element.getBoundingClientRect()]).filter(([, box]) => box.width && (box.left < 80 || box.top < 80 || box.right > 1200.5 || box.bottom > 560.5)).map(([element, box]) => element.tagName + ' ' + Math.round(box.left) + ',' + Math.round(box.top) + ',' + Math.round(box.right) + ',' + Math.round(box.bottom)); return { outside, fonts: [...document.fonts].map(font => font.status) }; })()`);
    if (layout.outside.length || layout.fonts.some(status => status !== "loaded")) throw Error(`${variant.output}: ${JSON.stringify(layout)}`);
    let format = "png";
    let shot = Buffer.from((await call("Page.captureScreenshot", { format })).data, "base64");
    // GitHub accepts social previews under 1 MB.
    if (shot.length > 1_000_000) { format = "jpeg"; shot = Buffer.from((await call("Page.captureScreenshot", { format, quality: 92 })).data, "base64"); }
    const target = path.join(media, `${variant.output}.${format === "png" ? "png" : "jpg"}`);
    await rm(path.join(media, `${variant.output}.${format === "png" ? "jpg" : "png"}`), { force: true });
    await writeFile(target, shot);
    results.push(`${path.relative(root, target)} (${Math.round((await stat(target)).size / 1024)} KiB)`);
  }
} finally {
  try { socket?.close(); } catch { }
  browser.kill();
  await new Promise(resolve => { if (browser.exitCode !== null || launchError) resolve(); else { browser.once("exit", resolve); setTimeout(resolve, 3000); } });
  await removeWorkspace(scratch);
}
console.log("Social preview: " + results.join(", "));
