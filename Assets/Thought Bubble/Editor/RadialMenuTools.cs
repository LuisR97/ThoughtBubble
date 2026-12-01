using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor tooling for radial (wheel-shaped) poke menus. Menu: Thought Bubble/Radial Menu/.
///
/// 1. Create Poke Wedge Button Prefab: makes "Poke Wedge Button Prefab", a Prefab
///    Variant of Poke Button Prefab. It is a variant rather than a copy so the colours,
///    poke thresholds, PokeInteractableToggle and event wrapper keep following the base
///    prefab. The variant swaps only the two parts that assume a rectangle:
///      - the hit area:  ClippedPlaneSurface + BoundsClipper  ->  WedgeSurface
///      - the drawing:   the built-in Quad mesh               ->  a mesh PokeWedge generates
///    It also squares the corners and makes the label shrink to fit on one line.
///
/// 2. Build Emotion Wheel Under Selection: builds the Junto Institute Emotion & Feeling
///    Wheel (6 cores, 34 feelings, 68 words) as three RadialRings of wedge buttons under
///    the selected object, which must be inside a Canvas because the labels are
///    TextMeshProUGUI. Undo removes the whole wheel in one step.
///
/// 3. Colour Bubble Emotion Wheel Prefab: gives every wedge in Bubble Emotion Wheel Prefab
///    its colour from the printed wheel. Not undoable with Ctrl+Z (it edits the prefab
///    file directly); restore the file from git to go back.
/// </summary>
public static class RadialMenuTools
{
    private const string BasePrefabPath = "Assets/Thought Bubble/Prefabs/Poke Button Prefab.prefab";
    private const string WedgePrefabPath = "Assets/Thought Bubble/Prefabs/Poke Wedge Button Prefab.prefab";
    private const string WheelPrefabPath = "Assets/Thought Bubble/Prefabs/Bubble Emotion Wheel Prefab.prefab";

    private const string SurfacePath = "Model/Surface";
    private const string ButtonVisualPath = "Visuals/ButtonVisual";

    // The wheel starts at the left edge of Anger, measured off the printed wheel
    // (about 29 degrees anticlockwise of 12 o'clock). All three rings share it, so their
    // boundaries line up.
    private const float WheelStartAngle = 331f;

    // Ring proportions measured off the printed wheel (centre hole 0.105, cores 0.35,
    // feelings 0.665, words 1.0 of the full radius), scaled to a 6-unit radius.
    // Under the menu Canvases that is 30 cm, so the wheel is 60 cm across.
    private const float CoreInner = 0.6f, CoreOuter = 2.1f;
    private const float FeelingOuter = 4.0f;
    private const float WordOuter = 6.0f;

