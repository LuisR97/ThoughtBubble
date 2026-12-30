using UnityEngine;
using Oculus.Interaction;

/// <summary>
/// Lives on the root of every Poke Wedge Button. When the wedge is pressed while a bubble
/// is held, it gives that bubble this wedge's emotion: the bubble turns the wedge's colour,
/// the emotion (the wedge's label) goes into the bubble's data, and the save file is
/// written straight away.
///
/// When no bubble is held but a new one is being created, the emotion goes to that new
/// bubble instead: the dummy bubble turns the wedge's colour as a preview, and the real
/// bubble is given the emotion and colour when it is confirmed.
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
        // Without these the fallbacks above would save "No Label" and a see-through black.
        if (labelText == null || roundedBoxProperties == null)
        {
            Debug.LogError($"{nameof(WedgeButtonInteraction)}: '{name}' has no label or no " +
                           "RoundedBoxProperties under it, so it has no emotion to give.", this);
            return;
        }

        ScenePropReference props = ScenePropReference.Instance;

        // A bubble in hand comes first. The dummy from a create flow left by Return to Main
        // Menu can still exist, and it must not take a choice meant for the held bubble.
        Bubble bubble = props != null ? props.currentBubbleBeingGrabbed : null;
        if (bubble != null)
        {
            bubble.SetEmotion(ReturnEmotionLabel(), ReturnEmotionColor());

            // Save now, the same way deleting a bubble does, rather than waiting until the app
            // is paused or closed. A crash or force-quit in between would lose the choice.
            if (props.savedBubbles != null)
            {
                props.savedBubbles.SaveToFile();
            }
            return;
        }

        // Nothing held, but a new bubble is being made: the choice goes to it. Nothing is
        // saved here; the new bubble isn't in the save file until the next save either.
        BubbleInstantiator creator = props != null ? props.bubbleInstantiator : null;
        if (creator != null && creator.IsCreatingBubble)
        {
            creator.SetNewBubbleEmotion(ReturnEmotionLabel(), ReturnEmotionColor());
            return;
        }

        Debug.LogWarning($"{nameof(WedgeButtonInteraction)}: '{ReturnEmotionLabel()}' was pressed " +
                         "but no bubble is being held or created.", this);
    }
}
