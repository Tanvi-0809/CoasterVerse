import { CatmullRomCurve3, Vector3 } from 'three';
import catalog from './track-catalog.json' with { type: 'json' };

const vector = ({ x, y, z }) => new Vector3(x, y, -z);
const yawOf = direction => Math.atan2(direction.x, direction.z);
const up = new Vector3(0, 1, 0);
export const types = catalog.pieces.map(piece => ({
    name: piece.name,
    points: piece.points.map(vector),
    headings: [yawOf(vector(piece.startForward)), yawOf(vector(piece.endForward))]
}));
export const scales = [0.25, 0.5, 1];
export const speedPresets = { Slow: 2.5, Normal: 5, Fast: 8, Extreme: 12 };
export const immersiveSpeedLimit = 3.5;
const gravity = 9.81;
const friction = 0.25;
const speedLimit = 20;
const assistFloor = 1.4;
const assistAcceleration = 2.5;
const moveTowards = (value, target, step) =>
    value + Math.sign(target - value) * Math.min(Math.abs(target - value), step);
const ends = piece => [piece.points[0], piece.points.at(-1)];
const rotated = (point, yaw) => point.clone().applyAxisAngle(up, yaw);
const horizontalDistance = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);

export class Track {
    pieces = [];
    selected = 0;
    scalePreset = 0;
    yaw = 0;
    moving = null;
    preview = null;
    nextId = 0;

    get scale() { return scales[this.scalePreset]; }

    candidate(point, ray) {
        this.preview = null;
        const type = types[this.moving?.type ?? this.selected];
        const localDistance = ray ? p => p.distanceToSquared(ray.origin) <= (6 / this.scale) ** 2
            ? ray.distanceSqToPoint(p) : Infinity :
            p => point ? point.distanceToSquared(p) : Infinity;
        const peers = this.pieces.filter(piece => piece !== this.moving);
        let closest = (0.13 / this.scale) ** 2;
        let snap;
        for (const peer of peers) {
            ends(peer).forEach((position, side) => {
                const distance = localDistance(position);
                const link = peer.links[side];
                if ((!link || link.piece === this.moving) && distance < closest) {
                    closest = distance;
                    snap = { peer, side, position };
                }
            });
        }
        if (!point && !snap) return null;

        const input = snap?.side === 0 ? 1 : 0;
        const local = input ? type.points.at(-1) : type.points[0];
        const yaw = snap
            ? snap.peer.yaw + types[snap.peer.type].headings[snap.side] - type.headings[input]
            : this.yaw;
        const origin = (snap?.position ?? point).clone().sub(rotated(local, yaw));
        const points = type.points.map(p => rotated(p, yaw).add(origin));
        const midpoint = points[0].clone().lerp(points.at(-1), 0.5);
        if (peers.some(piece => piece.points[0].clone().lerp(piece.points.at(-1), 0.5)
            .distanceToSquared(midpoint) < 0.18 ** 2)) return null;
        const other = 1 - input;
        const endpoint = other === 0 ? points[0] : points.at(-1);
        const closure = peers.flatMap(peer => ends(peer).map((p, side) => ({ peer, p, side })))
            .find(match => match.peer !== snap?.peer && match.side !== other &&
                (!match.peer.links[match.side] || match.peer.links[match.side].piece === this.moving) &&
                match.p.distanceTo(endpoint) < 0.035 &&
                Math.cos(match.peer.yaw + types[match.peer.type].headings[match.side] -
                    yaw - type.headings[other]) > 0.98);
        const links = [null, null];
        links[input] = snap ? { piece: snap.peer, side: snap.side } : null;
        links[other] = closure ? { piece: closure.peer, side: closure.side } : null;
        this.preview = { type: this.moving?.type ?? this.selected, points, yaw, links };
        return this.preview;
    }

    place() {
        if (!this.preview) return null;
        const piece = { ...this.preview, id: this.moving?.id ?? this.nextId++, gap: null };
        if (this.moving) this.remove(this.moving);
        this.pieces.push(piece);
        piece.links.forEach((link, side) => {
            if (link) {
                link.piece.links[link.side] = { piece, side };
                if (link.side === 1) link.piece.gap = null;
            }
        });
        this.moving = null;
        this.preview = null;
        return piece;
    }

    remove(piece) {
        if (!this.pieces.includes(piece)) return;
        const before = piece.links[0]?.piece;
        const after = piece.links[1]?.piece ?? piece.gap;
        if (before && after) before.gap = after;
        for (const source of this.pieces) {
            if (source.gap === piece) source.gap = after;
        }
        for (const link of piece.links) {
            if (link) link.piece.links[link.side] = null;
        }
        this.pieces = this.pieces.filter(source => source !== piece);
        if (this.moving === piece) this.moving = null;
        this.preview = null;
    }

    select(index) {
        this.moving = null;
        this.preview = null;
        this.selected = index;
    }

    clear() {
        this.pieces = [];
        this.moving = this.preview = null;
        this.nextId = 0;
    }

