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
using System.Collections.Generic;
using Meta.XR.ImmersiveDebugger;
using UnityEditor;
using UnityEngine.SceneManagement;
using UnityEngine;

namespace Meta.XR.MRUtilityKit.Editor
{
    [InitializeOnLoad]
    internal static class OVRProjectSetupMRUK
    {
        private const string ShaderMigrationCompletedPrefKeyPrefix = "Meta.XR.MRUK.BiRPShaderMigration.Completed.";

        // GUIDs of the materials to migrate, cached per domain session and shared between the isDone check and the fix.
        // Stored as GUIDs (not live Material references) so they stay valid across asset reimports.
        private static List<string> _materialGuidsToMigrate;

        // EditorPrefs is machine-global, so scope the key to this project.
        private static string ShaderMigrationCompletedPrefKey =>
            ShaderMigrationCompletedPrefKeyPrefix + PlayerSettings.productGUID;

        static OVRProjectSetupMRUK()
        {
            // Scene requirement support
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: buildTargetGroup =>
                {
                    var ovrCameraRig = FindComponentInScene<OVRCameraRig>();
                    var sceneSupport = OVRProjectConfig.CachedProjectConfig.sceneSupport;
                    return
                        ovrCameraRig == null ||
                        sceneSupport == OVRProjectConfig.FeatureSupport.Supported ||
                        sceneSupport == OVRProjectConfig.FeatureSupport.Required;
                },
                message: "MR Utility Kit recommends Scene Support to be set to \"Required\"",
                fix: buildTargetGroup =>
                {
                    var projectConfig = OVRProjectConfig.CachedProjectConfig;
                    projectConfig.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
                    projectConfig.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
                    OVRProjectConfig.CommitProjectConfig(projectConfig);
                },
                fixMessage: "Set Scene Support to \"Required\" in the project config"
            );

            // Immersive Scene Debugger prefab reference
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: buildTargetGroup =>
                {
                    var mruk = FindComponentInScene<MRUK>();
                    return !RuntimeSettings.Instance.ImmersiveDebuggerEnabled || mruk == null || mruk._immersiveSceneDebuggerPrefab != null;
                },
                message: "ImmersiveSceneDebugger prefab reference is missing in MRUK component. Scene debug will be unavailable in Immersive Debugger.",
                fix: buildTargetGroup => ReferenceImmersiveSceneDebuggerFromAsset(),
                fixMessage: "Set ImmersiveSceneDebugger prefab reference in MRUK component"
            );

            // Repoints BiRP-project materials from MRUK's URP shaders to their BiRP (Legacy) twins so they stop rendering magenta.
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: OVRProjectSetup.TaskGroup.Rendering,
                tags: OVRProjectSetup.TaskTags.HeavyProcessing,
                isDone: buildTargetGroup => IsShaderMigrationDone(),
                message: "MR Utility Kit: some materials in your project use URP shaders that do not " +
                         "render in the Built-in Render Pipeline (they appear magenta). Swap them to " +
                         "MRUK's BiRP (Legacy) shader variants.",
                fix: buildTargetGroup => FixShaderMigration(),
                fixMessage: "Reassign affected materials to MRUK's BiRP (Legacy) shader variants"
            );
        }

        private static void ReferenceImmersiveSceneDebuggerFromAsset()
        {
            var mruk = FindComponentInScene<MRUK>();
            const string pathToAsset = "Packages/com.meta.xr.mrutilitykit/Core/Tools/ImmersiveSceneDebugger.prefab";
            mruk._immersiveSceneDebuggerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(pathToAsset);
        }

        private static T FindComponentInScene<T>() where T : Component
        {
            var scene = SceneManager.GetActiveScene();
            var rootGameObjects = scene.GetRootGameObjects();
            foreach (var rootGameObject in rootGameObjects)
            {
                if (rootGameObject.TryGetComponent(out T foundComponent))
                {
                    return foundComponent;
                }
            }
            return null;
        }

        private static bool IsShaderMigrationDone()
        {
            if (EditorPrefs.GetBool(ShaderMigrationCompletedPrefKey, false))
            {
                return true;
            }

            // Cheap check every cycle so the task re-activates if the project later moves to BiRP.
            if (!MRUKShaderCompatibility.IsBuiltInRenderPipelineActive)
            {
                return true;
            }

            // Scan once per domain session and reuse the result for the fix.
            _materialGuidsToMigrate ??= FindMaterialGuidsToMigrate();
            if (_materialGuidsToMigrate.Count == 0)
            {
                MarkShaderMigrationCompleted();
                return true;
            }

            return false;
        }

        private static void FixShaderMigration()
        {
            var guids = _materialGuidsToMigrate ??= FindMaterialGuidsToMigrate();
            var swapped = new List<string>();
            var unresolved = new List<string>();

            var biRPShaders = new Dictionary<string, Shader>();
            foreach (var urpShaderName in MRUKShaderCompatibility.UrpToBiRPShaderNames.Keys)
            {
                var urpShader = Shader.Find(urpShaderName);
                if (urpShader != null &&
                    MRUKShaderCompatibility.TryGetBiRPVariant(urpShader, out var biRPShader))
                {
                    biRPShaders[urpShaderName] = biRPShader;
                }
            }

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            foreach (var guid in guids)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (material == null || material.shader == null)
                {
                    continue;
                }

                if (!biRPShaders.TryGetValue(material.shader.name, out var biRPShader))
                {
                    unresolved.Add(material.name);
                    continue;
                }

                Undo.RegisterCompleteObjectUndo(material, "Migrate material to BiRP (Legacy) shader");
                material.shader = biRPShader;
                EditorUtility.SetDirty(material);
                swapped.Add(material.name);
            }

            Undo.SetCurrentGroupName("MR Utility Kit: Migrate materials to BiRP (Legacy) shaders");
            Undo.CollapseUndoOperations(undoGroup);

            AssetDatabase.SaveAssets();
            _materialGuidsToMigrate = null;

            if (swapped.Count > 0)
            {
                Debug.Log($"MR Utility Kit swapped {swapped.Count} material(s) to BiRP (Legacy) shaders: " +
                          $"{string.Join(", ", swapped)}. Review the changes in source control before committing.");
            }

            if (unresolved.Count > 0)
            {
                Debug.LogWarning($"MR Utility Kit could not resolve BiRP (Legacy) shader variants for " +
                                 $"{unresolved.Count} material(s): {string.Join(", ", unresolved)}. They still " +
                                 "use URP shaders and may render magenta.");
            }

            MarkShaderMigrationCompleted();
        }

        private static List<string> FindMaterialGuidsToMigrate()
        {
            var result = new List<string>();
            var urpShaderNames = MRUKShaderCompatibility.UrpToBiRPShaderNames;

            foreach (var guid in AssetDatabase.FindAssets("t:Material"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);

                // Package materials are read-only on disk and handled at runtime instead.
                if (!path.StartsWith("Assets/", StringComparison.Ordinal))
                {
                    continue;
                }

                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material != null && material.shader != null &&
                    urpShaderNames.ContainsKey(material.shader.name))
                {
                    result.Add(guid);
                }
            }

            return result;
        }

        private static void MarkShaderMigrationCompleted() =>
            EditorPrefs.SetBool(ShaderMigrationCompletedPrefKey, true);
    }
}
