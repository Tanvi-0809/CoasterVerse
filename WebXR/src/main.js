import * as THREE from 'three';
import './style.css';

if (import.meta.env.DEV && new URLSearchParams(location.search).has('emulate')) {
    const { installEmulator } = await import('./test-device.js');
    installEmulator();
}

const status = document.querySelector('#status');
const telemetry = document.querySelector('#telemetry');
const exit = document.querySelector('#exit');
const entries = {
    'immersive-vr': document.querySelector('#vr'),
    'immersive-ar': document.querySelector('#ar')
};
const capabilities = {};
const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(65, innerWidth / innerHeight, 0.05, 60);
camera.position.set(0, 1.55, 0);
const renderer = new THREE.WebGLRenderer({ alpha: true, antialias: true });
renderer.setPixelRatio(Math.min(devicePixelRatio, 1.5));
renderer.setSize(innerWidth, innerHeight);
renderer.xr.enabled = true;
renderer.xr.setReferenceSpaceType('local');
document.body.append(renderer.domElement);

const cube = new THREE.Mesh(
    new THREE.BoxGeometry(0.35, 0.35, 0.35),
    new THREE.MeshStandardMaterial({ color: 0x45dfc7, roughness: 0.5 })
);
cube.position.set(0, 1.35, -1.7);
scene.add(cube, new THREE.HemisphereLight(0xffffff, 0x365a75, 2));
const grid = new THREE.GridHelper(30, 30, 0x3c8590, 0x1c3f50);
scene.add(grid);
const label = document.createElement('canvas');
label.width = 256;
label.height = 64;
const ink = label.getContext('2d');
ink.fillStyle = '#11384e';
ink.fillRect(0, 0, label.width, label.height);
ink.fillStyle = '#ecf8ff';
ink.font = 'bold 28px system-ui';
ink.textAlign = 'center';
ink.textBaseline = 'middle';
ink.fillText('Exit XR', 128, 32);
const labelTexture = new THREE.CanvasTexture(label);
labelTexture.colorSpace = THREE.SRGBColorSpace;
const exitPanel = new THREE.Mesh(new THREE.PlaneGeometry(0.42, 0.105),
    new THREE.MeshBasicMaterial({ map: labelTexture }));
exitPanel.visible = false;
scene.add(exitPanel);
const raycaster = new THREE.Raycaster();
const flipped = new THREE.Vector3();
const origin = new THREE.Vector3();
const forward = new THREE.Vector3();
const headRotation = new THREE.Quaternion();

let session;
let mode;
let requesting = false;
let selections = 0;
let tracking = {};
let cubePlaced = false;

for (let index = 0; index < 2; index++) {
    const controller = renderer.xr.getController(index);
    const ray = new THREE.Line(
        new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3(0, 0, -2.5)]),
        new THREE.LineBasicMaterial({ color: 0xf3ffff })
    );
    controller.add(ray);
    scene.add(controller);
    controller.addEventListener('select', () => {
        controller.getWorldPosition(origin);
        controller.getWorldDirection(flipped).negate();
        raycaster.set(origin, flipped);
        const [hit] = raycaster.intersectObjects([cube, exitPanel], false);
        if (hit?.object === exitPanel) {
            session?.end().catch(error => { status.textContent = error.message; });
            return;
        }
        if (hit?.object !== cube) return;
        selections++;
        cube.material.color.setHex(selections % 2 ? 0xffb263 : 0x45dfc7);
        reportTracking();
    });
}

function updateButtons() {
    for (const [candidate, button] of Object.entries(entries))
        button.disabled = !capabilities[candidate] || requesting || Boolean(session);
    exit.disabled = !session;
}

function reportTracking() {
    const { eyes = 0, head, orientation, controllers = 0, hands = 0 } = tracking;
    telemetry.textContent = [
        `Session: ${mode ?? 'none'}`, `Eye views: ${eyes}`,
        `Head position: ${head ?? '—'}`, `Head orientation: ${orientation ?? '—'}`,
        `Tracked controllers: ${controllers}`, `Tracked hands: ${hands}`,
        `Object selections: ${selections}`
    ].join('\n');
}

