import { test } from 'node:test';
import assert from 'node:assert/strict';
import { chromium } from 'playwright-core';
import { createServer } from 'vite';

test('Quest 3 emulator opens stereo VR and MR, tracks input and returns to the page', async t => {
    const server = await createServer({ server: { host: '127.0.0.1', port: 0 } });
    t.after(() => server.close());
    await server.listen();
    const executablePath = process.env.CHROME_PATH ??
        '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
    const browser = await chromium.launch({
        executablePath, args: ['--enable-unsafe-swiftshader']
    });
    t.after(() => browser.close());
    const page = await browser.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('console', message => {
        if (message.type() === 'error') errors.push(message.text());
    });
    await page.goto(new URL('probe.html?emulate', server.resolvedUrls.local[0]).href);
    const diagnostic = text => page.waitForFunction(fragment =>
        document.querySelector('#telemetry').textContent.includes(fragment), text);

    await page.getByRole('button', { name: 'Enter VR' }).click();
    await diagnostic('Session: immersive-vr');
    await diagnostic('Eye views: 2');
    await diagnostic('Tracked controllers: 2');
    const headBefore = await page.locator('#telemetry').textContent();
    await page.evaluate(() => {
        const device = window.coasterverseTestDevice;
        device.position.x += 0.25;
        device.quaternion.set(0, 0.2, 0, Math.sqrt(0.96));
    });
    await diagnostic('Head orientation: 0.00, 0.20');
    assert.notEqual((await page.locator('#telemetry').textContent()).match(/Head position: .*/)[0],
        headBefore.match(/Head position: .*/)[0]);

    await page.evaluate(() => {
        const device = window.coasterverseTestDevice;
        const controller = device.controllers.right;
        controller.position.set(0, device.position.y - 0.17, device.position.z - 0.2);
        controller.quaternion.set(0, 0, 0, 1);
        controller.updateButtonValue('trigger', 1);
    });
    await page.waitForTimeout(170);
    await page.evaluate(() => window.coasterverseTestDevice.controllers.right.updateButtonValue('trigger', 0));
    await diagnostic('Object selections: 1');

    await page.evaluate(() => { window.coasterverseTestDevice.primaryInputMode = 'hand'; });
    await diagnostic('Tracked hands: 2');
    await page.evaluate(() => { window.coasterverseTestDevice.primaryInputMode = 'controller'; });
    await diagnostic('Tracked controllers: 2');
    await page.evaluate(() => {
        const device = window.coasterverseTestDevice;
        const controller = device.controllers.right;
        controller.position.set(0, device.position.y - 0.49, device.position.z - 0.2);
        controller.updateButtonValue('trigger', 1);
    });
    await page.waitForTimeout(170);
    await page.evaluate(() => window.coasterverseTestDevice.controllers.right.updateButtonValue('trigger', 0));
    await diagnostic('Session: none');
    await page.getByRole('button', { name: 'Enter MR' }).click();
    await diagnostic('Session: immersive-ar');
    await diagnostic('Eye views: 2');
    // Simulate a system-level exit where the immersive canvas covers the entry page.
    await page.locator('#exit').evaluate(button => button.click());
    await diagnostic('Session: none');
    assert.deepEqual(errors, []);
});