    route() {
        if (!this.pieces.length) return null;
        const station = this.pieces.reduce((a, b) => a.id < b.id ? a : b);
        const visited = new Set([station]);
        let first = station;
        while (first.links[0]) {
            const previous = first.links[0].piece;
            if (visited.has(previous)) { first = station; break; }
            visited.add(previous);
            first = previous;
        }
        const points = [];
        visited.clear();
        let current = first;
        let closed = false;
        while (current && !visited.has(current)) {
            visited.add(current);
            for (const point of current.points) {
                const elevated = point.clone().addScaledVector(up, 0.13);
                if (points.length === 0 || points.at(-1).distanceToSquared(elevated) > 1e-6)
                    points.push(elevated);
            }
            if (current.links[1]?.piece === first) { closed = true; break; }
            current = current.links[1]?.piece;
        }
        if (points.length < 2) return null;
        if (closed && horizontalDistance(points[0], points.at(-1)) < 0.005 &&
            Math.abs(points[0].y - points.at(-1).y) < 0.005) points.pop();
        const path = new CatmullRomCurve3(points, closed, 'centripetal');
        path.arcLengthDivisions = Math.max(200, points.length * 24);
        const distance = path.getLength();
        if (!Number.isFinite(distance) || distance <= 0) return null;
        return { path, distance, closed, gap: !closed &&
            [...visited].some(piece => piece.gap && !piece.links[1]) };
    }
}

export class Ride {
    state = 'Building';
    progress = 0;
    speed = 0;
    pose = new Vector3();
    forward = new Vector3(0, 0, -1);
    velocity = new Vector3();
    route = null;
    immersive = false;
    launchSpeed = speedPresets.Normal;
    liftAssist = true;
    speedAdjustment = 0;

    get selectedPreset() {
        return Object.keys(speedPresets).find(name => speedPresets[name] === this.launchSpeed) ?? 'Custom';
    }

    get liveSpeed() {
        const motion = this.state === 'Paused' ? this.previous : this.state;
        return motion === 'Falling' ? this.velocity.length() :
            motion === 'Riding' ? Math.abs(this.speed) : 0;
    }

    setLaunchSpeed(speed) {
        const next = Math.max(1, Math.min(speedPresets.Extreme, speed));
        const motion = this.state === 'Paused' ? this.previous : this.state;
        if (!this.immersive && motion === 'Riding')
            this.speedAdjustment += next - this.launchSpeed;
        this.launchSpeed = next;
    }

    start(track, immersive = false) {
        const route = track.route();
        if (!route) return false;
        this.route = route;
        this.progress = 0;
        this.speed = immersive ? Math.min(this.launchSpeed, immersiveSpeedLimit) : this.launchSpeed;
        this.speedAdjustment = 0;
        this.state = 'Riding';
        this.immersive = immersive;
        this.sample();
        return true;
    }

    sample() {
        const fraction = Math.max(0, Math.min(1, this.progress / this.route.distance));
        this.route.path.getPointAt(fraction, this.pose);
        this.route.path.getTangentAt(fraction, this.forward);
    }

    pause() {
        if (this.state === 'Paused') this.state = this.previous;
        else if (this.state === 'Riding' || this.state === 'Falling') {
            this.previous = this.state;
            this.state = 'Paused';
        }
    }

    step(dt) {
        if (this.state === 'Falling') {
            this.velocity.y -= gravity * dt;
            if (this.immersive) this.velocity.clampLength(0, immersiveSpeedLimit);
            this.pose.addScaledVector(this.velocity, dt);
            if (this.pose.y <= 0.1 && this.velocity.y <= 0) {
                this.pose.y = 0.1;
                this.state = 'Crashed';
            }
            return;
        }
        if (this.state !== 'Riding') return;
        // Integrate at original scale. The scene scales both distance and velocity
        // for miniature rides, equivalent to Unity scaling acceleration in world space.
        const previousSpeed = this.speed;
        const acceleration = -gravity * this.forward.y;
        this.speed = moveTowards(previousSpeed + acceleration * dt, 0, friction * dt);
        const nextAdjustment = moveTowards(this.speedAdjustment, 0, 3 * dt);
        if (this.speedAdjustment !== 0)
            this.speed = Math.max(Math.min(this.speed, 0), this.speed + this.speedAdjustment - nextAdjustment);
        this.speedAdjustment = nextAdjustment;
        if (this.liftAssist && this.speed < assistFloor)
            this.speed = Math.max(this.speed, moveTowards(previousSpeed, assistFloor, assistAcceleration * dt));
        const limit = this.immersive ? immersiveSpeedLimit : speedLimit;
        this.speed = Math.max(-limit, Math.min(limit, this.speed));
        const nextDistance = this.progress + this.speed * dt;
        const { distance, closed } = this.route;
        this.progress = closed ? ((nextDistance % distance) + distance) % distance :
            Math.max(0, Math.min(distance, nextDistance));
        this.sample();
        if (!closed && nextDistance >= distance && this.speed > 0) {
            this.velocity.copy(this.forward).multiplyScalar(this.speed);
            this.state = 'Falling';
        } else if ((!closed && nextDistance <= 0 && this.speed < 0) ||
            (!this.liftAssist && this.speed === 0 && Math.abs(acceleration) <= friction &&
                this.speedAdjustment === 0)) {
            this.speed = 0;
            this.state = 'Stopped';
        }
    }

    stop() {
        this.state = 'Building';
        this.immersive = false;
        this.speed = 0;
    }
}
