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

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Meta.XR.MRUtilityKit
{
    /// <summary>
    /// Maps MRUK's package URP shaders to their BiRP (Legacy) twins so BiRP projects can repoint materials that would otherwise render magenta.
    /// </summary>
    internal static class MRUKShaderCompatibility
    {
        private static readonly Dictionary<string, string> UrpToBiRP = new()
        {
            { "Meta/MRUK/MixedReality/MRUKLit", "Meta/MRUK/MixedReality/MRUKLitBiRP (Legacy)" },
            { "MixedReality/SceneMeshDefault", "MixedReality/SceneMeshDefaultBiRP (Legacy)" },
            { "Meta/MRUK/MixedReality/InvisibleOccluder", "Meta/MRUK/MixedReality/InvisibleOccluderBiRP (Legacy)" },
            { "Meta/MRUK/Scene/HighlightsAndShadows", "Meta/MRUK/Scene/HighlightsAndShadowsBiRP (Legacy)" },
        };

        /// <summary>
        /// Maps each MRUK package URP shader name to the name of its BiRP (Legacy) twin.
        /// </summary>
        public static IReadOnlyDictionary<string, string> UrpToBiRPShaderNames => UrpToBiRP;

        /// <summary>
        /// True when the Built-in Render Pipeline is active (no Scriptable Render Pipeline is assigned).
        /// </summary>
        public static bool IsBuiltInRenderPipelineActive
        {
            get
            {
                return GraphicsSettings.defaultRenderPipeline == null
                       && GraphicsSettings.currentRenderPipeline == null;
            }
        }

        /// <summary>
        /// Resolves the BiRP (Legacy) twin of an MRUK URP shader.
        /// </summary>
        /// <param name="urpShader">The URP shader to find a BiRP twin for.</param>
        /// <param name="biRPShader">The resolved BiRP (Legacy) shader, or null when none applies.</param>
        /// <returns>
        /// True if a BiRP twin was found; false if the shader name is unmapped or its twin could not be
        /// found (e.g. stripped from the build).
        /// </returns>
        public static bool TryGetBiRPVariant(Shader urpShader, out Shader biRPShader)
        {
            biRPShader = null;
            if (urpShader == null || !UrpToBiRP.TryGetValue(urpShader.name, out var biRPName))
            {
                return false;
            }

            biRPShader = Shader.Find(biRPName);
            return biRPShader != null;
        }

        /// <summary>
        /// Swaps a material's shader to its BiRP (Legacy) twin when the Built-in Render Pipeline is active
        /// and the material uses a mapped MRUK URP shader. The shared material is mutated in place.
        /// </summary>
        /// <param name="material">The material to repoint to a BiRP shader. Ignored when null.</param>
        /// <returns>True if the material's shader was swapped; false otherwise.</returns>
        public static bool SwapToBiRPVariantIfNeeded(Material material)
        {
            // Mutate the shared material in place: under BiRP every user of an MRUK material wants the twin.
            if (material != null && IsBuiltInRenderPipelineActive &&
                TryGetBiRPVariant(material.shader, out var biRPShader))
            {
                material.shader = biRPShader;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Swaps the shaders of every material on a GameObject's renderers (including inactive children) to
        /// their BiRP (Legacy) twins when the Built-in Render Pipeline is active. The shared materials are
        /// mutated in place.
        /// </summary>
        /// <param name="root">The root GameObject whose renderer materials are inspected. Ignored when null.</param>
        /// <returns>True if at least one material's shader was swapped; false otherwise.</returns>
        public static bool SwapToBiRPVariantsIfNeeded(GameObject root)
        {
            if (root == null || !IsBuiltInRenderPipelineActive)
            {
                return false;
            }

            var swapped = false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var material in renderer.sharedMaterials)
                {
                    swapped |= SwapToBiRPVariantIfNeeded(material);
                }
            }

            return swapped;
        }
    }
}
