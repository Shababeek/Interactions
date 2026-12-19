//
//  InteractionOutline.cs
//  Based on QuickOutline (MIT) — https://github.com/chrisnolet/QuickOutline
//  Renamed and namespaced for the Shababeek Interaction System to avoid clashing with a customer's own QuickOutline copy.
//
//  Created by Chris Nolet on 3/30/18.
//  Copyright © 2018 Chris Nolet. All rights reserved.
//

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shababeek.Interactions.Highlight
{
  [DisallowMultipleComponent]
  /// <summary>
  /// Mesh outline / silhouette renderer used by the interaction highlight feedback components.
  /// </summary>
  [AddComponentMenu("Shababeek/Interactions/Feedback/Interaction Outline")]
  public class InteractionOutline : MonoBehaviour {
    private static HashSet<Mesh> registeredMeshes = new HashSet<Mesh>();

    /// <summary>Which parts of the object the outline covers.</summary>
    public enum Mode {
      OutlineAll,
      OutlineVisible,
      OutlineHidden,
      OutlineAndSilhouette,
      SilhouetteOnly,
      /// <summary>
      /// Two passes: the stock outline where the mesh is in view, plus <see cref="hiddenFillMaterial"/>
      /// at <see cref="HiddenOutlineAlpha"/> where something is in front of it. Falls back to
      /// visible only when no hidden material is assigned.
      /// </summary>
      OutlineVisibleAndHidden
    }

    /// <summary>Which parts of the object the outline covers.</summary>
    public Mode OutlineMode {
      get { return outlineMode; }
      set {
        needsUpdate = true;
        if (outlineMode == value) return;
        outlineMode = value;

        // The hidden pass is a second material slot, so switching into or out of the
        // two-pass mode while drawn has to rebuild the renderers' material arrays.
        if (OutlineActive && WantsHiddenPass() != attachedWithHiddenPass) {
          DetachMaterials();
          AttachMaterials();
        }
      }
    }

    /// <summary>Alpha multiplier for the occluded pass of <see cref="Mode.OutlineVisibleAndHidden"/>.</summary>
    public float HiddenOutlineAlpha {
      get { return hiddenOutlineAlpha; }
      set {
        hiddenOutlineAlpha = value;
        needsUpdate = true;
      }
    }

    /// <summary>Outline colour.</summary>
    public Color OutlineColor {
      get { return outlineColor; }
      set {
        outlineColor = value;
        needsUpdate = true;
      }
    }

    /// <summary>Outline thickness.</summary>
    public float OutlineWidth {
      get { return outlineSize; }
      set {
        outlineSize = value;
        needsUpdate = true;
      }
    }

    [Serializable]
    private class ListVector3 {
      public List<Vector3> data;
    }

    [Tooltip("Which parts of the object are outlined: visible, hidden behind other objects, or both.")]
    [SerializeField]
    private Mode outlineMode;

    [SerializeField]
    private Color outlineColor = new Color(1f, 1f, 1f, 0.2f);

    [Tooltip("Outline thickness.")]
    [SerializeField, Range(0f, 50f)]
    private float outlineSize = 0.1f;

    [SerializeField, Range(0f, 1f), Tooltip("Alpha multiplier for the occluded pass in OutlineVisibleAndHidden mode.")]
    private float hiddenOutlineAlpha = 0.5f;

    [Header("Optional")]

    [SerializeField, Tooltip("Occluded pass for OutlineVisibleAndHidden: a material that draws the outline where geometry "
    + "is in front of the mesh (takes _OutlineColor, _OutlineWidth and, if exposed, _ZTest). Unused by the other modes.")]
    private Material hiddenFillMaterial;

    [SerializeField, Tooltip("Precompute enabled: Per-vertex calculations are performed in the editor and serialized with the object. "
    + "Precompute disabled: Per-vertex calculations are performed at runtime in Awake(). This may cause a pause for large meshes.")]
    private bool precomputeOutline;

    [SerializeField, HideInInspector]
    private List<Mesh> bakeKeys = new List<Mesh>();

    [SerializeField, HideInInspector]
    private List<ListVector3> bakeValues = new List<ListVector3>();

    private Renderer[] renderers;
    //private Material outlineMaskMaterial;
    private Material outlineFillMaterial;
    private Material outlineHiddenMaterial;
    private Material[][] originalSharedMaterials;
    private bool attachedWithHiddenPass;
    private bool warnedNoHiddenMaterial;

    private bool needsUpdate;

    // Desired visibility. Defaults to true so legacy users that toggle the
    // component (e.g. ClawItemOutlineFeedback) keep the old enable=show behavior.
    // Survives the scene-load race where a driver hides the outline in Awake
    // before this component's OnEnable has attached anything.
    private bool outlineRequested = true;

    void Awake() {

      // Cache renderers
      renderers = GetComponentsInChildren<Renderer>();

      // Instantiate outline materials
      //outlineMaskMaterial = Instantiate(Resources.Load<Material>(@"Materials/OutlineMask"));
      //outlineMaskMaterial.name = "OutlineMask (Instance)";
      EnsureRuntimeResources();

      // Retrieve or generate smooth normals
      LoadSmoothNormals();

      // Apply material properties immediately
      needsUpdate = true;
    }

    void OnEnable() {
      if (outlineRequested) {
        AttachMaterials();
      }
    }

    void OnValidate() {

      // Update material properties
      needsUpdate = true;

      // Clear cache when baking is disabled or corrupted
      if (!precomputeOutline && bakeKeys.Count != 0 || bakeKeys.Count != bakeValues.Count) {
        bakeKeys.Clear();
        bakeValues.Clear();
      }

      // Generate smooth normals when baking is enabled
      if (precomputeOutline && bakeKeys.Count == 0) {
        Bake();
      }
    }

    void Update() {
      if (needsUpdate) {
        needsUpdate = false;

        UpdateMaterialProperties();
      }
    }

    void OnDisable() {
      DetachMaterials();
    }

    /// <summary>True while the outline fill material is attached to the renderers (i.e. the outline is being drawn).</summary>
    public bool OutlineActive {
      get { return originalSharedMaterials != null; }
    }

    /// <summary>Shows or hides the outline by attaching/detaching the fill material, so a hidden outline costs no draw calls.</summary>
    /// <summary>Shows or hides the outline by attaching/detaching the fill material, so a hidden outline costs no draw calls.</summary>
    public void SetOutlineActive(bool active) {
      outlineRequested = active;
      if (active) {
        AttachMaterials();
      } else {
        DetachMaterials();
      }
    }

    void AttachMaterials() {
      // Never mutate renderer.materials in edit mode — it serializes into the scene
      // and leaves a missing slot (pink mat) after instance is GC'd on reload.
      if (!Application.isPlaying) return;
      if (!isActiveAndEnabled) return;
      if (originalSharedMaterials != null) return;

      EnsureRuntimeResources();
      if (renderers == null || outlineFillMaterial == null) return;

      attachedWithHiddenPass = WantsHiddenPass();
      int extra = attachedWithHiddenPass ? 2 : 1;
      originalSharedMaterials = new Material[renderers.Length][];

      for (int i = 0; i < renderers.Length; i++) {
        var renderer = renderers[i];
        if (renderer == null) continue;

        // Scrub stale outline-fill refs and null slots saved into the scene
        var current = renderer.sharedMaterials;
        var cleaned = new List<Material>(current.Length);
        for (int m = 0; m < current.Length; m++) {
          var mat = current[m];
          if (mat == null) continue;
          if (mat.shader != null && mat.name.StartsWith("OutlineFill")) continue;
          cleaned.Add(mat);
        }

        var original = cleaned.ToArray();
        originalSharedMaterials[i] = original;

        var materials = new Material[original.Length + extra];
        Array.Copy(original, materials, original.Length);
        materials[original.Length] = outlineFillMaterial;
        if (attachedWithHiddenPass) materials[original.Length + 1] = outlineHiddenMaterial;

        renderer.materials = materials;
      }

      needsUpdate = true;
    }

    void DetachMaterials() {
      if (!Application.isPlaying) return;
      if (renderers == null || originalSharedMaterials == null) return;

      for (int i = 0; i < renderers.Length; i++) {
        var renderer = renderers[i];
        if (renderer == null) continue;
        var original = originalSharedMaterials[i];
        if (original == null) continue;

        renderer.sharedMaterials = original;
      }
      originalSharedMaterials = null;
      attachedWithHiddenPass = false;
    }

    // The occluded pass only exists in OutlineVisibleAndHidden, and only with a hidden material —
    // the stock OutlineFill graph bakes its depth test and fresnel alpha, so it can't do it.
    bool WantsHiddenPass() {
      if (outlineMode != Mode.OutlineVisibleAndHidden) return false;
      EnsureRuntimeResources();
      if (outlineHiddenMaterial != null) return true;

      if (!warnedNoHiddenMaterial) {
        warnedNoHiddenMaterial = true;
        Debug.LogWarning($"{name}: OutlineVisibleAndHidden needs hiddenFillMaterial. Drawing the visible outline only.", this);
      }
      return false;
    }


    // Re-instantiates the fill material if it was destroyed by a domain reload / scene unload.
    // Outline is [ExecuteAlways], so Awake doesn't re-run after reload but Update still ticks.
    void EnsureRuntimeResources() {
      if (renderers == null) {
        renderers = GetComponentsInChildren<Renderer>();
      }
      if (outlineFillMaterial == null) {
        var source = Resources.Load<Material>(@"Materials/OutlineFill");
        if (source == null) return;
        outlineFillMaterial = Instantiate(source);
        outlineFillMaterial.name = "OutlineFill (Instance)";
        needsUpdate = true;
      }
      if (outlineHiddenMaterial == null && hiddenFillMaterial != null) {
        // Name starts with "OutlineFill" so AttachMaterials scrubs stale copies of it too.
        outlineHiddenMaterial = Instantiate(hiddenFillMaterial);
        outlineHiddenMaterial.name = "OutlineFill Hidden (Instance)";
        needsUpdate = true;
      }
    }

    void OnDestroy() {

      // Destroy material instances
      //Destroy(outlineMaskMaterial);
      Destroy(outlineFillMaterial);
      Destroy(outlineHiddenMaterial);
    }

    void Bake() {

      // Generate smooth normals for each mesh
      var bakedMeshes = new HashSet<Mesh>();

      foreach (var meshFilter in GetComponentsInChildren<MeshFilter>()) {

        // Skip duplicates
        if (!bakedMeshes.Add(meshFilter.sharedMesh)) {
          continue;
        }

        // Serialize smooth normals
        var smoothNormals = SmoothNormals(meshFilter.sharedMesh);

        bakeKeys.Add(meshFilter.sharedMesh);
        bakeValues.Add(new ListVector3() { data = smoothNormals });
      }
    }

    void LoadSmoothNormals() {

      // Retrieve or generate smooth normals
      foreach (var meshFilter in GetComponentsInChildren<MeshFilter>()) {

        // Skip if smooth normals have already been adopted
        if (!registeredMeshes.Add(meshFilter.sharedMesh)) {
          continue;
        }

        // Retrieve or generate smooth normals
        var index = bakeKeys.IndexOf(meshFilter.sharedMesh);
        var smoothNormals = (index >= 0) ? bakeValues[index].data : SmoothNormals(meshFilter.sharedMesh);

        // Store smooth normals in UV3
        meshFilter.sharedMesh.SetUVs(3, smoothNormals);

        // Combine submeshes
        var renderer = meshFilter.GetComponent<Renderer>();

        if (renderer != null) {
          CombineSubmeshes(meshFilter.sharedMesh, renderer.sharedMaterials);
        }
      }

      // Clear UV3 on skinned mesh renderers
      foreach (var skinnedMeshRenderer in GetComponentsInChildren<SkinnedMeshRenderer>()) {

        // Skip if UV3 has already been reset
        if (!registeredMeshes.Add(skinnedMeshRenderer.sharedMesh)) {
          continue;
        }

        // Clear UV3
        skinnedMeshRenderer.sharedMesh.uv4 = new Vector2[skinnedMeshRenderer.sharedMesh.vertexCount];

        // Combine submeshes
        CombineSubmeshes(skinnedMeshRenderer.sharedMesh, skinnedMeshRenderer.sharedMaterials);
      }
    }

    List<Vector3> SmoothNormals(Mesh mesh) {

      // Group vertices by location
      var groups = mesh.vertices.Select((vertex, index) => new KeyValuePair<Vector3, int>(vertex, index)).GroupBy(pair => pair.Key);

      // Copy normals to a new list
      var smoothNormals = new List<Vector3>(mesh.normals);

      // Average normals for grouped vertices
      foreach (var group in groups) {

        // Skip single vertices
        if (group.Count() == 1) {
          continue;
        }

        // Calculate the average normal
        var smoothNormal = Vector3.zero;

        foreach (var pair in group) {
          smoothNormal += smoothNormals[pair.Value];
        }

        smoothNormal.Normalize();

        // Assign smooth normal to each vertex
        foreach (var pair in group) {
          smoothNormals[pair.Value] = smoothNormal;
        }
      }

      return smoothNormals;
    }

    void CombineSubmeshes(Mesh mesh, Material[] materials) {

      // Skip meshes with a single submesh
      if (mesh.subMeshCount == 1) {
        return;
      }

      // Skip if submesh count exceeds material count
      if (mesh.subMeshCount > materials.Length) {
        return;
      }

      // Append combined submesh
      mesh.subMeshCount++;
      mesh.SetTriangles(mesh.triangles, mesh.subMeshCount - 1);
    }

    void UpdateMaterialProperties() {

      EnsureRuntimeResources();
      if (outlineFillMaterial == null) return;

      // Apply properties according to mode
      outlineFillMaterial.SetColor("_OutlineColor", outlineColor);

      switch (outlineMode) {
        case Mode.OutlineAll:
          //outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
          outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
          outlineFillMaterial.SetFloat("_OutlineWidth", outlineSize);
          break;

        case Mode.OutlineVisible:
          //outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
          outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
          outlineFillMaterial.SetFloat("_OutlineWidth", outlineSize);
          break;

        case Mode.OutlineHidden:
          //outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
          outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Greater);
          outlineFillMaterial.SetFloat("_OutlineWidth", outlineSize);
          break;

        case Mode.OutlineAndSilhouette:
          //outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
          outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
          outlineFillMaterial.SetFloat("_OutlineWidth", outlineSize);
          break;

        case Mode.SilhouetteOnly:
          //outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
          outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Greater);
          outlineFillMaterial.SetFloat("_OutlineWidth", 0f);
          break;

        case Mode.OutlineVisibleAndHidden:
          outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
          outlineFillMaterial.SetFloat("_OutlineWidth", outlineSize);
          if (outlineHiddenMaterial != null) {
            var hiddenColor = outlineColor;
            hiddenColor.a *= hiddenOutlineAlpha;
            outlineHiddenMaterial.SetColor("_OutlineColor", hiddenColor);
            if (outlineHiddenMaterial.HasProperty("_ZTest"))
              outlineHiddenMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Greater);
            outlineHiddenMaterial.SetFloat("_OutlineWidth", outlineSize);
          }
          break;
      }
    }
  }
}
