import * as THREE from 'three';
import { Track, Ride, immersiveSpeedLimit, speedPresets, types } from './track.js';
import { WorkshopPanel } from './panel.js';
import { disposeGroup, makeCart, renderPiece } from './track-view.js';
import './style.css';

if (import.meta.env.DEV && new URLSearchParams(location.search).has('emulate')) {
    const { installEmulator } = await import('./test-device.js');
    installEmulator();
}

const track = new Track();
const ride = new Ride();
const panel = new WorkshopPanel();
const scene = new THREE.Scene();
const viewerRoot = new THREE.Group();
const placed = new THREE.Group();
const coaster = new THREE.Group();
const camera = new THREE.PerspectiveCamera(64, innerWidth / innerHeight, 0.04, 100);
camera.position.set(0, 3, 3.1);
camera.lookAt(0, 0.15, -1.1);
viewerRoot.add(camera);
coaster.add(placed);
scene.add(viewerRoot, coaster, panel.mesh, new THREE.HemisphereLight(0xe8fcff, 0x38556e, 2.1));
const sun = new THREE.DirectionalLight(0xbddefb, 2.3);
sun.position.set(1.5, 5, 3);
scene.add(sun);
const floor = new THREE.GridHelper(90, 90, 0x335971, 0x19364f);
const deck = new THREE.Mesh(new THREE.PlaneGeometry(130, 130),
    new THREE.MeshStandardMaterial({ color: 0x112b41, roughness: 0.85 }));
deck.rotation.x = -Math.PI / 2;
deck.position.y = -0.008;
scene.add(floor, deck);
const marker = new THREE.Mesh(new THREE.RingGeometry(0.075, 0.11, 36),
    new THREE.MeshBasicMaterial({ color: 0x51e9d0, side: THREE.DoubleSide }));
marker.rotation.x = -Math.PI / 2;
marker.visible = false;
scene.add(marker);
const cart = makeCart();
cart.visible = false;
coaster.add(cart);

const renderer = new THREE.WebGLRenderer({ alpha: true, antialias: true });
renderer.setPixelRatio(Math.min(devicePixelRatio, 1.5));
renderer.setSize(innerWidth, innerHeight);
renderer.xr.enabled = true;
renderer.xr.setReferenceSpaceType('local-floor');
document.body.append(renderer.domElement);

const status = document.querySelector('#status');
const buttons = { 'immersive-vr': document.querySelector('#vr'), 'immersive-ar': document.querySelector('#ar') };
const supported = {};
const worldRay = new THREE.Ray();
const localRay = new THREE.Ray();
const worldFloor = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);
const picker = new THREE.Raycaster();
const head = new THREE.Vector3();
const attitude = new THREE.Quaternion();
const facing = new THREE.Vector3(0, 0, -1);
const gaze = new THREE.Vector3();
const headAtStart = new THREE.Vector3();
const cartWorld = new THREE.Vector3();
const cartForward = new THREE.Vector3();
const yAxis = new THREE.Vector3(0, 1, 0);
const inverse = new THREE.Matrix4();
const worldHit = new THREE.Vector3();
const pointerOrientation = new THREE.Quaternion();

let session;
let entering = false;
let mode;
let editorTool = 'Place';
let theme = 0;
let anchorReady = false;
let pendingRide = false;
let mrBuildPosition;
let validRideRoute = false;
let pendingMenu = true;
let hitSource;
let hitPoint;
let depthPrevious = 0;
let startYaw = 0;
let previewMesh;
let previewKey = '';
let confirmClear = false;
let lastDrawKey = '';
let lastSource;
let note = '';
let showSpeed = false;
const controllers = [];

function updateControls() {
    for (const [candidate, button] of Object.entries(buttons))
        button.disabled = !supported[candidate] || entering || Boolean(session);
}

function markChanged() {
    lastDrawKey = '';
}

function resetObserver() {
    viewerRoot.position.set(0, 0, 0);
    viewerRoot.quaternion.identity();
    viewerRoot.updateMatrixWorld(true);
}

function useBuildScale() {
    coaster.scale.setScalar(track.scale);
    coaster.updateMatrixWorld(true);
}

function restoreBuild() {
    ride.stop();
    showSpeed = false;
    resetObserver();
    useBuildScale();
    cart.visible = false;
    pendingMenu = true;
    markChanged();
}

