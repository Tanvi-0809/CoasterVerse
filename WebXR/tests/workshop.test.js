import { test } from 'node:test';
import assert from 'node:assert/strict';
import { Vector3, Quaternion } from 'three';
import { chromium } from 'playwright-core';
import { createServer } from 'vite';

test('Quest controller enters the coaster from VR and MR and restores the workshop', async t => {
    const server = await createServer({ server: { host: '127.0.0.1', port: 0 } });
    await server.listen();
    const browser = await chromium.launch({
        executablePath: process.env.CHROME_PATH ??
            '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
        args: ['--enable-unsafe-swiftshader']
    });
    t.after(async () => { await browser.close(); await server.close(); });
    const page = await browser.newPage();
    page.setDefaultTimeout(10_000);
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('console', message => {
        if (message.type() === 'error') errors.push(message.text());
    });
    await page.goto(new URL('?emulate', server.resolvedUrls.local[0]).href);
    await page.getByRole('button', { name: 'Enter VR' }).click();
    await page.waitForFunction(() => window.coasterverseWorkshop.panel.buttons.length > 10);

    async function aimAndSelect(point) {
        const origin = new Vector3(0.27, 1.3, -0.28);
        const rotation = new Quaternion().setFromUnitVectors(new Vector3(0, 0, -1),
            new Vector3(...point).sub(origin).normalize());
        await page.evaluate(({ origin, rotation }) => {
            const pointer = window.coasterverseTestDevice.controllers.right;
            pointer.position.set(...origin);
            pointer.quaternion.set(...rotation);
        }, { origin: origin.toArray(), rotation: rotation.toArray() });
        await page.waitForTimeout(120);
        await page.evaluate(() => window.coasterverseTestDevice.controllers.right.updateButtonValue('trigger', 1));
        await page.waitForTimeout(120);
        await page.evaluate(() => window.coasterverseTestDevice.controllers.right.updateButtonValue('trigger', 0));
        await page.waitForTimeout(120);
    }

    async function choose(label) {
        const point = await page.evaluate(label => {
            const { panel, renderer } = window.coasterverseWorkshop;
            const button = panel.buttons.find(control => control.label === label);
            if (!button) throw new Error(`Control not found: ${label}`);
            const point = panel.mesh.position.clone().set(
                ((button.x + button.w / 2) / panel.canvas.width - 0.5) * 0.92,
                (0.5 - (button.y + button.h / 2) / panel.canvas.height) * 0.65,
                0);
            panel.mesh.localToWorld(point);
            return renderer.xr.getController(0).parent.worldToLocal(point).toArray();
        }, label);
        await aimAndSelect(point);
    }

    const get = expression => page.evaluate(expression);
    const pieceCount = () => get(() => window.coasterverseWorkshop.track.pieces.length);
    const rideButton = 'Enter Coaster Ride';
    const canEnterRide = () => page.evaluate(label =>
        !window.coasterverseWorkshop.panel.buttons.find(button => button.label === label)?.disabled, rideButton);
    assert.equal(await canEnterRide(), false);
    await choose(rideButton);
    assert.equal(await get(() => window.coasterverseWorkshop.ride.state), 'Building');
    assert.ok(await get(() => {
        const { panel } = window.coasterverseWorkshop;
        return panel.buttons.every(button => button.x >= 0 && button.y >= 0 &&
            button.x + button.w <= panel.canvas.width && button.y + button.h <= panel.canvas.height);
    }));
    await choose('Speed');
    await choose('Slow');
    assert.equal(await get(() => window.coasterverseWorkshop.ride.selectedPreset), 'Slow');
    await choose('Increase');
    assert.equal(await get(() => window.coasterverseWorkshop.ride.launchSpeed), 3);
    await choose('Realistic Physics');
    assert.equal(await get(() => window.coasterverseWorkshop.ride.liftAssist), false);
    await choose('Lift Assist');
    await choose('Slow');
    await choose('Back');
    await choose('Curve Right');
    assert.equal(await get(() => window.coasterverseWorkshop.track.selected), 1);
    assert.equal(await pieceCount(), 0);
    await aimAndSelect([-0.35, 0, -1.25]);
    assert.equal(await pieceCount(), 1);

    await choose('Straight');
    for (let index = 0; index < 5; index++) {
        const end = await get(() => {
            const { track, coaster } = window.coasterverseWorkshop;
            return coaster.localToWorld(track.pieces.at(-1).points.at(-1).clone()).toArray();
        });
        await aimAndSelect(end);
        assert.equal(await pieceCount(), 2 + index);
    }
    await choose('Medium');
    assert.equal(await get(() => window.coasterverseWorkshop.coaster.scale.x), 0.5);
    assert.equal(await pieceCount(), 6);
    await choose('Original');
    assert.equal(await get(() => window.coasterverseWorkshop.coaster.scale.x), 1);
    await choose('Miniature');

    await choose('Start Cart');
    await choose('Speed');
    const speedBeforeAdjustment = await get(() => window.coasterverseWorkshop.ride.liveSpeed);
    await choose('Increase');
    assert.equal(await get(() => window.coasterverseWorkshop.ride.launchSpeed), 3);
    assert.ok(await get(() => window.coasterverseWorkshop.ride.liveSpeed) > speedBeforeAdjustment);
    await choose('Exit Ride');
    await choose('Speed');
    await choose('Extreme');
    await choose('Back');
    assert.equal(await canEnterRide(), true);
    await choose(rideButton);
    assert.equal(await get(() => window.coasterverseWorkshop.ride.immersive), true);
    assert.ok(await get(() => window.coasterverseWorkshop.ride.liveSpeed) <= 3.5);
    assert.equal(await get(() => window.coasterverseWorkshop.coaster.scale.x), 1);
    await choose('Pause');
    assert.equal(await get(() => window.coasterverseWorkshop.ride.state), 'Paused');
    const eyePose = () => get(() => {
        const eye = window.coasterverseWorkshop.renderer.xr.getCamera().cameras[0];
        return { position: eye.matrixWorld.elements.slice(12, 15), direction: eye.matrixWorld.elements.slice(8, 11) };
    });
    const before = await eyePose();
    await get(() => {
        const device = window.coasterverseTestDevice;
        device.position.x += 0.12;
        device.quaternion.set(0.25, 0, 0, Math.sqrt(1 - 0.25 ** 2));
    });
    await page.waitForTimeout(150);
    const after = await eyePose();
    assert.notDeepEqual(after.position, before.position);
    assert.notDeepEqual(after.direction, before.direction);
    await choose('Resume');
    assert.equal(await get(() => window.coasterverseWorkshop.ride.state), 'Riding');
    await choose('Restart');
    assert.ok(await get(() => window.coasterverseWorkshop.ride.progress < 2));
    await choose('Exit Ride');
    assert.equal(await get(() => window.coasterverseWorkshop.ride.state), 'Building');
    assert.equal(await get(() => window.coasterverseWorkshop.coaster.scale.x), 0.25);
    assert.equal(await pieceCount(), 6);

    await choose('End XR Session');
    await page.getByRole('status').getByText('Your track is still in the workshop.', { exact: false }).waitFor();
    await page.getByRole('button', { name: 'Enter MR' }).click();
    await page.getByRole('status').getByText('immersive-ar session active').waitFor();
    assert.equal(await pieceCount(), 6);
    await page.waitForFunction(label => window.coasterverseWorkshop.panel.buttons.some(button =>
        button.label === label && !button.disabled), rideButton);
    await choose(rideButton);
    await page.getByRole('status').getByText('Select Enter VR to ride your track.').waitFor();
    await page.getByRole('button', { name: 'Enter VR' }).click();
    await page.waitForFunction(() => window.coasterverseWorkshop.ride.immersive &&
        window.coasterverseWorkshop.panel.buttons.some(button => button.label === 'Exit Ride'));
    await choose('Exit Ride');
    await page.getByRole('status').getByText('Select Enter MR to return to your miniature track.').waitFor();
    assert.equal(await pieceCount(), 6);
    assert.equal(await get(() => window.coasterverseWorkshop.coaster.scale.x), 0.25);
    await page.getByRole('button', { name: 'Enter MR' }).click();
    await page.getByRole('status').getByText('immersive-ar session active').waitFor();
    assert.equal(await pieceCount(), 6);
    assert.deepEqual(errors, []);
});
