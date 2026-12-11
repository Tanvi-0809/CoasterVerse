import { XRDevice, metaQuest3 } from 'iwer';

export function installEmulator() {
    const device = new XRDevice(metaQuest3);
    device.installRuntime();
    window.coasterverseTestDevice = device;
}