function finishSession() {
    const returningToMR = mode === 'immersive-vr' && mrBuildPosition && !pendingRide;
    if (returningToMR) {
        coaster.position.copy(mrBuildPosition);
        mrBuildPosition = undefined;
    }
    mode = undefined;
    session = undefined;
    hitSource?.cancel();
    hitSource = hitPoint = undefined;
    scene.background = new THREE.Color(0x10283b);
    marker.visible = false;
    floor.visible = deck.visible = true;
    // Keep all pieces and scale in memory as the browser creates a new session.
    restoreBuild();
    camera.position.set(0, 3, 3.1);
    camera.lookAt(0, 0.15, -1.1);
    panel.mesh.visible = false;
    status.textContent = pendingRide
        ? 'Select Enter VR to ride your track.'
        : returningToMR ? 'Select Enter MR to return to your miniature track.'
            : 'Session ended. Your track is still in the workshop.';
    updateControls();
}

async function enter(candidate) {
    if (session || entering) return;
    entering = true;
    updateControls();
    let next;
    try {
        next = await navigator.xr.requestSession(candidate, {
            requiredFeatures: ['local-floor'],
            optionalFeatures: candidate === 'immersive-ar' ? ['hit-test', 'hand-tracking'] : ['hand-tracking']
        });
        next.addEventListener('end', finishSession, { once: true });
        session = next;
        mode = candidate;
        anchorReady = candidate === 'immersive-vr';
        if (!anchorReady) {
            pendingRide = false;
            mrBuildPosition = undefined;
        }
        floor.visible = deck.visible = anchorReady;
        scene.background = anchorReady ? new THREE.Color(0x10283b) : null;
        renderer.setClearColor(0x000000, anchorReady ? 1 : 0);
        if (anchorReady) coaster.position.y = 0;
        await renderer.xr.setSession(next);
        pendingMenu = true;
        panel.mesh.visible = true;
        note = '';
        if (!anchorReady && next.requestHitTestSource) {
            try {
                const space = await next.requestReferenceSpace('viewer');
                const source = await next.requestHitTestSource({ space });
                if (session === next) hitSource = source;
                else source.cancel();
            } catch (error) {
                note = `Surface detection unavailable. Try VR. ${error.name}`;
            }
        } else if (!anchorReady) {
            note = 'This browser cannot detect surfaces. Use Enter VR to build.';
        }
        status.textContent = `${candidate} session active`;
    } catch (error) {
        if (next && session === next) await next.end().catch(() => {});
        status.textContent = `Couldn't enter XR: ${error.message}`;
    } finally {
        entering = false;
        updateControls();
    }
}

for (const [candidate, button] of Object.entries(buttons))
    button.addEventListener('click', () => enter(candidate));

async function detect() {
    if (!isSecureContext || !navigator.xr) {
        status.textContent = 'Open this HTTPS page in Meta Quest Browser to enter immersive mode.';
        return;
    }
    const modes = Object.keys(buttons);
    const results = await Promise.allSettled(modes.map(candidate => navigator.xr.isSessionSupported(candidate)));
    modes.forEach((candidate, index) => {
        supported[candidate] = results[index].status === 'fulfilled' && results[index].value;
    });
    status.textContent = supported['immersive-vr'] || supported['immersive-ar']
        ? `VR ${supported['immersive-vr'] ? 'available' : 'unavailable'} · MR ${supported['immersive-ar'] ? 'available' : 'unavailable'}`
        : 'No immersive mode is available in this browser.';
    updateControls();
}
navigator.xr?.addEventListener('devicechange', detect);
detect();

function rebuildTrack() {
    for (const group of [...placed.children]) disposeGroup(group);
    track.pieces.forEach(piece => {
        const mesh = renderPiece(piece, theme);
        mesh.visible = piece !== track.moving;
        placed.add(mesh);
    });
    validRideRoute = Boolean(track.route());
    markChanged();
}

function chooseTool(tool) {
    if (track.moving) {
        track.moving = null;
        rebuildTrack();
    }
    track.preview = null;
    confirmClear = false;
    editorTool = tool;
    markChanged();
}

function confirmPlacement() {
    if (track.place()) rebuildTrack();
}

function updatePreview() {
    const candidate = track.preview;
    const key = candidate ? candidate.points.map(point => point.toArray().map(value => value.toFixed(2)).join(','))
        .join('|') + `/${candidate.type}/${theme}` : '';
    if (key === previewKey) return;
    previewKey = key;
    if (previewMesh) {
        disposeGroup(previewMesh);
        previewMesh = undefined;
    }
    if (candidate) {
        previewMesh = renderPiece(candidate, theme, true);
        coaster.add(previewMesh);
    }
}

