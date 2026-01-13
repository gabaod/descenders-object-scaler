using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

public class IndividualObjectScaler : EditorWindow
{
    private GameObject[] targetObjects = new GameObject[6];
    private float scaleValue = 1.0f;
    private float previewScale = 1.0f;
    private bool livePreview = false;
    private Dictionary<GameObject, Vector3> originalScales = new Dictionary<GameObject, Vector3>();
    private Dictionary<GameObject, List<Transform>> objectChildren = new Dictionary<GameObject, List<Transform>>();
    private Dictionary<GameObject, Vector3> originalPositions = new Dictionary<GameObject, Vector3>();
    private Dictionary<GameObject, float> originalBottomY = new Dictionary<GameObject, float>();
    private Dictionary<GameObject, Vector3> savedScales = new Dictionary<GameObject, Vector3>();
    private Dictionary<GameObject, Vector3> savedPositions = new Dictionary<GameObject, Vector3>();
    private Dictionary<GameObject, float> savedBottomY = new Dictionary<GameObject, float>();
    private bool hasSavedState = false;
    private bool isPreviewing = false;

    // Tree scaling variables
    private Terrain activeTerrain;
    private bool[] selectedTreePrototypes;
    private Dictionary<int, float[]> originalTreeInstanceScales = new Dictionary<int, float[]>();
    private Dictionary<int, float[]> savedTreeInstanceScales = new Dictionary<int, float[]>();
    private bool showTreeSection = false;

    [MenuItem("Tools/Individual Object Scaler")]
    static void Init()
    {
        IndividualObjectScaler window = (IndividualObjectScaler)EditorWindow.GetWindow(typeof(IndividualObjectScaler));
        window.titleContent = new GUIContent("Object Scaler");
        window.Show();
    }

