import { readFile } from 'node:fs/promises';
import assert from 'node:assert/strict';
import { chromium } from 'playwright-core';

const address = process.argv[2];
if (!address) throw new Error('Pass the URL of a WebXR player.');
const emulator = await readFile(new URL('../node_modules/iwer/build/iwer.min.js', import.meta.url), 'utf8');
const browser = await chromium.launch({
    executablePath: process.env.CHROME_PATH ??
        '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
    args: ['--enable-unsafe-swiftshader']
});
try {
    const page = await browser.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('console', message => {
        if (message.type() === 'error') errors.push(message.text());
    });
    await page.addInitScript({ content: emulator + `
        ;(() => {
            const device = new window.IWER.XRDevice(window.IWER.metaQuest3);
            device.installRuntime();
            window.xrProbe = { device, sessions: [] };
            const xr = navigator.xr;
            const request = xr.requestSession.bind(xr);
            xr.requestSession = async (mode, options) => {
                const session = await request(mode, options);
                const record = { mode, session, frames: 0 };
                window.xrProbe.sessions.push(record);
                const animation = session.requestAnimationFrame.bind(session);
                session.requestAnimationFrame = callback => animation((time, frame) => {
                    record.frames++;
                    callback(time, frame);
                });
                return session;
            };
        })();` });
    await page.goto(address, { timeout: 90_000 });
    await page.locator('#vr, #entervr').click({ timeout: 150_000 });
    await page.waitForFunction(() => window.xrProbe.sessions.some(item =>
        item.mode === 'immersive-vr' && item.frames > 5), undefined, { timeout: 45_000 });
    console.log('The player began rendering immersive-vr frames in the Quest 3 emulator.');
    await page.evaluate(() => window.xrProbe.sessions.at(-1).session.end());
    await page.locator('#ar, #enterar').click({ timeout: 45_000 });
    await page.waitForFunction(() => window.xrProbe.sessions.some(item =>
        item.mode === 'immersive-ar' && item.frames > 5), undefined, { timeout: 45_000 });
    console.log('The player began rendering immersive-ar frames in the Quest 3 emulator.');
    await page.evaluate(() => window.xrProbe.sessions.at(-1).session.end());
    assert.deepEqual(errors, []);
} finally {
    await browser.close();
}
