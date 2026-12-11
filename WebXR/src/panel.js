import { CanvasTexture, Mesh, MeshBasicMaterial, PlaneGeometry, SRGBColorSpace, Vector3 } from 'three';

const width = 920;
const height = 650;
const center = new Vector3();

export class WorkshopPanel {
    buttons = [];
    canvas = document.createElement('canvas');

    constructor() {
        this.canvas.width = width;
        this.canvas.height = height;
        this.ink = this.canvas.getContext('2d');
        this.texture = new CanvasTexture(this.canvas);
        this.texture.colorSpace = SRGBColorSpace;
        this.mesh = new Mesh(new PlaneGeometry(0.92, 0.65), new MeshBasicMaterial({ map: this.texture }));
    }

    anchor(viewer, forward, riding = false) {
        const right = new Vector3(-forward.z, 0, forward.x);
        this.mesh.position.copy(viewer).addScaledVector(forward, riding ? 1.45 : 1.55)
            .addScaledVector(right, riding ? 0 : 0.30);
        this.mesh.position.y -= riding ? 0.24 : 0.17;
        center.copy(viewer);
        if (!riding) center.y = this.mesh.position.y;
        this.mesh.lookAt(center);
    }

    control(label, x, y, w, h, action, selected = false, disabled = false) {
        const ink = this.ink;
        ink.beginPath();
        ink.roundRect(x, y, w, h, 14);
        ink.fillStyle = disabled ? '#243449' : selected ? '#44ded0' : '#233d53';
        ink.fill();
        ink.fillStyle = disabled ? '#a5bdd0' : selected ? '#092634' : '#edf9ff';
        ink.font = '600 23px system-ui';
        ink.textAlign = 'center';
        ink.textBaseline = 'middle';
        ink.fillText(label, x + w / 2, y + h / 2, w - 16);
        this.buttons.push({ label, x, y, w, h, action, disabled });
    }

    draw(title, subtitle, detail, rows) {
        const ink = this.ink;
        this.buttons = [];
        ink.fillStyle = '#0b1c30';
        ink.fillRect(0, 0, width, height);
        ink.fillStyle = '#44ded0';
        ink.fillRect(0, 0, width, 8);
        ink.textAlign = 'left';
        ink.textBaseline = 'alphabetic';
        ink.fillStyle = '#f0f9ff';
        ink.font = 'bold 40px system-ui';
        ink.fillText(title, 32, 65);
        ink.font = '500 25px system-ui';
        ink.fillStyle = '#a5c7dd';
        ink.fillText(subtitle, 32, 101, 855);
        ink.font = '500 22px system-ui';
        ink.fillStyle = '#6ce0d3';
        ink.fillText(detail, 32, 139, 855);
        rows.forEach((row, index) => {
            const cell = (width - 64) / row.length;
            row.forEach(({ label, action, active, disabled }, column) =>
                this.control(label, 32 + column * cell, 165 + index * 61, cell - 10, 51, action, active, disabled));
        });
        this.texture.needsUpdate = true;
    }

    select(uv) {
        const x = uv.x * width;
        const y = (1 - uv.y) * height;
        const item = this.buttons.find(button => x >= button.x && x <= button.x + button.w &&
            y >= button.y && y <= button.y + button.h);
        if (item && !item.disabled) item.action();
    }
}
