# CoasterVerse WebXR

The deployable workshop in this directory uses the browser's XR runtime through Three.js. It requests an immersive session from an explicit button press. Both the workshop and its separate session probe support VR and MR, where the runtime grants the requested mode.

The ten track types and connection directions come from the Unity workshop scene. Regenerate `src/track-catalog.json` with **CoasterVerse > Build > Export Browser Track Catalog**. The browser renders procedural rails and a cart from that data and runs its own coaster simulation. It retains the Unity conventions for 0.25×, 0.5× and 1× construction, downhill acceleration, friction, open ends and gaps. Unity meshes, collision physics, effects, and the exact ride model remain in the Unity project.

## Build and verify

Run `npm ci`, `npm run build` and `npm test` from this directory. The tests use installed Chrome and an isolated Quest 3 emulator. Set `CHROME_PATH` to override the default macOS Chrome path. The emulator is excluded from the production bundle.

Deploy `dist/` at the root of a static HTTPS site. Use `node tests/hosted-player.mjs https://your-site.example/` to smoke-test the hosted assets and check that VR and MR produce immersive WebXR frames. The session probe lives at `/probe.html`.

In Quest Browser, enter VR and point a controller at the WorkshopMenu. Aim at the floor to build. Start Cart runs the miniature simulation, and Enter Coaster Ride switches to the original scale and moves the XR tracking origin with the cart. The headset continues to control head pose. Pause, resume, restart, or exit from the ride panel. Button A recovers the workshop menu. Button B exits a ride, then exits the session when pressed in the workshop.

Open **Speed** from the workshop or while watching the normal cart simulation. Slow, Normal, Fast and Extreme launch at 2.5, 5, 8 and 12 m/s at Original scale. Increase and Decrease adjust the launch in 0.5 m/s steps from 1 to 12 m/s at Original scale. The display converts both selected and live speeds to the active scale. Adjustments during normal simulation change the moving cart's speed gradually. First-person rides cap both rail and falling speed at 3.5 m/s.

Lift Assist is enabled by default. It builds forward momentum when speed falls below its minimum, while gravity and friction still govern higher speeds. Realistic Physics uses signed slope acceleration and friction, so a cart without enough momentum may stall or roll back. Both modes still fall at an open end or a gap.

In MR, look at a horizontal surface until a ring appears, then select to set the build plane. Choose Enter Coaster Ride to end MR and return to the web page. Select Enter VR to start the ride. End XR Session and choose Enter MR again to return to room-scale construction. The page keeps the track and scale between sessions. Reacquire the surface after entering a new MR reference space. Room anchors and saved tracks across reloads are outside this build. Confirm passthrough, pinch selection and real-room placement on the headset.

## Unity export path

The WebXR branch also pins De-Panther WebXR Export 0.25.0 and includes a native Unity export command. The browser-only scene generator reuses the original Unity WorkshopMenu, track prefabs, simulation and immersive ride controller. It removes the native rig from the generated copy and assigns the WebXR loader only to WebGL. The native launch scene stays separate.

Install Web Build Support for Unity 6000.3.22f1. Allow Unity to resolve the OpenUPM package. **CoasterVerse > Build > Validate Browser WebXR Scene** checks the generated camera and track catalog. **Build Browser WebXR** exports the temporary scene into `Builds/WebXR/`. The command uses uncompressed Unity assets. An HTTPS static host should serve `.wasm` as `application/wasm`.
