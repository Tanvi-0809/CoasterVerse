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

using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.Editor
{
    [InitializeOnLoad]
    internal static class PassthroughCameraAccessProjectSetup
    {
        private static bool _hasPcaPermissionInAndroidManifestCached;

        static PassthroughCameraAccessProjectSetup()
        {
            OVRProjectSetup.AddTask(OVRProjectSetup.TaskGroup.Features, static _ =>
                {
                    var config = OVRProjectConfig.CachedProjectConfig;
                    if (config == null)
                    {
                        return false;
                    }

                    var cameraAccessComponents = FindCameraAccessComponents();
                    if (cameraAccessComponents.Length == 0)
                    {
                        return true;
                    }

                    bool result = true;

                    if (HasPcaCamera(cameraAccessComponents))
                    {
                        result &= config.isPassthroughCameraAccessEnabled &&
                                  config.insightPassthroughSupport != OVRProjectConfig.FeatureSupport.None &&
                                  HasPermissionInAndroidManifest(OVRPermissionsRequester.PassthroughCameraAccessPermission, ref _hasPcaPermissionInAndroidManifestCached);
                    }


                    return result;
                }, BuildTargetGroup.Android, OVRProjectSetup.TaskTags.RegenerateAndroidManifest, static _ =>
                {
                    var config = OVRProjectConfig.CachedProjectConfig;
                    if (config == null)
                    {
                        return;
                    }

                    var cameraAccessComponents = FindCameraAccessComponents();
                    if (HasPcaCamera(cameraAccessComponents))
                    {
                        if (config.insightPassthroughSupport == OVRProjectConfig.FeatureSupport.None)
                        {
                            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Supported;
                        }
                        config.isPassthroughCameraAccessEnabled = true;
                        EditorUtility.SetDirty(config);
                    }
                }, OVRProjectSetup.TaskLevel.Required, null,
                "Passthrough Camera Access requires:\n" +
                $"- For RGB cameras (Left/Right): '{OVRPermissionsRequester.PassthroughCameraAccessPermission}' permission and 'Passthrough Support' enabled."
                );

            OVRProjectSetup.AddTask(OVRProjectSetup.TaskGroup.Features, static _ =>
                {
                    var config = OVRProjectConfig.CachedProjectConfig;
                    if (config == null)
                    {
                        return false;
                    }

                    if (!config.isPassthroughCameraAccessEnabled
                        )
                    {
                        return true;
                    }

                    var cameraAccessComponents = FindCameraAccessComponents();
                    if (cameraAccessComponents.Length == 0)
                    {
                        return true;
                    }

                    var ovrManager = Object.FindAnyObjectByType<OVRManager>(FindObjectsInactive.Include);
                    if (ovrManager == null)
                    {
                        return true;
                    }

                    bool result = true;

                    if (HasPcaCamera(cameraAccessComponents))
                    {
                        result &= ovrManager.requestPassthroughCameraAccessPermissionOnStartup;
                    }


                    return result;
                }, BuildTargetGroup.Android, OVRProjectSetup.TaskTags.None, static _ =>
                {
                    var ovrManager = Object.FindAnyObjectByType<OVRManager>(FindObjectsInactive.Include);
                    if (ovrManager == null)
                    {
                        return;
                    }

                    var cameraAccessComponents = FindCameraAccessComponents();
                    if (HasPcaCamera(cameraAccessComponents))
                    {
                        ovrManager.requestPassthroughCameraAccessPermissionOnStartup = true;
                    }


                    EditorUtility.SetDirty(ovrManager);
                }, OVRProjectSetup.TaskLevel.Optional,
                message: "When using Passthrough Camera Access in your project, it's required to perform a runtime permission request. " +
                "Hit Apply to have OVRManager request the permission automatically on app startup. It is " +
                "recommended to hit Ignore and manage the runtime permission yourself.",
                fixMessage: "OVRManager will request camera runtime permissions on app startup");
        }

        private static PassthroughCameraAccess[] FindCameraAccessComponents()
        {
#if UNITY_6000_4_OR_NEWER
            return Object.FindObjectsByType<PassthroughCameraAccess>(FindObjectsInactive.Include);
#else
            return Object.FindObjectsByType<PassthroughCameraAccess>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#endif
        }

        private static bool HasPcaCamera(PassthroughCameraAccess[] cameraAccessComponents) => cameraAccessComponents.Any(static x => x.CameraPosition is PassthroughCameraAccess.CameraPositionType.Left or PassthroughCameraAccess.CameraPositionType.Right);

        private static bool HasPermissionInAndroidManifest(string permission, ref bool cached)
        {
            if (!cached)
            {
                cached = OVRManifestPreprocessor.HasManifestPermission(permission);
            }
            return cached;
        }
    }
}