function endSession() {
    session = undefined;
    mode = undefined;
    tracking = {};
    cubePlaced = false;
    grid.visible = true;
    exitPanel.visible = false;
    status.textContent = 'Session ended. Choose Enter VR or Enter MR to start again.';
    updateButtons();
    reportTracking();
}

async function enter(candidate) {
    if (session || requesting) return;
    requesting = true;
    updateButtons();
    let next;
    try {
        next = await navigator.xr.requestSession(candidate, { optionalFeatures: ['hand-tracking'] });
        next.addEventListener('end', endSession, { once: true });
        session = next;
        mode = candidate;
        grid.visible = mode === 'immersive-vr';
        renderer.setClearColor(mode === 'immersive-ar' ? 0x000000 : 0x0a2034, mode === 'immersive-ar' ? 0 : 1);
        await renderer.xr.setSession(next);
        status.textContent = `${candidate} session active`;
    } catch (error) {
        if (next && session === next) await next.end().catch(() => {});
        status.textContent = `${candidate} failed: ${error.message}`;
    } finally {
        requesting = false;
        updateButtons();
        reportTracking();
    }
}

for (const [candidate, button] of Object.entries(entries))
    button.addEventListener('click', () => enter(candidate));
exit.addEventListener('click', () => session?.end());

async function detect() {
    if (!isSecureContext || !navigator.xr) {
        status.textContent = 'WebXR is unavailable. Open this page over HTTPS in a WebXR-capable browser.';
        return;
    }
    const results = await Promise.allSettled(Object.keys(entries).map(candidate =>
        navigator.xr.isSessionSupported(candidate)));
    Object.keys(entries).forEach((candidate, index) => {
        capabilities[candidate] = results[index].status === 'fulfilled' && results[index].value;
    });
    status.textContent = `VR ${capabilities['immersive-vr'] ? 'available' : 'unavailable'} · MR ${capabilities['immersive-ar'] ? 'available' : 'unavailable'} · Hands detected during a session`;
    updateButtons();
}
navigator.xr?.addEventListener('devicechange', detect);
detect();

addEventListener('resize', () => {
    camera.aspect = innerWidth / innerHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(innerWidth, innerHeight);
});

let lastReport = -Infinity;
const format = point => [point.x, point.y, point.z, point.w].filter(value => value !== undefined)
    .map(value => value.toFixed(2)).join(', ');
renderer.setAnimationLoop((time, frame) => {
    if (frame && time - lastReport > 100) {
        const space = renderer.xr.getReferenceSpace();
        const pose = space && frame.getViewerPose(space);
        if (pose) {
            if (!cubePlaced) {
                const { position, orientation } = pose.transform;
                headRotation.set(orientation.x, orientation.y, orientation.z, orientation.w);
                forward.set(0, 0, -1).applyQuaternion(headRotation);
                forward.y = 0;
                if (forward.lengthSq() < 0.01) forward.set(0, 0, -1);
                cube.position.set(position.x, position.y - 0.17, position.z)
                    .addScaledVector(forward.normalize(), 1.7);
                exitPanel.position.copy(cube.position);
                exitPanel.position.y -= 0.32;
                exitPanel.lookAt(position.x, exitPanel.position.y, position.z);
                exitPanel.visible = true;
                grid.position.y = position.y - 1.55;
                cubePlaced = true;
            }
            const trackedInputs = Array.from(frame.session.inputSources).filter(source =>
                frame.getPose(source.targetRaySpace, space));
            tracking = {
                eyes: pose.views.length,
                head: format(pose.transform.position).split(', ').slice(0, 3).join(', '),
                orientation: format(pose.transform.orientation),
                hands: trackedInputs.filter(source => source.hand).length,
                controllers: trackedInputs.filter(source => !source.hand && source.targetRayMode === 'tracked-pointer').length
            };
            reportTracking();
        }
        lastReport = time;
    } else if (!frame) {
        cube.position.set(0, 1.35, -1.7);
        grid.position.y = 0;
        renderer.setClearColor(0x0a2034, 1);
    }
    renderer.render(scene, camera);
});
reportTracking();