function rideUnavailable() {
    if (track.moving) return 'Finish placing the piece you are moving.';
    if (!track.pieces.length) return anchorReady ? 'Place a track piece to unlock the coaster ride.'
        : 'Look at a floor or table, select the teal ring, then place a track piece.';
    if (!validRideRoute) return 'The track has no rideable route. Check the placed pieces.';
    if (mode === 'immersive-ar' && !supported['immersive-vr'])
        return 'This headset session cannot switch to immersive VR.';
    if (pendingRide && mode === 'immersive-ar') return 'Switching to VR for the ride…';
    return '';
}

function startRide(immersive = false) {
    const unavailable = immersive ? rideUnavailable() : !validRideRoute || track.moving
        ? 'Place track and finish any move first.' : '';
    if (unavailable) {
        note = unavailable;
        markChanged();
        return;
    }
    if (immersive && mode === 'immersive-ar') {
        pendingRide = true;
        mrBuildPosition = coaster.position.clone();
        session.end().catch(error => {
            pendingRide = false;
            mrBuildPosition = undefined;
            note = `Couldn't switch to VR: ${error.message}`;
        });
        return;
    }
    if (!ride.start(track, immersive)) return;
    showSpeed = false;
    note = '';
    pendingRide = false;
    track.preview = null;
    if (immersive) {
        coaster.scale.setScalar(1);
        coaster.updateMatrixWorld(true);
        headAtStart.copy(head);
        startYaw = Math.atan2(-facing.x, -facing.z);
    }
    cart.visible = true;
    markChanged();
}

function exitRide() {
    restoreBuild();
    if (mrBuildPosition && mode === 'immersive-vr')
        session?.end().catch(error => { note = `Couldn't return to MR: ${error.message}`; });
}

function setAnchor() {
    if (!hitPoint) return;
    coaster.position.copy(hitPoint);
    coaster.updateMatrixWorld(true);
    anchorReady = true;
    worldFloor.constant = -hitPoint.y;
    marker.visible = false;
    hitSource?.cancel();
    hitSource = undefined;
    hitPoint = undefined;
    markChanged();
}

function findPiece(hit) {
    let object = hit?.object;
    while (object && !object.userData.piece) object = object.parent;
    return object?.userData.piece;
}

function useRay(ray, select = false) {
    picker.ray.copy(ray);
    const panelHit = panel.mesh.visible && picker.intersectObject(panel.mesh, false)[0];
    if (panelHit) {
        track.preview = null;
        if (select) panel.select(panelHit.uv);
        return panelHit.distance;
    }
    if (showSpeed) {
        track.preview = null;
        return 2.3;
    }
    if (!anchorReady || ride.state !== 'Building') {
        track.preview = null;
        if (!anchorReady && select) setAnchor();
        return 2.3;
    }

    if (editorTool !== 'Place' && !track.moving) {
        track.preview = null;
        const hit = picker.intersectObjects(placed.children.filter(group => group.visible), true)[0];
        const piece = findPiece(hit);
        if (select && piece) {
            if (editorTool === 'Delete') track.remove(piece);
            else track.moving = piece;
            editorTool = 'Place';
            rebuildTrack();
        }
        return hit?.distance ?? 3;
    }

    worldFloor.constant = mode === 'immersive-ar' ? -coaster.position.y : 0;
    const intersection = ray.intersectPlane(worldFloor, worldHit);
    const valid = intersection && intersection.distanceToSquared(ray.origin) <= 36;
    inverse.copy(coaster.matrixWorld).invert();
    const point = valid ? intersection.clone().applyMatrix4(inverse) : null;
    localRay.copy(ray).applyMatrix4(inverse);
    track.candidate(point, localRay);
    if (select) confirmPlacement();
    return valid ? intersection.distanceTo(ray.origin) : 3;
}

function getRay(controller) {
    controller.getWorldPosition(worldRay.origin);
    controller.getWorldQuaternion(pointerOrientation);
    worldRay.direction.set(0, 0, -1).applyQuaternion(pointerOrientation);
    return worldRay;
}

