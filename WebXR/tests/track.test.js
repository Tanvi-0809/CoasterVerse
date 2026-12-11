import { test } from 'node:test';
import assert from 'node:assert/strict';
import { Vector3 } from 'three';
import { Track, Ride, types } from '../src/track.js';

const point = (x, y, z) => new Vector3(x, y, z);
const place = (track, at) => {
    assert.ok(track.candidate(at));
    return track.place();
};

test('Unity catalog order, snapping at both ends, deletion gap and move cancellation', () => {
    assert.deepEqual(types.map(type => type.name), [
        'Straight', 'Curve Right', 'Curve Left', 'Uphill', 'Downhill', 'Drop',
        'Curve Left Uphill', 'Curve Right Uphill', 'Curve Left Downhill', 'Curve Right Downhill'
    ]);
    const track = new Track();
    assert.equal(track.candidate(null), null);
    const first = place(track, point(0, 0, 0));
    const middle = place(track, point(0, 0, -1));
    const last = place(track, point(0, 0, -2));
    const preceding = place(track, point(0, 0, 0));
    assert.equal(first.links[0].piece, preceding);
    assert.equal(track.route().distance.toFixed(2), '4.00');

    track.remove(middle);
    assert.equal(first.gap, last);
    assert.equal(track.route().gap, true);
    assert.equal(track.route().distance.toFixed(2), '2.00');

    track.moving = last;
    track.select(2);
    assert.equal(track.moving, null);
    assert.ok(track.pieces.includes(last));
    track.scalePreset = 2;
    assert.equal(track.scale, 1);
    assert.equal(track.route().distance.toFixed(2), '2.00');
});

test('curves close a loop and the cart pauses, restarts and restores build mode', () => {
    const track = new Track();
    track.select(1);
    let piece = place(track, point(0, 0, 0));
    for (let n = 0; n < 3; n++) piece = place(track, piece.points.at(-1));
    assert.equal(track.route().closed, true);
    const ride = new Ride();
    assert.ok(ride.start(track, true));
    ride.step(0.01);
    assert.ok(ride.progress > 0);
    ride.pause();
    const held = ride.progress;
    ride.step(0.01);
    assert.equal(ride.progress, held);
    ride.pause();
    ride.step(0.01);
    assert.ok(ride.progress > held);
    assert.ok(ride.start(track, true));
    assert.equal(ride.progress, 0);
    ride.stop();
    assert.equal(ride.state, 'Building');
    assert.equal(track.pieces.length, 4);
});

test('cart falls at the deleted section and reports a crash', () => {
    const track = new Track();
    const first = place(track, point(0, 0, 0));
    const middle = place(track, first.points.at(-1));
    place(track, middle.points.at(-1));
    track.remove(middle);
    const ride = new Ride();
    assert.ok(ride.start(track));
    for (let n = 0; n < 75 && ride.state !== 'Falling'; n++) ride.step(1 / 60);
    assert.equal(ride.state, 'Falling');
    assert.ok(ride.pose.z >= -1.001);
    for (let n = 0; n < 75 && ride.state !== 'Crashed'; n++) ride.step(1 / 60);
    assert.equal(ride.state, 'Crashed');
});

function buildSeries(type, count) {
    const track = new Track();
    track.select(type);
    let piece = place(track, point(0, 0, 0));
    for (let i = 1; i < count; i++) piece = place(track, piece.points.at(-1));
    return track;
}

function until(ride, check, frames = 2500) {
    for (let i = 0; i < frames && !check(); i++) ride.step(1 / 120);
    assert.ok(check());
}

test('realistic motion slows uphill, rolls back with low momentum and accelerates downhill', () => {
    const uphill = buildSeries(3, 3);
    const ride = new Ride();
    ride.liftAssist = false;
    ride.setLaunchSpeed(2.5);
    assert.ok(ride.start(uphill));
    until(ride, () => ride.progress > 0.2);
    assert.ok(ride.speed < 2.5);
    until(ride, () => ride.speed < 0);
    until(ride, () => ride.state === 'Stopped');
    assert.equal(ride.progress, 0);

    assert.ok(ride.start(buildSeries(4, 2)));
    until(ride, () => ride.progress > 0.5);
    assert.ok(ride.speed > 2.5);
});

test('default lift assists all scale presets on consecutive hills, then falls at a gap', () => {
    for (let scalePreset = 0; scalePreset < 3; scalePreset++) {
        const track = buildSeries(3, 5);
        track.scalePreset = scalePreset;
        const firstDisconnected = track.pieces[4];
        const missing = track.pieces[3];
        track.remove(missing);
        const ride = new Ride();
        ride.setLaunchSpeed(1);
        assert.ok(ride.liftAssist);
        assert.ok(ride.start(track));
        until(ride, () => ride.state === 'Falling');
        assert.ok(ride.route.gap);
        assert.ok(ride.pose.y < firstDisconnected.points[0].y);
        assert.ok(ride.pose.y > 1);
        assert.ok(ride.liveSpeed * track.scale > 0);
        until(ride, () => ride.state === 'Crashed');
    }
});

test('presets and precision adjustment change launch and live straight-line speed', () => {
    const track = buildSeries(0, 20);
    const ride = new Ride();
    ride.liftAssist = false;
    for (const [name, speed] of Object.entries({ Slow: 2.5, Normal: 5, Fast: 8, Extreme: 12 })) {
        ride.setLaunchSpeed(speed);
        assert.equal(ride.selectedPreset, name);
        assert.ok(ride.start(track));
        assert.equal(ride.liveSpeed, speed);
    }
    ride.setLaunchSpeed(4.5);
    assert.equal(ride.selectedPreset, 'Custom');
    ride.step(0.015);
    assert.ok(ride.liveSpeed < 12 && ride.liveSpeed > 4.5);
    assert.ok(ride.start(track));
    ride.setLaunchSpeed(8);
    until(ride, () => ride.liveSpeed > 5.5);

    ride.setLaunchSpeed(12);
    assert.ok(ride.start(buildSeries(4, 2), true));
    for (let i = 0; i < 200; i++) {
        ride.step(1 / 120);
        assert.ok(ride.liveSpeed <= 3.5 + 1e-9);
    }
});