    // The Junto Institute "Emotion & Feeling Wheel", clockwise from the left edge of Anger.
    // Every feeling has exactly two outer-ring words. That is what makes some cores wider
    // than others on the printed wheel: Joy has 8 feelings, Sadness 6, the rest 5.
    // "Satisfied" and "Dismayed" each appear twice on the printed wheel, so they do here too.
    private static readonly (string Core, (string Feeling, string[] Words)[] Feelings)[] JuntoWheel =
    {
        ("Anger", new[]
        {
            ("Rage", new[] { "Hate", "Hostile" }),
            ("Exasperated", new[] { "Agitated", "Frustrated" }),
            ("Irritable", new[] { "Annoyed", "Aggravated" }),
            ("Envy", new[] { "Resentful", "Jealous" }),
            ("Disgust", new[] { "Contempt", "Revolted" }),
        }),
        ("Sadness", new[]
        {
            ("Suffering", new[] { "Agony", "Hurt" }),
            ("Sadness", new[] { "Depressed", "Sorrow" }),
            ("Disappointed", new[] { "Dismayed", "Displeased" }),
            ("Shameful", new[] { "Regretful", "Guilty" }),
            ("Neglected", new[] { "Isolated", "Lonely" }),
            ("Despair", new[] { "Grief", "Powerless" }),
        }),
        ("Surprise", new[]
        {
            ("Stunned", new[] { "Shocked", "Dismayed" }),
            ("Confused", new[] { "Disillusioned", "Perplexed" }),
            ("Amazed", new[] { "Astonished", "Awe-struck" }),
            ("Overcome", new[] { "Speechless", "Astounded" }),
            ("Moved", new[] { "Stimulated", "Touched" }),
        }),
        ("Joy", new[]
        {
            ("Content", new[] { "Pleased", "Satisfied" }),
            ("Happy", new[] { "Amused", "Delighted" }),
            ("Cheerful", new[] { "Jovial", "Blissful" }),
            ("Proud", new[] { "Triumphant", "Illustrious" }),
            ("Optimistic", new[] { "Eager", "Hopeful" }),
            ("Enthusiastic", new[] { "Excited", "Zeal" }),
            ("Elation", new[] { "Euphoric", "Jubilation" }),
            ("Enthralled", new[] { "Enchanted", "Rapture" }),
        }),
        ("Love", new[]
        {
            ("Affectionate", new[] { "Romantic", "Fondness" }),
            ("Longing", new[] { "Sentimental", "Attracted" }),
            ("Desire", new[] { "Passion", "Infatuation" }),
            ("Tenderness", new[] { "Caring", "Compassionate" }),
            ("Peaceful", new[] { "Relieved", "Satisfied" }),
        }),
        ("Fear", new[]
        {
            ("Scared", new[] { "Frightened", "Helpless" }),
            ("Terror", new[] { "Panic", "Hysterical" }),
            ("Insecure", new[] { "Inferior", "Inadequate" }),
            ("Nervous", new[] { "Worried", "Anxious" }),
            ("Horror", new[] { "Mortified", "Dread" }),
        }),
    };

