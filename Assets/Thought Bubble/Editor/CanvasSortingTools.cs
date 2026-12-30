using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor tooling for a Canvas setting that Meta's Canvas Inspector hides.
/// Menu: Thought Bubble/Canvas/.
///
/// Why this exists: the Meta XR Core SDK replaces Unity's Canvas Inspector with its own
/// (OVRCanvasEditor). That one draws Unity's plain field-by-field view, which skips the
/// fields Unity marks as hidden, so Sorting Layer, Order in Layer (saved as
/// m_SortingOrder) and Target Display can't be edited in the Inspector.
///
/// Set Sorting Order To 1 On Selection: makes each selected Canvas draw after the poke
/// buttons' coloured backgrounds. Those backgrounds are transparent meshes at Sorting
/// Order 0 that don't write depth, so while the Canvas is also at 0 Unity orders the two by
/// distance from the camera. As the head moves that order flips, and a background drawn
/// last covers its own label. Ctrl+Z undoes it.
/// </summary>
public static class CanvasSortingTools
{
    private const string SetSortingOrderMenu = "Thought Bubble/Canvas/Set Sorting Order To 1 On Selection";
    private const int SortingOrder = 1;

    [MenuItem(SetSortingOrderMenu)]
    private static void SetSortingOrderOnSelection()
    {
        foreach (GameObject go in Selection.gameObjects)
        {
            Canvas canvas = go.GetComponent<Canvas>();
            if (canvas == null)
                continue;

            // Through SerializedObject rather than canvas.sortingOrder: this records Undo,
            // marks the scene or prefab as changed, and saves a prefab-instance override
            // correctly, exactly as typing the value into the Inspector would.
            var serialized = new SerializedObject(canvas);
            SerializedProperty order = serialized.FindProperty("m_SortingOrder");
            int before = order.intValue;
            order.intValue = SortingOrder;
            serialized.ApplyModifiedProperties();

            Debug.Log($"[CanvasSortingTools] '{go.name}': Sorting Order {before} -> {SortingOrder}.", go);

            // A Canvas inside another Canvas only uses its own Sorting Order when Override
            // Sorting is ticked; otherwise the value is stored but has no effect. This is
            // the same root-or-nested test Unity's own Canvas Inspector uses.
            Transform parent = go.transform.parent;
            bool nested = parent != null && parent.GetComponentInParent<Canvas>(true) != null;
            if (nested && !canvas.overrideSorting)
                Debug.LogWarning($"[CanvasSortingTools] '{go.name}' is inside another Canvas and " +
                                 "Override Sorting is off, so Unity ignores its Sorting Order. " +
                                 "Tick Override Sorting for it to take effect.", go);

            // Changes for every copy belong on the prefab, not on one copy in the scene.
            if (PrefabUtility.IsPartOfPrefabInstance(canvas))
                Debug.LogWarning($"[CanvasSortingTools] '{go.name}' is a copy of a prefab, so this " +
                                 "only changed this copy. To change every copy, open the prefab " +
                                 "in Prefab Mode and run this there instead.", go);
        }
    }

    // Greys the menu item out unless something with a Canvas is selected.
    [MenuItem(SetSortingOrderMenu, true)]
    private static bool ValidateSetSortingOrderOnSelection()
    {
        foreach (GameObject go in Selection.gameObjects)
        {
            if (go.GetComponent<Canvas>() != null)
                return true;
        }
        return false;
    }
}
