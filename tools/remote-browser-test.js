'use strict';
// tools/remote-browser-test.js <baseUrl> <password> <shotName> <demo|real>
// The iPhone remote of the C# ZerkiWatch seen from a real browser (Edge on the CI runner, driven by playwright-core, on an iPhone-sized screen):
// login screen and wrong password, opening with the password carried by the QR code (#pin=...), the Internet switch (demo only: the real
// runner must never be cut), the files of the remote (certificate, manifest, icon) and the redirect from plain http.
// Prints "ZWSHOT <name> <n> <data>" lines like the other smoke scripts, so that the screenshots can be read in the job log.
const fs = require('fs');
const os = require('os');
const path = require('path');
const { chromium, devices } = require('playwright-core');

const [base, pin, shotName, mode] = process.argv.slice(2);
const demo = mode === 'demo';
const outDir = process.env.RUNNER_TEMP || os.tmpdir();
const problems = [];

function check(ok, what) {
  console.log((ok ? 'ok    ' : 'FAIL  ') + what);
  if (!ok) problems.push(what);
}

// page.waitForFunction is refused by the Content-Security-Policy of the remote page (no 'unsafe-eval', as it should be): ask again and again with evaluate instead
async function until(page, fn, what, timeout) {
  const end = Date.now() + (timeout || 30000);
  for (;;) {
    let ok = false;
    try { ok = await page.evaluate(fn); } catch (e) { ok = false; }
    if (ok) return;
    if (Date.now() > end) throw new Error('waited too long for ' + what);
    await page.waitForTimeout(250);
  }
}

function printShot(name, file) {
  const b64 = fs.readFileSync(file).toString('base64');
  console.log('screenshot ' + name + ': ' + b64.length + ' base64 characters');
  let n = 0;
  for (let i = 0; i < b64.length; i += 3000) {
    console.log('ZWSHOT ' + name + ' ' + n + ' ' + b64.substr(i, 3000));
    n++;
  }
  console.log('ZWSHOT-END ' + name + ' ' + n);
}

async function shot(page, name, options) {
  const file = path.join(outDir, 'zw-' + name + '.png');
  await page.screenshot(Object.assign({ path: file }, options || {}));
  printShot(name, file);
}

async function launch() {
  // on the runner: the Edge that comes with it; ZW_BROWSER_PATH = any Chromium, to try this script on another machine
  const which = process.env.ZW_BROWSER_PATH ? { executablePath: process.env.ZW_BROWSER_PATH } : { channel: 'msedge' };
  try {
    return await chromium.launch(Object.assign({ headless: true }, which));
  } catch (e) {
    console.log('note  the browser without a window did not start (' + String(e.message).split('\n')[0] + '), trying with a window');
    return await chromium.launch(Object.assign({ headless: false }, which));
  }
}