    void OnGUI()
    {
        GUILayout.Label("Individual Object Scaler", EditorStyles.boldLabel);
        GUILayout.Space(10);

        EditorGUILayout.HelpBox("Select up to 6 objects to scale individually from their own centers.", MessageType.Info);
        GUILayout.Space(10);

        // Object selection slots
        for (int i = 0; i < 6; i++)
        {
            GameObject previousObj = targetObjects[i];
            targetObjects[i] = (GameObject)EditorGUILayout.ObjectField("Object " + (i + 1), targetObjects[i], typeof(GameObject), true);

            // Store original scale and position when object is first assigned
            if (targetObjects[i] != null && previousObj != targetObjects[i])
            {
                // Store all children
                if (!objectChildren.ContainsKey(targetObjects[i]))
                {
                    List<Transform> children = new List<Transform>();
                    foreach (Transform child in targetObjects[i].transform)
                    {
                        children.Add(child);
                    }
                    objectChildren[targetObjects[i]] = children;
                }

                // Store original scale and position for each child
                if (!originalScales.ContainsKey(targetObjects[i]))
                {
                    originalScales[targetObjects[i]] = targetObjects[i].transform.localScale;
                    originalPositions[targetObjects[i]] = targetObjects[i].transform.position;

                    // Store the bottom Y position of the object
                    Renderer r = targetObjects[i].GetComponent<Renderer>();
                    if (r != null)
                    {
                        originalBottomY[targetObjects[i]] = r.bounds.min.y;
                    }

                    // Store original state for all children
                    if (objectChildren.ContainsKey(targetObjects[i]))
                    {
                        foreach (Transform child in objectChildren[targetObjects[i]])
                        {
                            originalScales[child.gameObject] = child.localScale;
                            originalPositions[child.gameObject] = child.position;
                            Renderer childRenderer = child.GetComponent<Renderer>();
                            if (childRenderer != null)
                            {
                                originalBottomY[child.gameObject] = childRenderer.bounds.min.y;
                            }
                        }
                    }
                }
            }
        }

        GUILayout.Space(15);

        // Live preview checkbox
        bool previousPreview = livePreview;
        livePreview = EditorGUILayout.Toggle("Live Preview", livePreview);

        // If preview was just turned on, sync previewScale with scaleValue
        if (!previousPreview && livePreview)
        {
            previewScale = scaleValue;
            // Apply preview immediately
            ApplyPreview();
            isPreviewing = true;
        }

        // If preview was turned off, restore original state and sync scaleValue
        if (previousPreview && !livePreview && isPreviewing)
        {
            scaleValue = previewScale; // Keep the slider value
            RestoreOriginalState();
            isPreviewing = false;
        }

        GUILayout.Space(10);

        // Scale slider
        EditorGUILayout.LabelField("Scale Factor", EditorStyles.boldLabel);
        float previousScale = livePreview ? previewScale : scaleValue;
        float newScale = EditorGUILayout.Slider(livePreview ? previewScale : scaleValue, 0.1f, 5.0f);

        if (livePreview)
        {
            previewScale = newScale;
            // Apply preview if scale changed
            if (previousScale != previewScale)
            {
                ApplyPreview();
                isPreviewing = true;
            }
        }
        else
        {
            scaleValue = newScale;
        }

        GUILayout.Space(10);

        EditorGUILayout.BeginHorizontal();

        // Save State button
        if (GUILayout.Button("Save Current State", GUILayout.Height(30)))
        {
            SaveCurrentState();
        }

        // Restore State button (only enabled if there's a saved state)
        GUI.enabled = hasSavedState;
        if (GUILayout.Button("Restore Saved State", GUILayout.Height(30)))
        {
            RestoreSavedState();
        }
        GUI.enabled = true;

        EditorGUILayout.EndHorizontal();

        GUILayout.Space(10);

        EditorGUILayout.BeginHorizontal();

        // Apply button
        if (GUILayout.Button("Apply Scale", GUILayout.Height(30)))
        {
            if (livePreview && isPreviewing)
            {
                // Commit the preview
                scaleValue = previewScale;
                UpdateOriginalState();
                isPreviewing = false;
            }
            else
            {
                ApplyScalePermanent();
            }
        }

        // Reset button
        if (GUILayout.Button("Reset to Original", GUILayout.Height(30)))
        {
            ResetScale();
        }

        EditorGUILayout.EndHorizontal();

        GUILayout.Space(10);

        if (GUILayout.Button("Clear All Objects"))
        {
            ClearObjects();
        }

        GUILayout.Space(20);

        // Tree Scaling Section
        showTreeSection = EditorGUILayout.Foldout(showTreeSection, "Painted Tree Scaling", true);

        if (showTreeSection)
        {
            EditorGUILayout.HelpBox("Select a terrain and choose which painted tree prototypes to scale.", MessageType.Info);

            Terrain previousTerrain = activeTerrain;
            activeTerrain = (Terrain)EditorGUILayout.ObjectField("Terrain", activeTerrain, typeof(Terrain), true);

            // Initialize tree prototype selection when terrain is assigned
            if (activeTerrain != null && previousTerrain != activeTerrain)
            {
                InitializeTreePrototypes();
            }

            if (activeTerrain != null && activeTerrain.terrainData != null)
            {
                TreePrototype[] prototypes = activeTerrain.terrainData.treePrototypes;

                if (prototypes.Length > 0)
                {
                    GUILayout.Space(5);
                    EditorGUILayout.LabelField("Select Tree Prototypes:", EditorStyles.boldLabel);

                    for (int i = 0; i < prototypes.Length; i++)
                    {
                        string treeName = prototypes[i].prefab != null ? prototypes[i].prefab.name : "Tree " + i;
                        selectedTreePrototypes[i] = EditorGUILayout.Toggle(treeName, selectedTreePrototypes[i]);
                    }
                }
                else
                {
                    EditorGUILayout.HelpBox("No tree prototypes found on this terrain.", MessageType.Warning);
                }
            }
        }
    }

    void ApplyPreview()
    {
        // Scale regular GameObjects
        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Scale all children instead of parent
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null || !originalScales.ContainsKey(child.gameObject)) continue;
                    if (!originalBottomY.ContainsKey(child.gameObject)) continue;

                    Renderer renderer = child.GetComponent<Renderer>();
                    if (renderer == null) continue;