for (let i = 0; i < 2; i++) {
    const controller = renderer.xr.getController(i);
    const beam = new THREE.Line(
        new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3(0, 0, -1)]),
        new THREE.LineBasicMaterial({ color: 0x80eee8, transparent: true, opacity: 0.8 })
    );
    controller.add(beam);
    viewerRoot.add(controller);
    const entry = { controller, beam, source: undefined, buttons: [] };
    controllers.push(entry);
    controller.addEventListener('connected', event => {
        entry.source = event.data;
        if (event.data.handedness === 'right' || !lastSource) lastSource = entry;
    });
    controller.addEventListener('disconnected', () => {
        entry.source = undefined;
        entry.buttons = [];
        if (lastSource === entry) lastSource = undefined;
    });
    controller.addEventListener('select', () => {
        lastSource = entry;
        getRay(controller);
        useRay(worldRay, true);
    });
}

function checkControllerButtons() {
    for (const entry of controllers) {
        const pressed = entry.source?.gamepad?.buttons ?? [];
        // xr-standard mapping uses the primary/secondary face buttons at indices 4/5.
        if (pressed[4]?.pressed && !entry.buttons[4]) pendingMenu = true;
        if (pressed[5]?.pressed && !entry.buttons[5]) {
            if (ride.state !== 'Building') exitRide();
            else session?.end().catch(error => { note = error.message; });
        }
        entry.buttons[4] = pressed[4]?.pressed;
        entry.buttons[5] = pressed[5]?.pressed;
        if (!entry.source) continue;
        entry.beam.visible = true;
        const distance = entry === lastSource ? useRay(getRay(entry.controller)) : 2.5;
        entry.beam.scale.z = distance;
    }
}

const choice = (label, action, active, disabled = false) => ({ label, action, active, disabled });
function openSpeed() {
    showSpeed = true;
    track.preview = null;
    markChanged();
}

function buildPanel() {
    const unavailable = ride.state === 'Building' ? rideUnavailable() : '';
    const scale = ride.immersive ? 1 : track.scale;
    const liveSpeed = (ride.liveSpeed * scale).toFixed(1);
    const launchSpeed = (ride.launchSpeed * scale).toFixed(2);
    const physicsMode = ride.liftAssist ? 'Lift Assist' : 'Realistic Physics';
    const detail = note || (!anchorReady
        ? 'Look at a floor or table. Select the teal ring to set the build plane.'
        : track.moving ? 'Aim at the new location to place this piece.' :
            `${track.pieces.length} pieces   ·   ${types[track.selected].name}   ·   ${ride.state}   ·   ${liveSpeed} m/s`);
    const key = [detail, unavailable, editorTool, track.scalePreset, ride.immersive, theme, confirmClear,
        showSpeed, ride.launchSpeed, physicsMode, liveSpeed, ride.state].join('|');
    if (key === lastDrawKey) return;
    lastDrawKey = key;
    if (showSpeed) {
        const presets = Object.entries(speedPresets).map(([name, speed]) =>
            choice(name, () => ride.setLaunchSpeed(speed), ride.selectedPreset === name));
        const back = () => { showSpeed = false; markChanged(); };
        panel.draw('SPEED', `${ride.selectedPreset}   ·   ${physicsMode}`,
            `Selected launch ${launchSpeed} m/s   ·   Live ${liveSpeed} m/s`, [
                presets,
                [choice('Decrease', () => ride.setLaunchSpeed(ride.launchSpeed - 0.5), false, ride.launchSpeed <= 1),
                    choice('Increase', () => ride.setLaunchSpeed(ride.launchSpeed + 0.5), false,
                        ride.launchSpeed >= speedPresets.Extreme)],
                [choice('Lift Assist', () => { ride.liftAssist = true; }, ride.liftAssist),
                    choice('Realistic Physics', () => { ride.liftAssist = false; }, !ride.liftAssist)],
                [choice('Back', back, true),
                    ...(ride.state === 'Building' ? [] : [choice('Exit Ride', exitRide, true)])]
            ]);
        return;
    }
    if (ride.state !== 'Building') {
        const rideStatus = ride.immersive ? `First-person limit ${immersiveSpeedLimit.toFixed(1)} m/s` :
            `${ride.selectedPreset}   ·   ${physicsMode}`;
        panel.draw('RIDE CONTROL', rideStatus, `${ride.state}   ·   Live ${liveSpeed} m/s`, [
            [choice(ride.state === 'Paused' ? 'Resume' : 'Pause', () => ride.pause()),
                choice('Restart', () => startRide(ride.immersive))],
            ride.immersive ? [choice('Exit Ride', exitRide, true)] :
                [choice('Speed', openSpeed), choice('Exit Ride', exitRide, true)]
        ]);
        return;
    }
    const catalog = types.map((type, i) => choice(type.name, () => {
        track.select(i); chooseTool('Place'); rebuildTrack();
    }, track.selected === i));
    panel.draw('COASTERVERSE', 'Mixed Reality Workshop', unavailable || detail, [
        [choice('Enter Coaster Ride', () => startRide(true), true, Boolean(unavailable))],
        catalog.slice(0, 5),
        catalog.slice(5),
        ['Place', 'Move', 'Delete'].map(tool => choice(tool, () => chooseTool(tool), editorTool === tool)),
        [choice('Rotate Left', () => { track.yaw += Math.PI / 12; }),
            choice('Rotate Right', () => { track.yaw -= Math.PI / 12; }),
            choice('Change Theme', () => { theme = (theme + 1) % 3; rebuildTrack(); })],
        ['Miniature', 'Medium', 'Original'].map((label, preset) => choice(label, () => {
            track.scalePreset = preset; useBuildScale(); markChanged();
        }, track.scalePreset === preset)),
        [choice('Start Cart', () => startRide()), choice('Speed', openSpeed, true),
            choice(confirmClear ? 'Confirm Clear' : 'Clear', () => {
                if (confirmClear) { track.clear(); chooseTool('Place'); rebuildTrack(); }
                else { confirmClear = true; markChanged(); }
            }),
            choice('End XR Session', () => session?.end().catch(error => { note = error.message; }))]
    ]);
}