async function main() {
  const browser = await launch();
  console.log('ok    browser ' + browser.version() + ' started');
  const phone = Object.assign({}, devices['iPhone 14'], { deviceScaleFactor: 2 });
  delete phone.defaultBrowserType;
  const options = Object.assign({}, phone, { ignoreHTTPSErrors: true, colorScheme: 'dark' });
  let page = null;
  try {
    // 1. nobody is signed in: the password is asked, a wrong one is refused
    const ctx1 = await browser.newContext(options);
    page = await ctx1.newPage();
    page.on('pageerror', (e) => problems.push('error in the page: ' + e.message));
    await page.goto(base + '/', { waitUntil: 'load' });
    await page.waitForSelector('#login:not([hidden])', { timeout: 20000 });
    check(true, 'without a password the login screen is shown');
    await page.fill('#pin', 'not-the-password');
    await page.click('#pingo');
    await until(page, () => document.getElementById('loginerr').textContent.length > 0, 'the message of a wrong password', 20000);
    const refused = await page.textContent('#loginerr');
    check(refused.length > 0, 'a wrong password is refused: "' + refused + '"');
    await shot(page, shotName + '-login');
    await ctx1.close();

    // 2. the address of the QR code carries the password: the page opens already signed in
    const ctx2 = await browser.newContext(options);
    page = await ctx2.newPage();
    page.on('pageerror', (e) => problems.push('error in the page: ' + e.message));
    await page.goto(base + '/#pin=' + encodeURIComponent(pin) + '&theme=dark', { waitUntil: 'load' });
    await page.waitForSelector('#main:not([hidden])', { timeout: 30000 });
    await until(page, () => document.getElementById('st').textContent.length > 0 && document.getElementById('pcn').textContent.length > 0, 'the first measures');
    check(true, 'the remote opens with the password of the code: "' + (await page.textContent('#pcn')) + '", "' + (await page.textContent('#st')) + '"');
    check((await page.evaluate(() => location.hash)) === '', 'the password is removed from the address bar');
    check((await page.textContent('#ver')).indexOf('ZerkiWatch') === 0, 'the version is shown: "' + (await page.textContent('#ver')) + '"');
    check(await page.evaluate(() => document.getElementById('sw').classList.contains('on')), 'Internet is on (the switch is green)');
    await page.waitForTimeout(2500);   // a few measures, so that the curve and the dials are not empty
    await shot(page, shotName + '-main');

    // 3. the switch, like a finger would (demo only: nothing real is cut)
    if (demo) {
      await page.click('#sw');
      await until(page, () => document.getElementById('sw').classList.contains('off'), 'the switch to turn off');
      check(true, 'the switch cuts Internet (demo): "' + (await page.textContent('#st')) + '"');
      await page.waitForTimeout(500);
      await shot(page, shotName + '-cut');
      await page.click('#sw');
      await until(page, () => document.getElementById('sw').classList.contains('on'), 'the switch to turn on');
      check(true, 'the switch restores Internet (demo): "' + (await page.textContent('#st')) + '"');
    } else {
      console.log('note  real mode: the switch is not touched (the runner must stay online)');
    }

    // the whole page, one pixel per layout unit
    await page.evaluate(() => window.scrollTo(0, 0));
    await shot(page, shotName + '-full', { fullPage: true, scale: 'css' });

    // 4. the files of the remote, asked like a browser would
    const api = ctx2.request;
    let r = await api.get(base + '/api/status', { headers: { 'X-Pin': 'wrong' } });
    check(r.status() === 401, 'the api refuses a wrong password (' + r.status() + ')');
    r = await api.get(base + '/api/status', { headers: { 'X-Pin': pin } });
    const status = await r.json();
    check(r.status() === 200 && (status.mode === 'INTERNET' || status.mode === 'LOCAL'), 'the api answers with the password: mode ' + status.mode + ', ' + Math.round(status.cpu) + ' % CPU');
    r = await api.get(base + '/ca.cer');
    const cert = await r.body();
    check(r.status() === 200 && cert.length > 400 && cert[0] === 0x30, 'ca.cer is the certificate of the PC (' + cert.length + ' bytes, DER)');
    r = await api.get(base + '/manifest.webmanifest');
    const manifest = await r.json();
    check(r.status() === 200 && !!manifest.name, 'the manifest answers: ' + manifest.name);
    r = await api.get(base + '/icon-180.png');
    const icon = await r.body();
    check(r.status() === 200 && icon[0] === 0x89 && icon[1] === 0x50, 'the icon is a PNG (' + icon.length + ' bytes)');
    if (base.indexOf('https://') === 0) {
      const plain = base.replace('https://', 'http://');
      r = await api.get(plain + '/', { maxRedirects: 0 });
      const where = r.headers()['location'] || '';
      check(r.status() === 301 && where.indexOf('https://') === 0, 'plain http is sent to https (' + r.status() + ' ' + where + ')');
    } else {
      console.log('note  the address is not https: the redirect from http is not tried');
    }
    await ctx2.close();
  } catch (e) {
    problems.push('stopped: ' + e.message);
    console.log('FAIL  ' + String(e.stack || e.message).split('\n').slice(0, 6).join('\n      '));
    if (page) {
      try { await shot(page, shotName + '-error'); } catch (e2) { /* nothing more to do */ }
    }
  }
  await browser.close();
}

main().then(() => {
  if (problems.length > 0) {
    console.log('REMOTE BROWSER TEST FAILED: ' + problems.length);
    problems.forEach((p) => console.log('  - ' + p));
    process.exit(1);
  }
  console.log('REMOTE BROWSER TEST OK');
}, (e) => {
  console.log('REMOTE BROWSER TEST FAILED: ' + e.message);
  process.exit(1);
});
