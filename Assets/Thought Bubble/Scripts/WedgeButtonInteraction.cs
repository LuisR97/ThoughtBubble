using UnityEngine;
using Oculus.Interaction;

/// <summary>
/// Lives on the root of every Poke Wedge Button. When the wedge is pressed while a bubble
/// is held, it gives that bubble this wedge's emotion: the bubble turns the wedge's colour,
/// the emotion (the wedge's label) goes into the bubble's data, and the save file is
/// written straight away.
/// </summary>
public class WedgeButtonInteraction : MonoBehaviour
{
    private PointableUnityEventWrapper _pokeButton;
    public RoundedBoxProperties roundedBoxProperties;
    public Color emotionColor;
    public TMPro.TextMeshProUGUI labelText;

    void Awake()
    {
        _pokeButton = GetComponent<PointableUnityEventWrapper>();

        // Both live on the child Visuals/ButtonVisual, not on this root object, so search the
        // children. Found here rather than wired in the Inspector so every wedge works
        // without being set up by hand.
        if (roundedBoxProperties == null)
        {
            roundedBoxProperties = GetComponentInChildren<RoundedBoxProperties>(true);
        }
        if (labelText == null)
        {
            labelText = GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        }
    }

    void OnEnable()
    {
        _pokeButton.WhenSelect.AddListener(OnWedgePressed);
    }

    void OnDisable()
    {
        _pokeButton.WhenSelect.RemoveListener(OnWedgePressed);
    }

    public Color ReturnEmotionColor()
    {
        if (roundedBoxProperties != null)
        {
            emotionColor = roundedBoxProperties.Color;
        }
        return emotionColor;
    }

    public string ReturnEmotionLabel()
    {
        if (labelText != null)
        {
            return labelText.text;
        }
        else
        {
            return "No Label";
        }
    }

    private void OnWedgePressed(PointerEvent evt)
    {
        ScenePropReference props = ScenePropReference.Instance;
        Bubble bubble = props != null ? props.currentBubbleBeingGrabbed : null;
        if (bubble == null)
        {
            Debug.LogWarning($"{nameof(WedgeButtonInteraction)}: '{ReturnEmotionLabel()}' was pressed " +
                             "but no bubble is being held.", this);
            return;
        }

        // Without these the fallbacks above would save "No Label" and a see-through black.
        if (labelText == null || roundedBoxProperties == null)
        {
            Debug.LogError($"{nameof(WedgeButtonInteraction)}: '{name}' has no label or no " +
                           "RoundedBoxProperties under it, so it has no emotion to give.", this);
            return;
        }

        bubble.SetEmotion(ReturnEmotionLabel(), ReturnEmotionColor());

        // Save now, the same way deleting a bubble does, rather than waiting until the app is
        // paused or closed. A crash or force-quit in between would lose the choice.
        if (props.savedBubbles != null)
        {
            props.savedBubbles.SaveToFile();
        }
    }
}