    [MenuItem("Thought Bubble/Radial Menu/1 - Create Poke Wedge Button Prefab")]
    private static void CreateWedgePrefab()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(WedgePrefabPath) != null)
        {
            Debug.LogWarning($"[RadialMenuTools] '{WedgePrefabPath}' already exists, so it was not touched. " +
                             "Delete it first if you want it rebuilt from scratch.");
            return;
        }

        GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
        if (basePrefab == null)
        {
            Debug.LogError($"[RadialMenuTools] Base prefab not found at '{BasePrefabPath}'.");
            return;
        }

        // Check every part exists before creating anything, so a mismatch can't leave a
        // half-converted variant behind.
        if (!HasExpectedParts(basePrefab))
            return;

        // Step 1: an unmodified variant. Saving an instance of a prefab as a new prefab
        // makes a variant of it. The instance goes in a throwaway preview scene so the open
        // scene is not touched or marked unsaved.
        var previewScene = EditorSceneManager.NewPreviewScene();
        try
        {
            var temp = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, previewScene);
            PrefabUtility.SaveAsPrefabAsset(temp, WedgePrefabPath, out bool saved);
            if (!saved)
            {
                Debug.LogError($"[RadialMenuTools] Could not save '{WedgePrefabPath}'.");
                return;
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(previewScene);
        }

        // Step 2: edit the variant's contents in isolation. This is the scripted equivalent
        // of opening it in Prefab Mode, so removals are recorded as variant overrides.
        GameObject root = PrefabUtility.LoadPrefabContents(WedgePrefabPath);
        try
        {
            ConvertToWedge(root);
            PrefabUtility.SaveAsPrefabAsset(root, WedgePrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(WedgePrefabPath);
        Debug.Log($"[RadialMenuTools] Created '{WedgePrefabPath}' (a variant of Poke Button Prefab).");
    }

    private static bool HasExpectedParts(GameObject prefab)
    {
        Transform surface = prefab.transform.Find(SurfacePath);
        Transform visual = prefab.transform.Find(ButtonVisualPath);

        bool ok = prefab.GetComponent<PokeInteractable>() != null
                  && surface != null && surface.GetComponent<PlaneSurface>() != null
                  && visual != null && visual.GetComponent<MeshFilter>() != null
                  && visual.GetComponent<RoundedBoxProperties>() != null
                  && visual.GetComponentInChildren<TextMeshProUGUI>(true) != null;

        if (!ok)
            Debug.LogError("[RadialMenuTools] Poke Button Prefab no longer has the expected layout " +
                           $"(PokeInteractable on the root, PlaneSurface on '{SurfacePath}', MeshFilter + " +
                           $"RoundedBoxProperties + TextMeshProUGUI label on '{ButtonVisualPath}'). Nothing was created.");
        return ok;
    }

    private static void ConvertToWedge(GameObject root)
    {
        Transform surface = root.transform.Find(SurfacePath);
        Transform visual = root.transform.Find(ButtonVisualPath);
        var meshFilter = visual.GetComponent<MeshFilter>();
        var label = visual.GetComponentInChildren<TextMeshProUGUI>(true);

        // Shape + drawing.
        var wedge = root.AddComponent<PokeWedge>();
        var wedgeSo = new SerializedObject(wedge);
        wedgeSo.FindProperty("_meshFilter").objectReferenceValue = meshFilter;
        wedgeSo.FindProperty("_label").objectReferenceValue = label.rectTransform;
        wedgeSo.ApplyModifiedPropertiesWithoutUndo();

        // Hit area: point the PokeInteractable at the wedge instead of the rectangle.
        var wedgeSurface = surface.gameObject.AddComponent<WedgeSurface>();
        var surfaceSo = new SerializedObject(wedgeSurface);
        surfaceSo.FindProperty("_planeSurface").objectReferenceValue = surface.GetComponent<PlaneSurface>();
        surfaceSo.FindProperty("_wedge").objectReferenceValue = wedge;
        surfaceSo.ApplyModifiedPropertiesWithoutUndo();

        var pokeSo = new SerializedObject(root.GetComponent<PokeInteractable>());
        pokeSo.FindProperty("_surfacePatch").objectReferenceValue = wedgeSurface;
        pokeSo.ApplyModifiedPropertiesWithoutUndo();

        // The rectangle-only parts are now unreferenced. Remove them so nobody has to
        // wonder which surface is live.
        RemoveOrDisable(surface.GetComponent<ClippedPlaneSurface>());
        RemoveOrDisable(surface.GetComponent<BoundsClipper>());

        // PokeWedge generates the mesh when the button is enabled. Leave the slot empty in
        // the asset so instances don't each record a mesh override against the Quad.
        meshFilter.sharedMesh = null;

        // Square corners, like the printed wheel. The shader rounds corners in UV space,
        // which on a wedge would stretch them into long ovals.
        var roundedSo = new SerializedObject(visual.GetComponent<RoundedBoxProperties>());
        roundedSo.FindProperty("_radiusTopLeft").floatValue = 0f;
        roundedSo.FindProperty("_radiusTopRight").floatValue = 0f;
        roundedSo.FindProperty("_radiusBottomLeft").floatValue = 0f;
        roundedSo.FindProperty("_radiusBottomRight").floatValue = 0f;
        roundedSo.ApplyModifiedPropertiesWithoutUndo();

        // One line, shrinking to fit the wedge. Wrapping would stack a long word into lines
        // that can't fit across a thin wedge. Never bigger than the regular buttons' text.
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMax = label.fontSize;
        label.fontSizeMin = 4f;
        label.enableAutoSizing = true;
        label.text = "Wedge";
    }

    private static void RemoveOrDisable(MonoBehaviour component)
    {
        if (component == null)
            return;

        try
        {
            Object.DestroyImmediate(component);
        }
        catch (System.Exception e)
        {
            // Nothing references it any more, so a disabled leftover is harmless.
            component.enabled = false;
            Debug.LogWarning($"[RadialMenuTools] Could not remove {component.GetType().Name} from the variant " +
                             $"({e.Message}). Disabled it instead.");
        }
    }

    [MenuItem("Thought Bubble/Radial Menu/2 - Build Emotion Wheel Under Selection")]
    private static void BuildEmotionWheel()
    {
        Transform parent = Selection.activeTransform;
        if (parent == null)
        {
            Debug.LogError("[RadialMenuTools] Select the object to build the wheel under first. " +
                           "It must be inside a Canvas, because the wedge labels are TextMeshProUGUI.");
            return;
        }

        if (parent.GetComponentInParent<Canvas>(true) == null)
        {
            Debug.LogError($"[RadialMenuTools] '{parent.name}' is not inside a Canvas. The wedge labels are " +
                           "TextMeshProUGUI and would not render. Select an object inside a Canvas.", parent);
            return;
        }

        GameObject wedgePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WedgePrefabPath);
        if (wedgePrefab == null)
        {
            Debug.LogError("[RadialMenuTools] Poke Wedge Button Prefab not found. Run " +
                           "'1 - Create Poke Wedge Button Prefab' first.");
            return;
        }

        int wordCount = 0;
        foreach (var core in JuntoWheel)
            foreach (var feeling in core.Feelings)
                wordCount += feeling.Words.Length;
        float wordArc = 360f / wordCount;

        var wheel = new GameObject("Emotion Wheel");
        wheel.layer = parent.gameObject.layer;
        wheel.transform.SetParent(parent, false);

        RadialRing coreRing = CreateRing(wheel.transform, "Ring 1 - Core", CoreInner, CoreOuter);
        RadialRing feelingRing = CreateRing(wheel.transform, "Ring 2 - Feelings", CoreOuter, FeelingOuter);
        RadialRing wordRing = CreateRing(wheel.transform, "Ring 3 - Words", FeelingOuter, WordOuter);

        PokeWedge firstWedge = null;
        int wedgeCount = 0;

        foreach (var core in JuntoWheel)
        {
            int coreWords = 0;
            foreach (var feeling in core.Feelings)
                coreWords += feeling.Words.Length;

            PokeWedge coreWedge = CreateWedge(wedgePrefab, coreRing, core.Core, wordArc * coreWords);
            firstWedge ??= coreWedge;
            wedgeCount++;

            foreach (var feeling in core.Feelings)
            {
                CreateWedge(wedgePrefab, feelingRing, feeling.Feeling, wordArc * feeling.Words.Length);
                wedgeCount++;

                foreach (string word in feeling.Words)
                {
                    CreateWedge(wedgePrefab, wordRing, word, wordArc);
                    wedgeCount++;
                }
            }
        }

        // Registered last, so a single Undo removes the wheel and everything built under it.
        Undo.RegisterCreatedObjectUndo(wheel, "Build Emotion Wheel");
        Selection.activeGameObject = wheel;

        float diameter = 2f * WordOuter * firstWedge.transform.lossyScale.x;
        Debug.Log($"[RadialMenuTools] Built '{wheel.name}' under '{parent.name}': {wedgeCount} wedge buttons " +
                  $"in 3 rings, {diameter:0.00} m across. Scale the 'Emotion Wheel' object to resize it.", wheel);
    }

    private static RadialRing CreateRing(Transform wheel, string name, float innerRadius, float outerRadius)
    {
        var go = new GameObject(name);
        go.layer = wheel.gameObject.layer;
        go.transform.SetParent(wheel, false);

        var ring = go.AddComponent<RadialRing>();
        var so = new SerializedObject(ring);
        so.FindProperty("_innerRadius").floatValue = innerRadius;
        so.FindProperty("_outerRadius").floatValue = outerRadius;
        so.FindProperty("_startAngle").floatValue = WheelStartAngle;
        so.ApplyModifiedPropertiesWithoutUndo();
        return ring;
    }

    private static PokeWedge CreateWedge(GameObject prefab, RadialRing ring, string label, float arcDegrees)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ring.transform);
        go.name = $"[Wedge] {label}";
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        var wedge = go.GetComponent<PokeWedge>();
        var so = new SerializedObject(wedge);
        so.FindProperty("_arcDegrees").floatValue = arcDegrees;
        so.ApplyModifiedPropertiesWithoutUndo();

        TMP_Text text = go.GetComponentInChildren<TMP_Text>(true);
        text.text = label;
        PrefabUtility.RecordPrefabInstancePropertyModifications(text);
        return wedge;
    }

    // ---------------------------------------------------------------------------------
    // 3. Colouring
    // ---------------------------------------------------------------------------------

    // Each wedge's fill colour, read off the printed Junto wheel image (the flat colour in
    // the middle of the wedge, ignoring its text). Same clockwise order as JuntoWheel, one
    // table per ring. The label is there so the tool can check it is colouring the wedge it
    // thinks it is: "Satisfied" and "Dismayed" each appear twice in the words ring, with
    // different colours, so wedges are matched by position and the label only confirms it.
    // On the print every feeling shares its colour with its second word, and each core
    // with one of its words, which is why some values repeat.
    private static readonly (string Label, string Hex)[] CoreColours =
    {
        ("Anger", "#F48FB7"), ("Sadness", "#B3BCE3"), ("Surprise", "#B0E4E2"),
        ("Joy", "#B8E19B"), ("Love", "#F5EF8D"), ("Fear", "#FEB193"),
    };

    private static readonly (string Label, string Hex)[] FeelingColours =
    {
        // Anger
        ("Rage", "#F69BC4"), ("Exasperated", "#EF9EC7"), ("Irritable", "#E7A2CE"), ("Envy", "#D8A4CB"), ("Disgust", "#C8A3C5"),
        // Sadness
        ("Suffering", "#C2B8D9"), ("Sadness", "#C7C2E2"), ("Disappointed", "#C0C5E3"), ("Shameful", "#C5D6EA"),
        ("Neglected", "#CAE2EE"), ("Despair", "#C6E5E8"),
        // Surprise
        ("Stunned", "#C4EAED"), ("Confused", "#CEE8E5"), ("Amazed", "#CDEDE8"), ("Overcome", "#B9E6D2"), ("Moved", "#BBE5D1"),
        // Joy
        ("Content", "#BDE4B8"), ("Happy", "#BCE2AF"), ("Cheerful", "#CBE8B0"), ("Proud", "#D5E9AA"),
        ("Optimistic", "#E0EEB0"), ("Enthusiastic", "#E3F0B8"), ("Elation", "#F2F4C3"), ("Enthralled", "#F5F7C6"),
        // Love
        ("Affectionate", "#FCF7BF"), ("Longing", "#FFF6B1"), ("Desire", "#FDF5A0"), ("Tenderness", "#FEE0A0"), ("Peaceful", "#FDD0A7"),
        // Fear
        ("Scared", "#FFBBA4"), ("Terror", "#FEAEA5"), ("Insecure", "#FEA3A2"), ("Nervous", "#FEA2A7"), ("Horror", "#FCA1B3"),
    };

    private static readonly (string Label, string Hex)[] WordColours =
    {
        // Anger
        ("Hate", "#F48FB7"), ("Hostile", "#F69BC4"), ("Agitated", "#E990BE"), ("Frustrated", "#EF9EC7"),
        ("Annoyed", "#DE95C3"), ("Aggravated", "#E7A2CD"), ("Resentful", "#D191C5"), ("Jealous", "#D8A4CB"),
        ("Contempt", "#C394C2"), ("Revolted", "#C8A3C5"),
        // Sadness
        ("Agony", "#B3A6D4"), ("Hurt", "#C2B8DA"), ("Depressed", "#B8ADD8"), ("Sorrow", "#C7C2E2"),
        ("Dismayed", "#B1B4DD"), ("Displeased", "#C0C5E3"), ("Regretful", "#BACAE4"), ("Guilty", "#C5D6EA"),
        ("Isolated", "#B7D4E4"), ("Lonely", "#CAE2EE"), ("Grief", "#B5DAE2"), ("Powerless", "#C6E5E8"),
        // Surprise
        ("Shocked", "#B6E3E9"), ("Dismayed", "#C4EAED"), ("Disillusioned", "#BEE2DC"), ("Perplexed", "#CEE8E5"),
        ("Astonished", "#B9E8E2"), ("Awe-struck", "#CDEDE8"), ("Speechless", "#B9E5D2"), ("Astounded", "#CAEADB"),
        ("Stimulated", "#ABDFC8"), ("Touched", "#BBE5D1"),
        // Joy
        ("Pleased", "#AADCA7"), ("Satisfied", "#BDE4B8"), ("Amused", "#ACDD9C"), ("Delighted", "#BCE2AF"),
        ("Jovial", "#B8E19B"), ("Blissful", "#CBE8B0"), ("Triumphant", "#C6E59D"), ("Illustrious", "#D5E9AA"),
        ("Eager", "#D6E99A"), ("Hopeful", "#E0EEB0"), ("Excited", "#DCEBA8"), ("Zeal", "#E3F0B8"),
        ("Euphoric", "#ECF0B5"), ("Jubilation", "#F2F4C3"), ("Enchanted", "#ECF0B5"), ("Rapture", "#F5F7C6"),
        // Love
        ("Romantic", "#FCF4AC"), ("Fondness", "#FCF7BF"), ("Sentimental", "#FBF49C"), ("Attracted", "#FEF6B1"),
        ("Passion", "#FDEE8F"), ("Infatuation", "#FDF5A0"), ("Caring", "#FED992"), ("Compassionate", "#FDE0A0"),
        ("Relieved", "#FEC89A"), ("Satisfied", "#FDD0A7"),
        // Fear
        ("Frightened", "#FDB193"), ("Helpless", "#FEBBA4"), ("Panic", "#FDA192"), ("Hysterical", "#FDAEA5"),
        ("Inferior", "#F99691"), ("Inadequate", "#FDA3A2"), ("Worried", "#F89496"), ("Anxious", "#FEA2A7"),
        ("Mortified", "#F892A0"), ("Dread", "#FCA1B3"),
    };

    // The print only gives the resting colour. Hover and press are made from it the same way
    // the base Poke Button Prefab's light blue has a lighter hover and a deeper, stronger press,
    // so each wedge keeps its own hue instead of flashing the base prefab's blue.
    private const float HoverTowardWhite = 0.35f;   // hover = 35% of the way to white
    private const float PressSaturationAdd = 0.35f; // press = more saturated...
    private const float PressBrightness = 0.75f;    // ...and a quarter darker

    // The base buttons are half see-through (alpha 0.5) and the button shader blends with
    // what is behind them. Solid here so the wedges show the printed colours, not a mix.
    private const float WedgeAlpha = 1f;

    private readonly struct WedgeColourJob
    {
        public readonly InteractableColorVisual Visual;
        public readonly RoundedBoxProperties Box;
        public readonly Color Colour;

        public WedgeColourJob(InteractableColorVisual visual, RoundedBoxProperties box, Color colour)
        {
            Visual = visual;
            Box = box;
            Colour = colour;
        }
    }

    [MenuItem("Thought Bubble/Radial Menu/3 - Colour Bubble Emotion Wheel Prefab")]
    private static void ColourEmotionWheelPrefab()
    {
        // LoadPrefabContents reads the file on disk. If the prefab is also open in Prefab
        // Mode, saving here and saving there would overwrite each other.
        PrefabStage openStage = PrefabStageUtility.GetCurrentPrefabStage();
        if (openStage != null && openStage.assetPath == WheelPrefabPath)
        {
            Debug.LogError("[RadialMenuTools] Bubble Emotion Wheel Prefab is open in Prefab Mode. Save or discard " +
                           "your changes there and leave Prefab Mode, then run this again. Nothing was changed.");
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(WheelPrefabPath) == null)
        {
            Debug.LogError($"[RadialMenuTools] '{WheelPrefabPath}' not found. Nothing was changed.");
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(WheelPrefabPath);
        try
        {
            // Check all three rings before changing anything, so a mismatch can't leave the
            // wheel half coloured. Non-short-circuit & so one run reports every problem.
            var jobs = new List<WedgeColourJob>();
            bool ok = CollectRing(root, "Ring 1 - Core", CoreColours, jobs)
                      & CollectRing(root, "Ring 2 - Feelings", FeelingColours, jobs)
                      & CollectRing(root, "Ring 3 - Words", WordColours, jobs);
            if (!ok)
            {
                Debug.LogError("[RadialMenuTools] The wheel doesn't match the colour tables (see the errors above). " +
                               "Nothing was changed.");
                return;
            }

            foreach (WedgeColourJob job in jobs)
                ApplyWedgeColour(job);

            PrefabUtility.SaveAsPrefabAsset(root, WheelPrefabPath);
            Debug.Log($"[RadialMenuTools] Coloured {jobs.Count} wedges in '{WheelPrefabPath}'.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // Pairs each wedge in the named ring with its colour, in Hierarchy order. Returns false
    // (and logs why) if the ring is missing, has the wrong number of wedges, or a wedge's
    // label isn't the one expected at that position.
    private static bool CollectRing(GameObject root, string ringName, (string Label, string Hex)[] colours,
                                    List<WedgeColourJob> jobs)
    {
        RadialRing ring = null;
        foreach (RadialRing candidate in root.GetComponentsInChildren<RadialRing>(true))
        {
            if (candidate.name == ringName)
            {
                ring = candidate;
                break;
            }
        }

        if (ring == null)
        {
            Debug.LogError($"[RadialMenuTools] No RadialRing named '{ringName}' in the wheel prefab.");
            return false;
        }

        var wedges = new List<PokeWedge>();
        foreach (Transform child in ring.transform)
        {
            if (child.TryGetComponent(out PokeWedge wedge))
                wedges.Add(wedge);
        }

        if (wedges.Count != colours.Length)
        {
            Debug.LogError($"[RadialMenuTools] '{ringName}' has {wedges.Count} wedges; the colour table expects {colours.Length}.");
            return false;
        }

        bool ok = true;
        for (int i = 0; i < wedges.Count; i++)
        {
            Transform visual = wedges[i].transform.Find(ButtonVisualPath);
            var colourVisual = visual != null ? visual.GetComponent<InteractableColorVisual>() : null;
            var box = visual != null ? visual.GetComponent<RoundedBoxProperties>() : null;
            var label = visual != null ? visual.GetComponentInChildren<TMP_Text>(true) : null;

            if (colourVisual == null || box == null || label == null)
            {
                Debug.LogError($"[RadialMenuTools] '{wedges[i].name}' in '{ringName}' is missing InteractableColorVisual, " +
                               $"RoundedBoxProperties or its label under '{ButtonVisualPath}'.");
                ok = false;
                continue;
            }

            string expected = colours[i].Label;
            if (label.text.Trim() != expected)
            {
                Debug.LogError($"[RadialMenuTools] Wedge {i + 1} of '{ringName}' says '{label.text}', but the colour " +
                               $"table expects '{expected}' there. Were wedges reordered or renamed?");
                ok = false;
                continue;
            }

            if (!ColorUtility.TryParseHtmlString(colours[i].Hex, out Color colour))
            {
                Debug.LogError($"[RadialMenuTools] '{colours[i].Hex}' for '{expected}' is not a valid colour.");
                ok = false;
                continue;
            }

            jobs.Add(new WedgeColourJob(colourVisual, box, colour));
        }

        return ok;
    }

    private static void ApplyWedgeColour(WedgeColourJob job)
    {
        Color normal = job.Colour;
        normal.a = WedgeAlpha;

        Color hover = Color.Lerp(job.Colour, Color.white, HoverTowardWhite);
        hover.a = WedgeAlpha;

        Color.RGBToHSV(job.Colour, out float hue, out float saturation, out float value);
        Color press = Color.HSVToRGB(hue, Mathf.Min(1f, saturation + PressSaturationAdd), value * PressBrightness);
        press.a = WedgeAlpha;

        // The colours used in Play mode. InteractableColorVisual fades between them as the
        // button is hovered and pressed. Disabled is left as the base prefab's grey.
        var visualSo = new SerializedObject(job.Visual);
        visualSo.FindProperty("_normalColorState.Color").colorValue = normal;
        visualSo.FindProperty("_hoverColorState.Color").colorValue = hover;
        visualSo.FindProperty("_selectColorState.Color").colorValue = press;
        visualSo.ApplyModifiedPropertiesWithoutUndo();

        // The colour shown in the Editor outside Play mode.
        var boxSo = new SerializedObject(job.Box);
        boxSo.FindProperty("_color").colorValue = normal;
        boxSo.ApplyModifiedPropertiesWithoutUndo();
    }
}