function updateXR(frame) {
    const space = renderer.xr.getReferenceSpace();
    if (!space) return;
    const pose = frame.getViewerPose(space);
    if (!pose) return;
    const { position, orientation } = pose.transform;
    head.set(position.x, position.y, position.z);
    attitude.set(orientation.x, orientation.y, orientation.z, orientation.w);
    gaze.set(0, 0, -1).applyQuaternion(attitude);
    facing.copy(gaze);
    facing.y = 0;
    if (facing.lengthSq() < 0.001) facing.set(0, 0, -1);
    facing.normalize();

    if (pendingMenu) {
        if (mode === 'immersive-vr' && pendingRide) startRide(true);
        panel.anchor(viewerRoot.localToWorld(head.clone()), facing);
        pendingMenu = false;
    }
    if (hitSource && !anchorReady) {
        const hit = frame.getHitTestResults(hitSource)[0]?.getPose(space);
        marker.visible = false;
        hitPoint = undefined;
        if (hit) {
            const { position: surface, orientation: rotation } = hit.transform;
            const normal = yAxis.clone().applyQuaternion(new THREE.Quaternion(rotation.x, rotation.y, rotation.z, rotation.w));
            if (normal.y > 0.88) {
                hitPoint = new THREE.Vector3(surface.x, surface.y, surface.z);
                marker.position.copy(hitPoint).addScaledVector(yAxis, 0.004);
                marker.visible = true;
            }
        }
    }
    if (ride.immersive) {
        coaster.localToWorld(cartWorld.copy(ride.pose));
        cartForward.copy(ride.forward).transformDirection(coaster.matrixWorld);
        const yaw = Math.atan2(-cartForward.x, -cartForward.z) - startYaw;
        viewerRoot.quaternion.setFromAxisAngle(yAxis, yaw);
        viewerRoot.position.copy(cartWorld).sub(headAtStart.clone().applyQuaternion(viewerRoot.quaternion));
        viewerRoot.position.y += 0.31;
        viewerRoot.updateMatrixWorld(true);
        const worldFacing = gaze.clone().applyQuaternion(viewerRoot.quaternion);
        panel.anchor(viewerRoot.localToWorld(head.clone()), worldFacing, true);
    }
    checkControllerButtons();
}

function onResize() {
    camera.aspect = innerWidth / innerHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(innerWidth, innerHeight);
}
addEventListener('resize', onResize);
renderer.setAnimationLoop((time, frame) => {
    const dt = Math.min(0.045, Math.max(0, (time - depthPrevious) / 1000));
    depthPrevious = time;
    ride.step(dt);
    if (frame) updateXR(frame);
    if (ride.state !== 'Building') {
        cart.position.copy(ride.pose);
        cart.lookAt(ride.pose.clone().add(ride.forward).multiplyScalar(coaster.scale.x).add(coaster.position));
    }
    updatePreview();
    if (panel.mesh.visible) buildPanel();
    renderer.render(scene, camera);
});
panel.mesh.visible = false;
scene.background = new THREE.Color(0x10283b);
useBuildScale();

if (import.meta.env.DEV && new URLSearchParams(location.search).has('emulate')) {
    window.coasterverseWorkshop = { track, ride, panel, coaster, renderer };
}
