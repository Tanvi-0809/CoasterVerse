/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Collections;
using System.Runtime.InteropServices;
using Meta.XR.MRUtilityKit;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Assertions;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Meta.XR.Telemetry;
using Debug = UnityEngine.Debug;

namespace Meta.XR
{
    /// <summary>
    /// Provides access to the Passthrough Camera Access API.<br/>
    /// This component requires the "horizonos.permission.HEADSET_CAMERA" permission to be present in AndroidManifest.xml:
    /// <code>&lt;uses-permission android:name="horizonos.permission.HEADSET_CAMERA" /&gt;</code>
    /// See documentation: https://developers.meta.com/horizon/documentation/unity/unity-pca-overview/
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PassthroughCameraAccess : MonoBehaviour
    {
        private static string GetCameraPermission(CameraPositionType cameraPosition) =>
            OVRPermissionsRequester.PassthroughCameraAccessPermission;
        private static string GetNoPermissionMessage(CameraPositionType cameraPosition) => nameof(PassthroughCameraAccess) + " doesn't have the required camera permission: " + GetCameraPermission(cameraPosition) + ". Please verify that the permission is granted before using this API.";

        /// <summary>
        /// Possible positions of the camera (Left or Right).
        /// </summary>
        public enum CameraPositionType
        {
            Left,
            Right,
        }
        /// <summary>Requested camera position. To access both left and right camera simultaneously, create two instances of <see cref="PassthroughCameraAccess"/> with different <see cref="PassthroughCameraAccess.CameraPosition"/></summary>
        [SerializeField] public CameraPositionType CameraPosition;
        /// <summary>The requested resolution of the camera. If the requested resolution is not present in <see cref="GetSupportedResolutions"/>, these rules are applied in order:<br/>
        /// - Tries to pick the first smaller resolution with the same aspect ratio.<br/>
        /// - Tries to pick the first smaller resolution.<br/>
        /// - Picks the smallest supported resolution.<br/></summary>
        [SerializeField] public Vector2Int RequestedResolution = new Vector2Int(1280, 960);
        [Tooltip("Maximum framerate for the camera stream (frames per second). The actual framerate may vary based on lighting conditions and the current workload.")]
        [SerializeField] private int _maxFramerate = 60;
        [Tooltip("If set, PassthroughCameraAccess will assign its internal Texture2D into this Material each frame.")]
        [SerializeField] public Material TargetMaterial;

        [Tooltip("(Optional) The name of the texture property to update. If blank, uses _MainTex.")]
        [SerializeField] private string _texturePropertyName = "";

        private const long TicksPerMicrosecond = 10;

        private int _texturePropertyID;
        private static readonly PassthroughCameraAccess[] _instances = new PassthroughCameraAccess[(int)MRUKNativeFuncs.MrukCameraSource.Count];
        private Texture _texture;
        private int _currentCameraIndex;

        private bool? _isPlaying;
        private int _lastUpdatedImageFrame;
        private bool _wasPlayingBeforePause;
        private long _timestampNsMonotonic; // same time base as XrTime
        private NativeArray<Color32> _colorsBuffer;
        private bool _hasPermission;

        private const int ImageHistorySize = 32;
        // The shared library keys camera images by their monotonic timestamp, but Timestamp is
        // built from the realtime one. Only the camera knows the exact pairing of the two - the
        // offset between the clocks is sampled per image and drifts between samples - so the pair
        // is recorded here as each image arrives. A Microseconds of 0 marks an unused entry.
        private readonly (long Microseconds, long NsMonotonic)[] _imageTimestamps = new (long, long)[ImageHistorySize];
        private int _nextImageTimestampIndex;

        /// <summary>
        /// Maximum framerate for the camera stream (frames per second). The actual framerate may vary based on lighting conditions and the current workload.
        /// This property can only be changed when the component is disabled.
        /// </summary>
        public int MaxFramerate
        {
            get => _maxFramerate;
            set
            {
                if (enabled)
                {
                    Debug.LogError($"{nameof(MaxFramerate)} can only be changed while {nameof(PassthroughCameraAccess)} is not running. Please disable the component before setting {nameof(MaxFramerate)}.");
                }
                else
                {
                    _maxFramerate = Mathf.Clamp(value, 1, int.MaxValue);
                }
            }
        }

        /// <summary>
        /// The name of the texture property to update. If changed at runtime,
        /// we recache the shader property ID so that Material.SetTexture(...) uses the new name.
        /// </summary>
        public string TexturePropertyName
        {
            get => _texturePropertyName;
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value), "TexturePropertyName cannot be null.");
                }

                if (_texturePropertyName == value)
                {
                    return;
                }

                _texturePropertyName = value;
                _texturePropertyID = Shader.PropertyToID(string.IsNullOrEmpty(value) ? "_MainTex" : value);
            }
        }

        /// <summary>Indicates whether the component is enabled and has received the camera image at least once.</summary>
        public bool IsPlaying => _isPlaying == true;

        /// <summary>Timestamp associated with the latest camera image.</summary>
        public DateTime Timestamp { get; private set; }

        /// <summary>The current resolution of the camera. May be different from the <see cref="RequestedResolution"/>.</summary>
        public Vector2Int CurrentResolution { get; private set; }

        /// <summary>The static intrinsic parameters of the sensor. These parameters become available after the <see cref="PassthroughCameraAccess"/> is enabled and never change after that.</summary>
        public CameraIntrinsics Intrinsics { get; private set; }


        /// <summary>
        /// Retrieves color data of the latest camera image. Use this method to process camera images on CPU.<br/>
        /// Do not cache, modify or dispose the contents of the returned native array.<br/>
        /// NOTE: this method is expensive, consider using a non-blocking version of <see cref="AsyncGPUReadback"/> instead.
        /// </summary>
        /// <returns>Native array that contains all pixels of the captured image.</returns>
        public NativeArray<Color32> GetColors()
        {
            if (!ValidateState())
            {
                return default;
            }
            if (!_colorsBuffer.IsCreated)
            {
                _colorsBuffer = new NativeArray<Color32>(CurrentResolution.x * CurrentResolution.y, Allocator.Persistent);
            }
            AsyncGPUReadback.RequestIntoNativeArray(ref _colorsBuffer, _texture).WaitForCompletion();
            return _colorsBuffer;
        }

        /// <summary>Retrieves GPU texture of the latest camera image. Use this method to access camera images on GPU.<br/>
        /// The texture is updated in render thread before the frame is displayed. This means that performing blocking operations such as Graphics.Blit() will pick the texture from the previous frame. To access the latest texture on CPU, use <see cref="AsyncGPUReadback"/> instead.</summary>
        /// <returns>Texture with the latest camera image.</returns>
        public Texture GetTexture()
        {
            if (!ValidateState())
            {
                return null;
            }
            return _texture;
        }

        private bool ValidateState()
        {
            if (!enabled)
            {
                Debug.LogError(nameof(PassthroughCameraAccess) + " is not enabled. Please enable the component before accessing this API.", this);
                return false;
            }
            if (!_hasPermission)
            {
                Debug.LogError(GetNoPermissionMessage(CameraPosition), this);
                return false;
            }
            return true;
        }

        /// <summary>Returns 'true' if the camera texture was updated this frame.</summary>
        public bool IsUpdatedThisFrame => _lastUpdatedImageFrame == Time.frameCount;

        /// <summary>Returns true if the current headset supports Passthrough Camera Access.</summary>
        public static bool IsSupported
        {
            get
            {
                var headset = OVRPlugin.GetSystemHeadsetType();
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
                // Desktop (Editor or standalone Windows player) streams over Link,
                // where the runtime reports a Meta_Link_* headset.
                if (!Application.isMobilePlatform)
                {
                    return headset is OVRPlugin.SystemHeadset.Meta_Link_Quest_3 or OVRPlugin.SystemHeadset.Meta_Link_Quest_3S or OVRPlugin.SystemHeadset.None
                        or OVRPlugin.SystemHeadset.Meta_Link_VR_Glasses;
                }
#endif

                if (headset is not (OVRPlugin.SystemHeadset.Meta_Quest_3 or OVRPlugin.SystemHeadset.Meta_Quest_3S
                    or OVRPlugin.SystemHeadset.Meta_VR_Glasses))
                {
                    return false;
                }

                using var vrosClass = new AndroidJavaClass("vros.os.VrosBuild");
                var osVersion = vrosClass.CallStatic<int>("getSdkVersion");
                const int minSupportedVersion = 74;
                return osVersion >= minSupportedVersion;
            }
        }

        private void Update()
        {
            if (!_isPlaying.HasValue)
            {
                return;
            }

            long timestampMicroseconds = 0;
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
            // Desktop/Link uses the CPU acquire path (PcaCameraOpenXR::acquireLatestCpuImage).
            if (!Application.isMobilePlatform)
            {
                unsafe
                {
                    byte* buffer = MRUKNativeFuncs.CameraAcquireLatestCpuImage != null
                        ? MRUKNativeFuncs.CameraAcquireLatestCpuImage(_currentCameraIndex, ref timestampMicroseconds, ref _timestampNsMonotonic)
                        : null;
                    if (buffer == null)
                    {
                        return;
                    }
                    try
                    {
                        var tex2d = _texture as Texture2D;
                        Assert.IsNotNull(tex2d);
                        tex2d.LoadRawTextureData((IntPtr)buffer, CurrentResolution.x * CurrentResolution.y * sizeof(Color32));
                        tex2d.Apply();
                    }
                    finally
                    {
                        MRUKNativeFuncs.CameraReleaseLatestCpuImage?.Invoke(_currentCameraIndex);
                    }
                }
            }
            else
#endif
            {
                if (!MRUKNativeFuncs.CameraGetLatestImage(_currentCameraIndex, ref timestampMicroseconds, ref _timestampNsMonotonic))
                {
                    return;
                }
                PcaDebugLog("GL.IssuePluginEvent");
                GL.IssuePluginEvent(Marshal.GetFunctionPointerForDelegate(MRUKNativeFuncs.CameraUpdateNativeTexture), _currentCameraIndex);
                GL.InvalidateState(); // Needed because native code modifies render state
            }

            _isPlaying = true;
            Timestamp = DateTime.UnixEpoch.AddTicks(timestampMicroseconds * TicksPerMicrosecond);
            _imageTimestamps[_nextImageTimestampIndex] = (timestampMicroseconds, _timestampNsMonotonic);
            _nextImageTimestampIndex = (_nextImageTimestampIndex + 1) % ImageHistorySize;
            _lastUpdatedImageFrame = Time.frameCount;

            if (TargetMaterial)
            {
                if (TargetMaterial.HasProperty(_texturePropertyID))
                {
                    TargetMaterial.SetTexture(_texturePropertyID, _texture);
                }
                else
                {
                    Debug.LogWarning($"Texture property '{_texturePropertyName}' not found on the material for GameObject {gameObject.name}.", this);
                }
            }
        }

        /// <summary>Retrieves the dynamic capture parameters the camera reported for one specific camera image. Unlike <see cref="Intrinsics"/>, these change from frame to frame.<br/>
        /// Only the most recent camera image timestamps can be looked up, older ones are dropped.<br/>
        /// The camera delivers an image and the metadata describing it independently, so this can return <c>null</c> for the image that arrived this frame and then succeed for that same image a frame or two later.</summary>
        /// <param name="timestamp">The <see cref="Timestamp"/> of the camera image.</param>
        /// <returns>The metadata of that camera image, or <c>null</c> if the image is no longer available or the camera didn't report metadata for it.</returns>
        public FrameMetadata? GetFrameMetadata(DateTime timestamp)
        {
            if (!ValidateIsPlaying() || MRUKNativeFuncs.CameraGetFrameMetadata == null)
            {
                return null;
            }
            // The inverse of how Timestamp is built in Update(), so a Timestamp round-trips exactly.
            long timestampMicroseconds = (timestamp.ToUniversalTime() - DateTime.UnixEpoch).Ticks / TicksPerMicrosecond;
            // 0 marks an unused history entry, so it identifies no image.
            if (timestampMicroseconds == 0)
            {
                return null;
            }
            long timestampNsMonotonic = 0;
            foreach (var image in _imageTimestamps)
            {
                if (image.Microseconds == timestampMicroseconds)
                {
                    timestampNsMonotonic = image.NsMonotonic;
                    break;
                }
            }
            if (timestampNsMonotonic == 0)
            {
                return null;
            }

            if (!MRUKNativeFuncs.CameraGetFrameMetadata(_currentCameraIndex, timestampNsMonotonic, out var metadata))
            {
                return null;
            }
            const long nanosecondsPerTick = 100;
            return new FrameMetadata
            {
                ExposureDuration = metadata.exposureDurationNanoseconds >= 0
                    ? new TimeSpan(metadata.exposureDurationNanoseconds / nanosecondsPerTick)
                    : TimeSpan.Zero,
                SensorSensitivity = Mathf.Max(metadata.sensorSensitivity, 0),
                LensFocalLength = metadata.lensFocalLength,
                LensFocusDistance = metadata.lensFocusDistance
            };
        }

        private void Awake()
        {
            if (_texturePropertyName == null)
            {
                throw new InvalidOperationException("_texturePropertyName cannot be null.");
            }

            _texturePropertyID = Shader.PropertyToID(string.IsNullOrEmpty(_texturePropertyName) ? "_MainTex" : _texturePropertyName);
        }

        private void Start()
        {
            var unifiedEvent = new UnifiedEventData(TelemetryConstants.EventName.LoadPassthroughCameraAccess);
            unifiedEvent.SendMRUKEvent();
        }

        private void OnEnable()
        {
            string permission = GetCameraPermission(CameraPosition);
            _hasPermission = Permission.HasUserAuthorizedPermission(permission);
            if (_hasPermission)
            {
                TryPlayOrDisable();
            }
            else
            {
                Debug.LogWarning(nameof(PassthroughCameraAccess) + " doesn't have the required camera permission: " + permission +
                                 ". Waiting for permission before enabling the camera...\n" +
                                 "To request camera permission, AndroidManifest.xml should contain this entry:\n" +
                                 $"<uses-permission android:name=\"{permission}\" />");
                StartCoroutine(WaitForPermissionsAndPlay());
            }
        }

        private void OnValidate()
        {
            _maxFramerate = Mathf.Clamp(_maxFramerate, 1, int.MaxValue);
            RequestedResolution.Clamp(new Vector2Int(1, 1), new Vector2Int(int.MaxValue, int.MaxValue));
        }

        private IEnumerator WaitForPermissionsAndPlay()
        {
            while (true)
            {
                _hasPermission = Permission.HasUserAuthorizedPermission(GetCameraPermission(CameraPosition));
                if (_hasPermission)
                {
                    break;
                }
                yield return null;
            }
            TryPlayOrDisable();
        }

        private void OnDisable()
        {
            StopCoroutine(WaitForPermissionsAndPlay());
            if (_isPlaying.HasValue)
            {
                Stop();
                if (_texture != null)
                {
                    Destroy(_texture);
                    _texture = null;
                }
                CurrentResolution = Vector2Int.zero;
            }
            if (_colorsBuffer.IsCreated)
            {
                _colorsBuffer.Dispose();
            }
        }

        private void OnApplicationFocus(bool isFocused)
        {
            if (isFocused)
            {
                MRUKNativeFuncs.CameraOnApplicationFocused?.Invoke();
            }
        }

        private void OnApplicationPause(bool isPaused)
        {
            PcaDebugLog($"OnApplicationPause {isPaused} {_currentCameraIndex}, CurrentResolution:{CurrentResolution}");
            if (isPaused)
            {
                if (_isPlaying.HasValue)
                {
                    _wasPlayingBeforePause = true;
                    Stop();
                }
            }
            else if (_wasPlayingBeforePause)
            {
                _wasPlayingBeforePause = false;
                Play(CurrentResolution);
            }
        }

        private void TryPlayOrDisable()
        {
            if (!Play(RequestedResolution))
            {
                enabled = false;
            }
        }

        private bool Play(Vector2Int resolution)
        {
            Assert.IsFalse(_isPlaying.HasValue);
            _currentCameraIndex = GetCameraIndex(CameraPosition);
            if (_instances[_currentCameraIndex] != null)
            {
                Debug.LogError($"Only one instance of {nameof(PassthroughCameraAccess)} is allowed per camera position ({_currentCameraIndex}). Please ensure you're not creating two instances with the same '{nameof(CameraPosition)}'.", this);
                return false;
            }
            int w = resolution.x;
            int h = resolution.y;
            MRUKNativeFuncs.MrukCameraIntrinsics intrinsics = default;
            if (!MRUKNativeFuncs.CameraPlay(_currentCameraIndex, ref w, ref h, ref intrinsics, _maxFramerate))
            {
                if (w == -1 || h == -1)
                {
                    Debug.LogError($"Requested resolution {resolution} is too small.", this);
                }
                else
                {
#if UNITY_EDITOR
                    IssueTracker.TrackError(IssueTracker.SDK.MRUK, "mruk-passthrough-camera-play-failed",
                        $"{nameof(PassthroughCameraAccess)} failed to play camera at index {_currentCameraIndex}. " +
                        "Requires: 'Meta Horizon Link' v85 (or newer) or 'Meta XR Simulator' v85 (or newer), " +
                        "and Quest 3 or Quest 3S headset running HzOS v85 (or newer).");
#else
                    Debug.LogError($"{nameof(PassthroughCameraAccess)} failed to play camera at index {_currentCameraIndex}.", this);
#endif
                }
                return false;
            }
            PcaDebugLog($"Play() {_currentCameraIndex} {w}x{h}");
            _instances[_currentCameraIndex] = this;

            if (resolution != Vector2Int.zero && resolution != new Vector2Int(w, h))
            {
                Debug.LogWarning($"Requested resolution {resolution} is not supported, using ({w}, {h}) instead.");
            }
            Assert.IsFalse(_isPlaying.HasValue);
            _isPlaying = false;
            CurrentResolution = new Vector2Int(w, h);


            Intrinsics = new CameraIntrinsics
            {
                FocalLength = intrinsics.focalLength,
                PrincipalPoint = intrinsics.principalPoint,
                SensorResolution =
                    intrinsics.sensorResolution,
                LensOffset = MakeLensOffset(intrinsics.lensTranslation, intrinsics.lensRotation)
            };


            if (_texture == null)
            {
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
                // Desktop/Link uses a CPU Texture2D target (filled by LoadRawTextureData).
                if (!Application.isMobilePlatform)
                {
                    _texture = new Texture2D(CurrentResolution.x, CurrentResolution.y, TextureFormat.RGBA32, false);
                    return true;
                }
#endif
                bool isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                var format = isLinear ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm;
                var rt = new RenderTexture(CurrentResolution.x, CurrentResolution.y, 0, format)
                {
                    useMipMap = false,
                    autoGenerateMips = false
                };
                rt.Create();
                _texture = rt;
            }
            MRUKNativeFuncs.CameraSetNativeTexture(_currentCameraIndex, _texture.GetNativeTexturePtr());
            return true;
        }

        private void Stop()
        {
            PcaDebugLog($"Stop() {_currentCameraIndex}");
            _instances[_currentCameraIndex] = null;
            if (MRUKNativeFuncs.CameraStop != null)
            {
                MRUKNativeFuncs.CameraStop(_currentCameraIndex);
                GL.IssuePluginEvent(Marshal.GetFunctionPointerForDelegate(MRUKNativeFuncs.CameraUpdateNativeTexture), _currentCameraIndex);
            }
            _isPlaying = null;
            Timestamp = default;
            Intrinsics = default;
            Array.Clear(_imageTimestamps, 0, _imageTimestamps.Length);
            _nextImageTimestampIndex = 0;
            PcaDebugLog("GL.IssuePluginEvent() after CameraStop()");
        }

        private static int GetCameraIndex(CameraPositionType cameraPosition)
        {
            switch (cameraPosition)
            {
                case CameraPositionType.Left:
                case CameraPositionType.Right:
                    return (int)cameraPosition;
                default: throw new Exception($"Invalid camera position: {cameraPosition}.");
            }
        }

        /// <summary>Retrieves supported resolutions of the given camera.</summary>
        /// <param name="cameraPosition">The position of the camera (Left or Right).</param>
        /// <returns>An array containing all supported resolutions.</returns>
        public static unsafe Vector2Int[] GetSupportedResolutions(CameraPositionType cameraPosition)
        {
            if (!Permission.HasUserAuthorizedPermission(GetCameraPermission(cameraPosition)))
            {
                Debug.LogError(GetNoPermissionMessage(cameraPosition));
                return Array.Empty<Vector2Int>();
            }
            int cameraIndex = GetCameraIndex(cameraPosition);
            int len = 0;
            Vector2Int* buffer = MRUKNativeFuncs.CameraGetSupportedResolutions(cameraIndex, ref len);
            var result = new Vector2Int[len];
            for (uint i = 0; i < len; ++i)
            {
                result[i] = buffer[i];
            }
            MRUKNativeFuncs.CameraFreeSupportedResolutions(buffer);
            return result;
        }

        /// <summary>Returns a world-space ray going from camera through a viewport point.</summary>
        /// <param name="viewportPoint">Viewport-space is normalized and relative to the camera. The bottom-left of the camera is (0,0); the top-right is (1,1).</param>
        /// <param name="cameraPose">Optional camera pose that should be used for calculation. For example, you can cache <see cref="GetCameraPose"/>, do a long-running image processing, then use the cached camera pose with this method.</param>
        /// <returns>World-space ray.</returns>
        public Ray ViewportPointToRay(Vector2 viewportPoint, Pose? cameraPose = null
            )
        {
            if (!ValidateIsPlaying())
            {
                return default;
            }
            var camPose = cameraPose ?? GetCameraPose(
                );
            var direction = camPose.rotation * ViewportPointToLocalRay(viewportPoint
                ).direction;
            return new Ray(camPose.position, direction);
        }

        // The PCA texture is flipped vertically (MrukConfig.flipPcaTextureVertically), so its Y is mirrored to the bottom-up viewport orientation
        private static Vector2 GetViewportPrincipalPoint(CameraIntrinsics intrinsics)
        {
            Vector2 principalPoint = intrinsics.PrincipalPoint;
            return new Vector2(principalPoint.x, intrinsics.SensorResolution.y - principalPoint.y);
        }

        private Ray ViewportPointToLocalRay(Vector2 viewportPoint
            )
        {
            var intrinsics =
                Intrinsics;
            var principalPoint = GetViewportPrincipalPoint(intrinsics);
            var sensorCropRegion = CalcSensorCropRegion(
                );
            var focalLength = intrinsics.FocalLength;
            var directionInCamera = new Vector3
            {
                x = (sensorCropRegion.x + sensorCropRegion.width * viewportPoint.x - principalPoint.x) / focalLength.x,
                y = (sensorCropRegion.y + sensorCropRegion.height * viewportPoint.y - principalPoint.y) / focalLength.y,
                z = 1
            };

            return new Ray(Vector3.zero, directionInCamera);
        }

        /// <summary>Transforms <paramref name="worldPosition"/> from world-space into viewport-space.</summary>
        /// <param name="worldPosition">A world-space position.</param>
        /// <param name="cameraPose">Optional camera pose that should be used for calculation. For example, you can cache <see cref="GetCameraPose"/>, do a long-running image processing, then use the cached camera pose with this method.</param>
        /// <returns>Viewport-space coordinate. Viewport-space is normalized and relative to the camera. The bottom-left of the camera is (0,0); the top-right is (1,1).</returns>
        public Vector2 WorldToViewportPoint(Vector3 worldPosition, Pose? cameraPose = null
            )
        {
            if (!ValidateIsPlaying())
            {
                return default;
            }
            Pose camPose = cameraPose ?? GetCameraPose(
                );
            Vector3 positionInCameraSpace = Quaternion.Inverse(camPose.rotation) * (worldPosition - camPose.position);
            var intrinsics =
                Intrinsics;
            var focalLength = intrinsics.FocalLength;
            var principalPoint = GetViewportPrincipalPoint(intrinsics);
            var sensorPoint = new Vector2(
                (positionInCameraSpace.x / positionInCameraSpace.z) * focalLength.x + principalPoint.x,
                (positionInCameraSpace.y / positionInCameraSpace.z) * focalLength.y + principalPoint.y);
            var sensorCropRegion = CalcSensorCropRegion(
                );
            return new Vector2(
                (sensorPoint.x - sensorCropRegion.x) / sensorCropRegion.width,
                (sensorPoint.y - sensorCropRegion.y) / sensorCropRegion.height);
        }

        private static Pose MakeLensOffset(Vector3 lensTranslation, Quaternion lensRotation)
        {
            return new Pose(
                MRUK.FlipZ(lensTranslation),
                Quaternion.Inverse(new Quaternion(-lensRotation[0], -lensRotation[1], lensRotation[2], lensRotation[3])) * Quaternion.Euler(180, 0, 0));
        }

        private Rect CalcSensorCropRegion(
            )
        {
            var sensorResolution = (Vector2)
                Intrinsics.SensorResolution;
            var currentResolution = (Vector2)CurrentResolution;
            Vector2 scaleFactor = currentResolution / sensorResolution;
            scaleFactor /= Mathf.Max(scaleFactor.x, scaleFactor.y);
            return new Rect(
                sensorResolution.x * (1f - scaleFactor.x) * 0.5f,
                sensorResolution.y * (1f - scaleFactor.y) * 0.5f,
                sensorResolution.x * scaleFactor.x,
                sensorResolution.y * scaleFactor.y);
        }

        /// <summary>Retrieves the camera's world-space pose at <see cref="Timestamp"/>.</summary>
        /// <returns>Camera's world-space pose at <see cref="Timestamp"/>.</returns>
        public Pose GetCameraPose(
            )
        {
            if (!ValidateIsPlaying())
            {
                return default;
            }
            if (MRUKNativeFuncs.GetHeadsetPoseAtTime == null)
            {
                return default;
            }
            Vector3 pos = default;
            Quaternion rot = default;
            MRUKNativeFuncs.GetHeadsetPoseAtTime(_timestampNsMonotonic, ref pos, ref rot);
            var headPose = MRUK.FlipZ(new Pose(pos, rot));
            var lensOffset =
                Intrinsics.LensOffset;
            return new Pose(headPose.position + headPose.rotation * lensOffset.position,
                headPose.rotation * lensOffset.rotation);
        }

        private bool ValidateIsPlaying()
        {
            if (IsPlaying)
            {
                return true;
            }
            Debug.LogError(nameof(PassthroughCameraAccess) + " is not playing. Please check the '" + nameof(IsPlaying) + "' before calling this API.", this);
            return false;
        }

        /// <summary>The static intrinsic parameters of the sensor.</summary>
        public struct CameraIntrinsics
        {
            /// <summary>The focal length of the camera.</summary>
            public Vector2 FocalLength;
            /// <summary>The principal point of the camera.</summary>
            public Vector2 PrincipalPoint;
            /// <summary>The sensor resolution of the camera.</summary>
            public Vector2Int SensorResolution;
            /// <summary>The translation and orientation of the camera sensor relative to the headset.</summary>
            public Pose LensOffset;
        }

        /// <summary>The dynamic capture parameters of a single camera image. Not every camera reports every parameter, so each one has a documented value that means "not reported".</summary>
        public struct FrameMetadata
        {
            /// <summary>The duration each pixel was exposed to light. <see cref="TimeSpan.Zero"/> if the camera did not report it.</summary>
            public TimeSpan ExposureDuration;
            /// <summary>The sensor gain in ISO arithmetic units, where ISO 100 is unity gain. 0 if the camera did not report it.</summary>
            public int SensorSensitivity;
            /// <summary>The focal length of the lens, in millimeters. <see cref="float.NaN"/> if the camera did not report it.</summary>
            public float LensFocalLength;
            /// <summary>The distance to the plane of sharpest focus, in diopters (reciprocal meters); 0 means the lens is focused at infinity. <see cref="float.NaN"/> if the camera did not report it.</summary>
            public float LensFocusDistance;
        }

        [System.Diagnostics.Conditional("DEBUG_PASSTHROUGH_CAMERA_ACCESS")]
        private void PcaDebugLog(object msg)
        {
            Debug.LogWarning($"frame:[{Time.frameCount}] PassthroughCamera {_currentCameraIndex}: {msg}");
        }
    }
}
