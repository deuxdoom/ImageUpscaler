// Offline Chrome verification. All writable browser state stays in the task's temporary folder.
import { spawn } from "node:child_process";
import { readFile, writeFile, mkdir, rm } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { createHash } from "node:crypto";
import { taskTemp, assertWorkspacePath, removeWorkspace } from "./WorkspacePaths.mjs";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const scratch = path.join(taskTemp, "site-verification");
const profile = path.join(scratch, `profile-${Date.now()}`);
await assertWorkspacePath(scratch);
await assertWorkspacePath(path.join(root, "tools/reports"), root);
await rm(path.join(root, "tools/reports/verification-site.json"), {force:true});
await mkdir(profile, { recursive: true });
const env = { ...process.env, TEMP: scratch, TMP: scratch, TMPDIR: scratch, APPDATA: path.join(scratch, "appdata"), LOCALAPPDATA: path.join(scratch, "localappdata") };
await Promise.all([mkdir(env.APPDATA, {recursive:true}), mkdir(env.LOCALAPPDATA, {recursive:true})]);
const processHandle = spawn(process.env.CHROME_PATH || "C:/Program Files/Google/Chrome/Application/chrome.exe", [
  "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-background-networking",
  "--disable-component-update", "--disable-sync", "--disable-breakpad", "--disable-crash-reporter", "--no-service-autorun", "--disable-extensions",
  "--remote-debugging-port=0", `--user-data-dir=${profile}`, "about:blank"
], { env, windowsHide: true, stdio: ["ignore", "ignore", "pipe"] });
let browserLog = "";
let launchError;
processHandle.on("error", error => { launchError = error; });
processHandle.stderr.on("data", data => { browserLog = (browserLog + data.toString()).slice(-5000); });
let socket;
const checks = [];
const scriptErrors = [];
const externalRequests = [];
async function removeProfile() {
  await removeWorkspace(profile, scratch);
}
try {
  let port;
  const deadline = Date.now() + 15000;
  while (!port && Date.now() < deadline) {
    if (launchError) throw launchError;
    if (processHandle.exitCode !== null) throw Error(`Chrome exited with ${processHandle.exitCode}: ${browserLog}`);
    try { port = (await readFile(path.join(profile, "DevToolsActivePort"), "utf8")).split("\n")[0]; }
    catch { await new Promise(resolve => setTimeout(resolve, 100)); }
  }
  if (!port) throw Error(`Chrome did not provide a debug port (exit ${processHandle.exitCode}): ${browserLog}`);
  const pages = await (await fetch(`http://127.0.0.1:${port}/json/list`, {signal:AbortSignal.timeout(10000)})).json();
  socket = new WebSocket(pages.find(page => page.type === "page").webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { const timer=setTimeout(()=>reject(Error("CDP connection timeout")),15000); socket.addEventListener("open", () => {clearTimeout(timer);resolve();}, { once: true }); socket.addEventListener("error", error => {clearTimeout(timer);reject(error);}, { once: true }); });
  let sequence = 0;
  const pending = new Map();
  socket.addEventListener("message", event => {
    const message = JSON.parse(event.data);
    if (message.method === "Runtime.exceptionThrown") scriptErrors.push(message.params.exceptionDetails.text);
    if (message.method === "Network.requestWillBeSent" && /^https?:/.test(message.params.request.url)) externalRequests.push(message.params.request.url);
    const request = pending.get(message.id);
    if (!request) return;
    pending.delete(message.id); clearTimeout(request.timer);
    if (message.error) request.reject(Error(message.error.message)); else request.resolve(message.result);
  });
  function call(method, params = {}) {
    return new Promise((resolve, reject) => {
      const id = ++sequence;
      const timer = setTimeout(() => { pending.delete(id); reject(Error(`CDP timeout: ${method}`)); }, 15000);
      pending.set(id, { resolve, reject, timer }); socket.send(JSON.stringify({ id, method, params }));
    });
  }
  async function evaluate(expression) {
    const result = await call("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
    if (result.exceptionDetails) throw Error(JSON.stringify(result.exceptionDetails));
    return result.result.value;
  }
  async function check(name, action) {
    try { const detail = await action(); checks.push({ Name: name, Passed: true, ...(detail ? { Detail: detail } : {}) }); }
    catch (error) { checks.push({ Name: name, Passed: false, Detail: error.message }); }
  }
  const assert = (condition, message) => { if (!condition) throw Error(message); };
  const settle = () => evaluate("new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))");
  await call("Page.enable"); await call("Runtime.enable"); await call("Network.enable");
  await call("Network.setBlockedURLs", { urls: ["http://*", "https://*"] });
  // Korean assertions run on the Korean page regardless of the test browser language.
  await call("Page.navigate", { url: pathToFileURL(path.join(root, "docs", "index.html")).href + "?lang=ko" });
  await evaluate("new Promise(resolve => { if (document.readyState === 'complete') resolve(); else window.addEventListener('load', resolve, {once:true}); })");
  await evaluate("Promise.all([document.fonts.ready,...[...document.images].map(image=>{image.loading='eager';return image.decode();})]).then(()=>true)");

  await check("offline fonts/images are embedded and load", async () => {
    const status = await evaluate("({fonts:[...document.fonts].map(f=>f.status),images:[...document.images].map(i=>({ok:i.complete&&i.naturalWidth>0,embedded:i.src.startsWith('data:')})),horizontal:document.documentElement.scrollWidth})");
    assert(status.fonts.length === 2 && status.fonts.every(value => value === "loaded"), "Web fonts did not load");
    assert(status.images.every(image => image.ok && image.embedded), "Image missing or externally loaded");
    assert(externalRequests.length === 0, "Page requested external resources");
  });
  for (const width of [320, 390, 720, 1024, 1440]) {
    await check(`responsive layout at ${width}px`, async () => {
      await call("Emulation.setDeviceMetricsOverride", { width, height: 950, deviceScaleFactor: 1, mobile: false }); await settle();
      const result = await evaluate(`(()=>{
        const width=document.documentElement.clientWidth;
        const overflow=[...document.querySelectorAll('button,input,a.button,.mode-button,.hash-value,.demo-toolbar')].filter(element=>{
          const box=element.getBoundingClientRect();return box.width>0&&(box.left<-.5||box.right>width+.5);
        }).map(element=>element.id||element.className);
        return {width,scroll:document.documentElement.scrollWidth,overflow};
      })()`);
      assert(result.scroll <= result.width + 1 && result.overflow.length === 0, JSON.stringify(result));
    });
  }
  await check("start cards keep consistent typography in Korean/English and mobile/desktop", async () => {
    try {
      for (const language of ["ko", "en"]) for (const width of [390, 1440]) {
        await call("Emulation.setDeviceMetricsOverride", { width, height: 950, deviceScaleFactor: 1, mobile: false });
        await evaluate(`document.querySelector('[data-lang="${language}"]').click()`); await settle();
        const cards = await evaluate(`([...document.querySelectorAll('#start .steps li,#start .workflow > div')].map(card=>{
          const title=getComputedStyle(card.querySelector('h3')),body=getComputedStyle(card.querySelector('p'));
          return {title:title.fontSize,body:body.fontSize,inline:[...card.querySelectorAll('p code')].every(code=>getComputedStyle(code).fontSize===body.fontSize&&getComputedStyle(code).fontFamily===body.fontFamily)};
        }))`);
        assert(cards.length===6 && new Set(cards.map(card=>card.title)).size===1 && new Set(cards.map(card=>card.body)).size===1 && cards.every(card=>card.inline), `${language}/${width}: ${JSON.stringify(cards)}`);
      }
    } finally {
      await evaluate("document.querySelector('[data-lang=\"ko\"]').click()");
      await call("Emulation.setDeviceMetricsOverride", { width: 1440, height: 950, deviceScaleFactor: 1, mobile: false });
    }
  });
  await call("DOM.enable"); await call("CSS.enable");
  for (const motion of ["no-preference", "reduce"]) await check(`start-card hover animates with prefers-reduced-motion=${motion}`, async () => {
    await call("Emulation.setEmulatedMedia", { features: [{ name: "prefers-reduced-motion", value: motion }] });
    const { root: documentNode } = await call("DOM.getDocument");
    const { nodeIds } = await call("DOM.querySelectorAll", { nodeId: documentNode.nodeId, selector: "#start .steps li,#start .workflow > div" });
    try {
      for (const nodeId of nodeIds) await call("CSS.forcePseudoState", { nodeId, forcedPseudoClasses: ["hover"] });
      const result = await evaluate(`new Promise(resolve=>setTimeout(()=>resolve({reduced:matchMedia('(prefers-reduced-motion:reduce)').matches,cards:[...document.querySelectorAll('#start .steps li,#start .workflow > div')].map(card=>({moving:card.getAnimations().some(animation=>animation instanceof CSSTransition),transform:getComputedStyle(card).transform,duration:getComputedStyle(card).transitionDuration}))}),70))`);
      assert(result.reduced===(motion==="reduce") && result.cards.length===6 && result.cards.every(card=>card.moving&&card.transform!=="none"&&card.duration.split(',').some(value=>parseFloat(value)>0)), JSON.stringify(result));
      return result;
    } finally {
      for (const nodeId of nodeIds) await call("CSS.forcePseudoState", { nodeId, forcedPseudoClasses: [] });
      await call("Emulation.setEmulatedMedia", { features: [] });
      await evaluate("new Promise(resolve=>setTimeout(resolve,280))");
    }
  });
  await evaluate("document.querySelector('#start').scrollIntoView({block:'start',behavior:'instant'})"); await settle();
  const startCards = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-start.png"), Buffer.from(startCards.data, "base64"));
  await check("hero comparison uses the 240x180 artwork and its 4x image AI result", async () => {
    const result = await evaluate("[...document.querySelectorAll('#compare img')].map(image=>[image.naturalWidth,image.naturalHeight])");
    assert(JSON.stringify(result) === JSON.stringify([[960, 720], [240, 180]]), `Incorrect hero sizes: ${JSON.stringify(result)}`);
  });
  await check("English toggle leaves no Korean text or labels and restores Korean", async () => {
    const result = await evaluate(`(()=>{
      document.querySelector('[data-lang="en"]').click();
      const hangul=/[\\uac00-\\ud7a3]/;
      const text=[...document.querySelectorAll('body *')].filter(element=>!['SCRIPT','STYLE'].includes(element.tagName)&&!element.closest('.font-license pre')&&[...element.childNodes].some(node=>node.nodeType===3&&hangul.test(node.textContent))).map(element=>element.textContent.trim().slice(0,40));
      const labels=[...document.querySelectorAll('[alt],[aria-label],meta[content]')].filter(element=>hangul.test((element.getAttribute('alt')||'')+(element.getAttribute('aria-label')||'')+(element.getAttribute('content')||''))).map(element=>element.outerHTML.slice(0,90));
      return {lang:document.documentElement.lang,title:document.title,hero:document.querySelector('#hero-title').textContent,mode:document.querySelector('#mode-description').textContent,pressed:document.querySelector('[data-lang="en"]').getAttribute('aria-pressed'),text,labels};
    })()`);
    assert(result.lang === "en" && result.pressed === "true" && /^ImageUpscaler/.test(result.title) && result.hero.startsWith("Small images") && result.mode.startsWith("Restores") && result.text.length === 0 && result.labels.length === 0, JSON.stringify(result));
    for (const width of [320, 390, 1024]) {
      await call("Emulation.setDeviceMetricsOverride", { width, height: 950, deviceScaleFactor: 1, mobile: false }); await settle();
      const layout = await evaluate("({width:document.documentElement.clientWidth,scroll:document.documentElement.scrollWidth,switchVisible:document.querySelector('.lang-switch').getBoundingClientRect().right<=document.documentElement.clientWidth})");
      assert(layout.scroll <= layout.width + 1 && layout.switchVisible, `English layout at ${width}px: ${JSON.stringify(layout)}`);
    }
    await call("Emulation.setDeviceMetricsOverride", { width: 1440, height: 950, deviceScaleFactor: 1, mobile: false });
    const back = await evaluate("(()=>{document.querySelector('[data-lang=\"ko\"]').click();return {lang:document.documentElement.lang,hero:document.querySelector('#hero-title').textContent,mode:document.querySelector('#mode-description').textContent,stored:localStorage.getItem('imageupscaler-language')};})()");
    assert(back.lang === "ko" && back.hero.startsWith("작은 이미지") && back.mode.startsWith("사진의") && back.stored === "ko", JSON.stringify(back));
  });
  await check("photo comparison uses actual 360x240 and 1440x960 files", async () => {
    const result = await evaluate("[...document.querySelectorAll('#photo-compare img')].map(image=>[image.naturalWidth,image.naturalHeight])");
    assert(JSON.stringify(result) === JSON.stringify([[1440, 960], [360, 240]]), `Incorrect sample sizes: ${JSON.stringify(result)}`);
    const metadata = JSON.parse(await readFile(path.join(root, "docs/site/media/photo-source.json"), "utf8"));
    for (const [file, hash] of [[metadata.Input, metadata.InputSha256], [metadata.Output, metadata.OutputSha256]]) {
      assert(createHash("sha256").update(await readFile(path.join(root, file))).digest("hex").toUpperCase() === hash, "Actual sample hash mismatch");
    }
    assert(metadata.Model === "realesrgan-x4plus" && metadata.Scale === 4, "Wrong AI pipeline sample");
  });
  await check("photo comparison responds to direct line drag", async () => {
    await evaluate("document.querySelector('#photo-compare').scrollIntoView({block:'center'})"); await settle();
    const bounds = await evaluate("(()=>{const r=document.querySelector('#photo-compare').getBoundingClientRect();return {x:r.left,y:r.top,width:r.width,height:r.height};})()");
    await call("Input.dispatchMouseEvent", { type: "mousePressed", x: bounds.x + bounds.width * .5, y: bounds.y + bounds.height * .5, button: "left", clickCount: 1 });
    await call("Input.dispatchMouseEvent", { type: "mouseMoved", x: bounds.x + bounds.width * .78, y: bounds.y + bounds.height * .5, button: "left", buttons: 1 });
    await call("Input.dispatchMouseEvent", { type: "mouseReleased", x: bounds.x + bounds.width * .78, y: bounds.y + bounds.height * .5, button: "left", clickCount: 1 });
    const value = await evaluate("({range:Number(document.querySelector('#photo-range').value),clip:document.querySelector('#photo-compare').style.getPropertyValue('--position'),output:document.querySelector('#photo-position').textContent})");
    assert(value.range >= 77 && value.range <= 79 && value.clip === `${value.range}%` && value.output === value.clip, JSON.stringify(value));
  });
  await check("comparison supports keyboard arrows", async () => {
    await evaluate("document.querySelector('#photo-range').focus()");
    const before = await evaluate("Number(document.querySelector('#photo-range').value)");
    await call("Input.dispatchKeyEvent", { type: "keyDown", key: "ArrowLeft", code: "ArrowLeft", windowsVirtualKeyCode: 37 });
    await call("Input.dispatchKeyEvent", { type: "keyUp", key: "ArrowLeft", code: "ArrowLeft", windowsVirtualKeyCode: 37 });
    const after = await evaluate("Number(document.querySelector('#photo-range').value)");
    assert(after === before - 1, "Keyboard did not move the comparison line");
  });
  await check("photo comparison supports mobile touch drag", async () => {
    await call("Emulation.setDeviceMetricsOverride", { width: 390, height: 844, deviceScaleFactor: 1, mobile: true });
    await call("Emulation.setTouchEmulationEnabled", { enabled: true, maxTouchPoints: 1 });
    await evaluate("document.querySelector('#photo-compare').scrollIntoView({block:'center'})"); await settle();
    const bounds = await evaluate("(()=>{const r=document.querySelector('#photo-compare').getBoundingClientRect();return {x:r.left,y:r.top,width:r.width,height:r.height};})()");
    const y = bounds.y + bounds.height * .5;
    await call("Input.dispatchTouchEvent", { type: "touchStart", touchPoints: [{ x: bounds.x + bounds.width * .6, y }] });
    await call("Input.dispatchTouchEvent", { type: "touchMove", touchPoints: [{ x: bounds.x + bounds.width * .25, y }] });
    await call("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
    const value = await evaluate("Number(document.querySelector('#photo-range').value)");
    assert(value >= 24 && value <= 26, `Touch comparison ended at ${value}%`);
  });
  for (const [mode, tag] of [["photo", "photo-ai"], ["image", "image-ai"], ["faithful", "faithful"], ["pixel", "pixel-art"]]) {
    await check(`mode description and filename: ${mode}`, async () => {
      const result = await evaluate(`(()=>{const button=document.querySelector('[data-mode="${mode}"]');button.click();return {active:button.getAttribute('aria-pressed'),filename:document.querySelector('#mode-filename').textContent,selected:[...document.querySelectorAll('[data-mode]')].filter(b=>b.getAttribute('aria-pressed')==='true').length};})()`);
      assert(result.active === "true" && result.selected === 1 && result.filename === `sample-${tag}-4x.png`, JSON.stringify(result));
    });
  }
  await check("mode selection supports keyboard navigation", async () => {
    await evaluate("document.querySelector('[data-mode=photo]').click();document.querySelector('[data-mode=photo]').focus()");
    await call("Input.dispatchKeyEvent", { type: "keyDown", key: "ArrowRight", code: "ArrowRight", windowsVirtualKeyCode: 39 });
    assert(await evaluate("document.querySelector('[data-mode=image]').getAttribute('aria-pressed')==='true'"), "Keyboard mode navigation missing");
  });
  await check("SHA-256 matches EXE and release records", async () => {
    const sha = createHash("sha256").update(await readFile(path.join(root, "dist/ImageUpscaler.exe"))).digest("hex").toUpperCase();
    assert(await evaluate("document.querySelector('#checksum').textContent.trim()") === sha, "Page checksum differs");
    for (const file of ["RELEASE.md", "dist/SHA256SUMS.txt", "build/build-manifest.json", "build/releases.json"]) {
      assert((await readFile(path.join(root, file), "utf8")).toUpperCase().includes(sha), `${file} checksum differs`);
    }
    const notes = await readFile(path.join(root, "CHANGELOG.md"), "utf8");
    assert(!/[A-Fa-f0-9]{64}/.test(notes) && /^## \[\d+\.\d+\.\d+\] - (배포 예정|\d{4}-\d{2}-\d{2})$/m.test(notes), "Changelog contains hash or misses planned/release date");
  });
  await check("hash copy provides feedback or safe selection fallback", async () => {
    await evaluate("document.querySelector('#copy-hash').click()");
    await new Promise(resolve => setTimeout(resolve, 200));
    assert(await evaluate("document.querySelector('#copy-status').textContent.length>0"), "No copy feedback");
  });
  await check("photo attribution and interactive app workspace share one section", async () => {
    const result = await evaluate("(()=>{document.querySelector('.faq details').open=true;const demo=document.querySelector('.app-demo');return {source:document.querySelector('#photo-note').textContent,faq:document.querySelector('.faq details').open,integrated:demo.contains(document.querySelector('#photo-compare'))&&demo.contains(document.querySelector('.demo-settings')),extra:!!document.querySelector('#app,.app-showcase,.app-preview-invite'),photo:document.querySelector('#photo-compare').getBoundingClientRect().height,button:document.querySelector('.demo-download').getBoundingClientRect().height};})()");
    assert(result.source.includes("Thomas Roach") && result.source.includes("Unsplash") && result.faq && result.integrated && !result.extra && result.photo>100 && result.button>=44, "Photo demo and app workspace are not integrated");
    await evaluate("document.querySelector('.faq details').open=false");
  });
  await check("navigation links follow every page section in order", async () => {
    const links=await evaluate("[...document.querySelectorAll('.nav-links a')].map(link=>({href:link.getAttribute('href'),exists:!!document.querySelector(link.getAttribute('href'))}))");
    assert(JSON.stringify(links.map(link=>link.href))===JSON.stringify(['#top','#preview','#modes','#start','#download','#faq'])&&links.every(link=>link.exists),JSON.stringify(links));
    await call("Emulation.setEmulatedMedia", {features:[{name:"prefers-reduced-motion",value:"reduce"}]});
    await evaluate("document.querySelector('.nav-links a[href=\"#preview\"]').click()"); await settle();
    const target=await evaluate("({top:document.querySelector('#preview').getBoundingClientRect().top,header:document.querySelector('.topbar').getBoundingClientRect().height,active:document.querySelector('.nav-links a[aria-current]').getAttribute('href')})");
    assert(target.top>=target.header && target.top<=target.header+100 && target.active==='#preview',JSON.stringify(target));
  });
  await check("hero download button fetches the latest release EXE directly", async () => {
    const href=await evaluate("document.querySelector('.hero .hero-download').getAttribute('href')");
    assert(href==="https://github.com/deuxdoom/ImageUpscaler/releases/latest/download/ImageUpscaler.exe",href);
  });
  await check("footer copyright and every GitHub link carry the Octicon", async () => {
    const result=await evaluate("(()=>{const copy=document.querySelector('.footer .copyright');const links=[...document.querySelectorAll('a[href=\"https://github.com/deuxdoom/ImageUpscaler\"],a[href=\"https://github.com/deuxdoom/ImageUpscaler/releases/latest\"]')];return {text:copy?.textContent.trim(),visible:!!copy&&copy.getBoundingClientRect().height>0,marks:links.map(link=>!!link.querySelector('svg'))};})()");
    assert(result.text==="© 2026 deuxdoom. All rights reserved."&&result.visible&&result.marks.length===3&&result.marks.every(Boolean),JSON.stringify(result));
  });
  await check("app comparison reset restores line, range and readout together", async () => {
    await evaluate("document.querySelector('#reset-photo').click()");
    const value=await evaluate("({range:document.querySelector('#photo-range').value,clip:document.querySelector('#photo-compare').style.getPropertyValue('--position'),output:document.querySelector('#photo-position').textContent})");
    assert(value.range==='50'&&value.clip==='50%'&&value.output==='50%',JSON.stringify(value));
  });
  await check("no script errors or external resource requests", async () => {
    assert(scriptErrors.length === 0 && externalRequests.length === 0, JSON.stringify({ scriptErrors, externalRequests }));
  });
  await call("Emulation.setTouchEmulationEnabled", { enabled: false });
  await call("Emulation.setDeviceMetricsOverride", { width: 1440, height: 1000, deviceScaleFactor: 1, mobile: false });
  await evaluate("window.scrollTo(0,0)"); await settle();
  const desktop = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-desktop.png"), Buffer.from(desktop.data, "base64"));
  await evaluate("document.querySelector('#photo-range').value=50;document.querySelector('#photo-range').dispatchEvent(new Event('input'));document.querySelector('#preview').scrollIntoView({block:'start'})"); await settle();
  const simulator = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-simulator.png"), Buffer.from(simulator.data, "base64"));
  await evaluate("document.querySelector('.app-demo').scrollIntoView({block:'start'})"); await settle();
  const appPreview = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-app-preview.png"), Buffer.from(appPreview.data, "base64"));
  await evaluate("document.querySelector('#download').scrollIntoView({block:'start'})"); await settle();
  const download = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-download.png"), Buffer.from(download.data, "base64"));
  await evaluate("window.scrollTo(0,document.body.scrollHeight)"); await settle();
  const footer = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-footer.png"), Buffer.from(footer.data, "base64"));
  await evaluate("document.querySelector('[data-lang=\"en\"]').click();window.scrollTo(0,0)"); await settle();
  const englishDesktop = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-en-desktop.png"), Buffer.from(englishDesktop.data, "base64"));
  await evaluate("document.querySelector('.app-demo').scrollIntoView({block:'start'})"); await settle();
  const englishApp = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-en-app.png"), Buffer.from(englishApp.data, "base64"));
  await evaluate("document.querySelector('[data-lang=\"ko\"]').click()"); await settle();
  await call("Emulation.setDeviceMetricsOverride", { width: 390, height: 1000, deviceScaleFactor: 1, mobile: true });
  await evaluate("window.scrollTo(0,0)"); await settle();
  const mobile = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-mobile.png"), Buffer.from(mobile.data, "base64"));
  await evaluate("document.querySelector('.app-demo').scrollIntoView({block:'start'})"); await settle();
  const mobileDemo = await call("Page.captureScreenshot", { format: "png" });
  await writeFile(path.join(root, "tools/reports/site-app-mobile.png"), Buffer.from(mobileDemo.data, "base64"));
} catch (error) { checks.push({ Name: "browser verification setup", Passed: false, Detail: error.message }); }
finally {
  socket?.close();
  processHandle.kill();
  await new Promise(resolve => { if (processHandle.exitCode !== null || launchError) resolve(); else { processHandle.once("exit", resolve); setTimeout(resolve, 3000); } });
  try { await removeProfile(); } catch (error) { checks.push({ Name: "temporary browser profile cleanup", Passed: false, Detail: error.message }); }
}
const summary = { Date: new Date().toISOString(), Passed: checks.filter(check => check.Passed).length, Failed: checks.filter(check => !check.Passed).length, Checks: checks };
await writeFile(path.join(root, "tools/reports/verification-site.json"), JSON.stringify(summary, null, 2));
console.log(`Offline site: ${summary.Passed} passed / ${summary.Failed} failed`);
for (const check of checks.filter(check => !check.Passed)) console.log(`${check.Name}: ${check.Detail}`);
if (summary.Failed) process.exitCode = 1;
