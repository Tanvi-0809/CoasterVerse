import * as THREE from 'three';

const themes = [0x57dbd0, 0xffb56a, 0xa6b8ff];
const up = new THREE.Vector3(0, 1, 0);

function bar(start, end, radius, material) {
    const direction = end.clone().sub(start);
    const mesh = new THREE.Mesh(new THREE.CylinderGeometry(radius, radius, direction.length(), 7), material);
    mesh.position.copy(start).lerp(end, 0.5);
    mesh.quaternion.setFromUnitVectors(up, direction.normalize());
    return mesh;
}

export function disposeGroup(group) {
    const materials = new Set();
    group.traverse(child => {
        if (child.isMesh) {
            child.geometry.dispose();
            materials.add(child.material);
        }
    });
    materials.forEach(material => material.dispose());
    group.removeFromParent();
}

export function renderPiece(piece, theme, preview = false) {
    const group = new THREE.Group();
    group.userData.piece = piece;
    const path = new THREE.CatmullRomCurve3(piece.points);
    const rail = new THREE.MeshStandardMaterial({
        color: themes[theme], roughness: 0.38, metalness: 0.22, transparent: preview,
        opacity: preview ? 0.43 : 1, depthWrite: !preview
    });
    const beam = new THREE.MeshStandardMaterial({
        color: preview ? themes[theme] : 0x506482, transparent: preview,
        opacity: preview ? 0.28 : 1, depthWrite: !preview
    });
    const sides = [-1, 1].map(sign => {
        const controls = Array.from({ length: 13 }, (_, index) => {
            const t = index / 12;
            const side = new THREE.Vector3().crossVectors(up, path.getTangent(t)).normalize();
            return path.getPoint(t).addScaledVector(side, sign * 0.15).addScaledVector(up, 0.075);
        });
        const mesh = new THREE.Mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(controls),
            18, 0.027, 6, false), rail);
        group.add(mesh);
        return controls;
    });
    for (const index of [0, 3, 6, 9, 12]) {
        group.add(bar(sides[0][index], sides[1][index], 0.032, beam));
        const top = path.getPoint(index / 12);
        if (!preview && top.y > 0.13 && index % 2 === 0) {
            for (const side of sides) {
                const end = side[index];
                group.add(bar(new THREE.Vector3(end.x, 0, end.z), end, 0.028, beam));
            }
        }
    }
    return group;
}

export function makeCart() {
    const group = new THREE.Group();
    const hull = new THREE.Mesh(new THREE.BoxGeometry(0.25, 0.18, 0.34),
        new THREE.MeshStandardMaterial({ color: 0xffb326, roughness: 0.4 }));
    hull.position.y = 0.08;
    const headrest = new THREE.Mesh(new THREE.BoxGeometry(0.21, 0.24, 0.05),
        new THREE.MeshStandardMaterial({ color: 0x182b42 }));
    headrest.position.set(0, 0.17, -0.12);
    group.add(hull, headrest);
    return group;
}
