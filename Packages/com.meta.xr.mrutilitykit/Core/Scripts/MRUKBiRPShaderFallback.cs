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

using UnityEngine;

namespace Meta.XR.MRUtilityKit
{
    /// <summary>
    /// Swaps this object's materials from MRUK's URP shaders to their BiRP (Legacy) twins on Awake so package prefabs do not render magenta under the Built-in Render Pipeline.
    /// </summary>
    [AddComponentMenu("Meta/MR Utility Kit/MRUK BiRP Shader Fallback")]
    public class MRUKBiRPShaderFallback : MonoBehaviour
    {
        private void Awake()
        {
            if (MRUKShaderCompatibility.SwapToBiRPVariantsIfNeeded(gameObject))
            {
                Debug.LogWarning(
                    $"[MRUK] '{name}' used URP shaders that are unsupported by the Built-in Render Pipeline, so its " +
                    "materials were swapped to BiRP (Legacy) variants at runtime. For a cleaner setup, use your own " +
                    "prefabs authored with BiRP shaders instead of MRUK's sample prefabs.",
                    this);
            }
        }
    }
}