                    // Apply the scale
                    child.localScale = originalScales[child.gameObject] * previewScale;

                    // Calculate how much the bottom has shifted
                    float currentBottom = renderer.bounds.min.y;
                    float targetBottom = originalBottomY[child.gameObject];
                    float yAdjustment = targetBottom - currentBottom;

                    // Adjust position to keep bottom at original height
                    Vector3 newPos = child.position;
                    newPos.y += yAdjustment;
                    child.position = newPos;
                }
            }
        }

        // Scale painted trees
        ApplyTreeScale(previewScale);

        SceneView.RepaintAll();
    }

    void ApplyScalePermanent()
    {
        // Scale regular GameObjects
        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Scale all children instead of parent
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null || !originalScales.ContainsKey(child.gameObject)) continue;
                    if (!originalBottomY.ContainsKey(child.gameObject)) continue;

                    Renderer renderer = child.GetComponent<Renderer>();
                    if (renderer == null) continue;

                    Undo.RecordObject(child.transform, "Scale Object");

                    // Apply scale from original scale
                    child.localScale = originalScales[child.gameObject] * scaleValue;

                    // Calculate how much the bottom has shifted
                    float currentBottom = renderer.bounds.min.y;
                    float targetBottom = originalBottomY[child.gameObject];
                    float yAdjustment = targetBottom - currentBottom;

                    // Adjust position to keep bottom at original height
                    Vector3 newPos = child.position;
                    newPos.y += yAdjustment;
                    child.position = newPos;

                    EditorUtility.SetDirty(child.gameObject);
                }
            }
        }

        // Scale painted trees
        ApplyTreeScale(scaleValue);

        // Update stored originals to new state
        UpdateOriginalState();
        UpdateTreeOriginals();
        scaleValue = 1.0f;
        previewScale = 1.0f;
    }

    void RestoreOriginalState()
    {
        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Restore all children
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null) continue;
                    if (!originalScales.ContainsKey(child.gameObject)) continue;
                    if (!originalPositions.ContainsKey(child.gameObject)) continue;

                    child.localScale = originalScales[child.gameObject];
                    child.position = originalPositions[child.gameObject];
                }
            }
        }

        // Restore tree scales
        RestoreTreeScales();

        previewScale = 1.0f;
        SceneView.RepaintAll();
    }

    void UpdateOriginalState()
    {
        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Update original state for all children
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null) continue;

                    originalScales[child.gameObject] = child.localScale;
                    originalPositions[child.gameObject] = child.position;

                    Renderer r = child.GetComponent<Renderer>();
                    if (r != null)
                    {
                        originalBottomY[child.gameObject] = r.bounds.min.y;
                    }
                }
            }
        }
    }

    void ResetScale()
    {
        scaleValue = 1.0f;
        previewScale = 1.0f;
        isPreviewing = false;

        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Reset all children
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null) continue;
                    if (!originalScales.ContainsKey(child.gameObject)) continue;
                    if (!originalPositions.ContainsKey(child.gameObject)) continue;

                    Undo.RecordObject(child.transform, "Reset Scale");
                    child.localScale = originalScales[child.gameObject];
                    child.position = originalPositions[child.gameObject];
                    EditorUtility.SetDirty(child.gameObject);
                }
            }
        }

        // Reset tree scales
        RestoreTreeScales();

        SceneView.RepaintAll();
    }

    void ClearObjects()
    {
        RestoreOriginalState();

        for (int i = 0; i < 6; i++)
        {
            targetObjects[i] = null;
        }
        originalScales.Clear();
        originalPositions.Clear();
        originalBottomY.Clear();
        objectChildren.Clear();
        savedScales.Clear();
        savedPositions.Clear();
        savedBottomY.Clear();
        hasSavedState = false;
        scaleValue = 1.0f;
        previewScale = 1.0f;
        isPreviewing = false;
    }

    void SaveCurrentState()
    {
        savedScales.Clear();
        savedPositions.Clear();
        savedBottomY.Clear();

        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Save all children states
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null) continue;

                    savedScales[child.gameObject] = child.localScale;
                    savedPositions[child.gameObject] = child.position;

                    Renderer r = child.GetComponent<Renderer>();
                    if (r != null)
                    {
                        savedBottomY[child.gameObject] = r.bounds.min.y;
                    }
                }
            }
        }

        // Save tree scales
        SaveTreeScales();

        hasSavedState = true;
        Debug.Log("Current state saved!");
    }

    void RestoreSavedState()
    {
        if (!hasSavedState)
        {
            Debug.LogWarning("No saved state to restore!");
            return;
        }

        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Restore all children
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null) continue;
                    if (!savedScales.ContainsKey(child.gameObject)) continue;
                    if (!savedPositions.ContainsKey(child.gameObject)) continue;

                    Undo.RecordObject(child.transform, "Restore Saved State");
                    child.localScale = savedScales[child.gameObject];
                    child.position = savedPositions[child.gameObject];
                    EditorUtility.SetDirty(child.gameObject);
                }
            }
        }

        // Restore saved tree scales
        RestoreSavedTreeScales();

        // Update originals to the restored state
        originalScales.Clear();
        originalPositions.Clear();
        originalBottomY.Clear();

        foreach (GameObject obj in targetObjects)
        {
            if (obj != null && objectChildren.ContainsKey(obj))
            {
                // Update originals for all children
                foreach (Transform child in objectChildren[obj])
                {
                    if (child == null) continue;
                    if (!savedScales.ContainsKey(child.gameObject)) continue;

                    originalScales[child.gameObject] = savedScales[child.gameObject];
                    originalPositions[child.gameObject] = savedPositions[child.gameObject];
                    originalBottomY[child.gameObject] = savedBottomY[child.gameObject];
                }
            }
        }

        // Update tree originals
        originalTreeInstanceScales.Clear();
        if (activeTerrain != null && activeTerrain.terrainData != null)
        {
            TreeInstance[] trees = activeTerrain.terrainData.treeInstances;
            float[] widthScales = new float[trees.Length];
            float[] heightScales = new float[trees.Length];

            for (int i = 0; i < trees.Length; i++)
            {
                widthScales[i] = trees[i].widthScale;
                heightScales[i] = trees[i].heightScale;
            }

            originalTreeInstanceScales[0] = widthScales;
            originalTreeInstanceScales[1] = heightScales;
        }

        scaleValue = 1.0f;
        previewScale = 1.0f;
        isPreviewing = false;

        SceneView.RepaintAll();
        Debug.Log("Saved state restored!");
    }

    void InitializeTreePrototypes()
    {
        if (activeTerrain == null || activeTerrain.terrainData == null) return;

        TreePrototype[] prototypes = activeTerrain.terrainData.treePrototypes;
        selectedTreePrototypes = new bool[prototypes.Length];

        originalTreeInstanceScales.Clear();

        // Store the actual current scale of each individual tree instance
        TreeInstance[] trees = activeTerrain.terrainData.treeInstances;

        float[] widthScales = new float[trees.Length];
        float[] heightScales = new float[trees.Length];

        for (int i = 0; i < trees.Length; i++)
        {
            widthScales[i] = trees[i].widthScale;
            heightScales[i] = trees[i].heightScale;
        }

        originalTreeInstanceScales[0] = widthScales;
        originalTreeInstanceScales[1] = heightScales;
    }

    void ApplyTreeScale(float scale)
    {
        if (activeTerrain == null || activeTerrain.terrainData == null) return;
        if (selectedTreePrototypes == null) return;
        if (!originalTreeInstanceScales.ContainsKey(0) || !originalTreeInstanceScales.ContainsKey(1)) return;

        Undo.RecordObject(activeTerrain.terrainData, "Scale Trees");

        TreeInstance[] trees = activeTerrain.terrainData.treeInstances;
        float[] originalWidthScales = originalTreeInstanceScales[0];
        float[] originalHeightScales = originalTreeInstanceScales[1];

        int scaledCount = 0;

        // Apply scaling only to selected tree prototype types
        for (int i = 0; i < trees.Length; i++)
        {
            int prototypeIndex = trees[i].prototypeIndex;

            if (prototypeIndex < selectedTreePrototypes.Length && selectedTreePrototypes[prototypeIndex])
            {
                if (i < originalWidthScales.Length && i < originalHeightScales.Length)
                {
                    trees[i].widthScale = originalWidthScales[i] * scale;
                    trees[i].heightScale = originalHeightScales[i] * scale;
                    scaledCount++;
                }
            }
        }

        Debug.Log("Scaled " + scaledCount + " trees out of " + trees.Length + " total trees");

        activeTerrain.terrainData.treeInstances = trees;
        activeTerrain.terrainData.RefreshPrototypes();
        EditorUtility.SetDirty(activeTerrain.terrainData);
    }

    void UpdateTreeOriginals()
    {
        if (activeTerrain == null || activeTerrain.terrainData == null) return;

        TreeInstance[] trees = activeTerrain.terrainData.treeInstances;
        originalTreeInstanceScales.Clear();

        float[] widthScales = new float[trees.Length];
        float[] heightScales = new float[trees.Length];

        for (int i = 0; i < trees.Length; i++)
        {
            widthScales[i] = trees[i].widthScale;
            heightScales[i] = trees[i].heightScale;
        }

        originalTreeInstanceScales[0] = widthScales;
        originalTreeInstanceScales[1] = heightScales;
    }

    void RestoreTreeScales()
    {
        if (activeTerrain == null || activeTerrain.terrainData == null) return;
        if (selectedTreePrototypes == null) return;
        if (!originalTreeInstanceScales.ContainsKey(0) || !originalTreeInstanceScales.ContainsKey(1)) return;

        TreeInstance[] trees = activeTerrain.terrainData.treeInstances;
        float[] originalWidthScales = originalTreeInstanceScales[0];
        float[] originalHeightScales = originalTreeInstanceScales[1];

        for (int i = 0; i < trees.Length; i++)
        {
            int prototypeIndex = trees[i].prototypeIndex;

            if (prototypeIndex < selectedTreePrototypes.Length && selectedTreePrototypes[prototypeIndex])
            {
                if (i < originalWidthScales.Length && i < originalHeightScales.Length)
                {
                    trees[i].widthScale = originalWidthScales[i];
                    trees[i].heightScale = originalHeightScales[i];
                }
            }
        }

        activeTerrain.terrainData.treeInstances = trees;
        activeTerrain.terrainData.RefreshPrototypes();
    }

    void SaveTreeScales()
    {
        savedTreeInstanceScales.Clear();

        if (activeTerrain == null || activeTerrain.terrainData == null) return;

        TreeInstance[] trees = activeTerrain.terrainData.treeInstances;

        float[] widthScales = new float[trees.Length];
        float[] heightScales = new float[trees.Length];

        for (int i = 0; i < trees.Length; i++)
        {
            widthScales[i] = trees[i].widthScale;
            heightScales[i] = trees[i].heightScale;
        }

        savedTreeInstanceScales[0] = widthScales;
        savedTreeInstanceScales[1] = heightScales;
    }

    void RestoreSavedTreeScales()
    {
        if (activeTerrain == null || activeTerrain.terrainData == null) return;
        if (savedTreeInstanceScales.Count == 0) return;
        if (!savedTreeInstanceScales.ContainsKey(0) || !savedTreeInstanceScales.ContainsKey(1)) return;

        TreeInstance[] trees = activeTerrain.terrainData.treeInstances;
        float[] savedWidthScales = savedTreeInstanceScales[0];
        float[] savedHeightScales = savedTreeInstanceScales[1];

        for (int i = 0; i < trees.Length; i++)
        {
            if (i < savedWidthScales.Length && i < savedHeightScales.Length)
            {
                trees[i].widthScale = savedWidthScales[i];
                trees[i].heightScale = savedHeightScales[i];
            }
        }

        activeTerrain.terrainData.treeInstances = trees;
        activeTerrain.terrainData.RefreshPrototypes();
    }
}
