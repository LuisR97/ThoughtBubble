using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;

/// <summary>
/// Shows the emotion wheel beside a menu when that menu's "open emotion wheel" button is
/// pressed. One copy lives on the Bubble Menu and one on the Create New Bubble Screen; both
/// open the same wheel.
///
/// On the Bubble Menu the wheel goes on the side of the hand that is NOT holding the bubble,
/// so the free hand can poke it. Bubble in the left hand: the wheel appears at the
/// right-hand anchor. Bubble in the right hand: at the left-hand anchor.
///
/// On the Create screen no bubble is held (the new bubble is still the dummy, which no hand
/// holds), so the right-hand anchor is used. Put that screen's one anchor in both slots.
///
/// The wheel is placed once per press rather than followed every frame. That matches the
/// menu itself: AppearInFrontOfUser places the Bubble Menu once when it opens and then
/// leaves it where it is.
///
/// The wheel is hidden whenever the object this sits on closes, so it never lingers: for the
/// Bubble Menu, when the bubble is released; for the Create screen, when Return to Main Menu
/// closes it. (Confirm and Cancel leave the Create screen open, so BubbleInstantiator hides
/// the wheel for those.) That also hides it at startup: the wheel stays active in the scene
/// so its poke buttons can finish initializing, and when PreInitializeHidden closes these
/// menus after their warm-up, the wheel is hidden with them.
/// </summary>
public class EmotionWheelOpener : MonoBehaviour
{
    [Tooltip("The button on this menu that opens the emotion wheel (the object with its " +
             "Pointable Unity Event Wrapper).")]
    [SerializeField] private PointableUnityEventWrapper _openWheelButton;

    [Tooltip("The emotion wheel in the scene (Bubble Emotion Wheel Menu). Leave it ACTIVE in " +
             "the scene: its poke buttons only initialize if they start active, and this " +
             "script hides it when the Bubble Menu hides after its warm-up.")]
    [SerializeField] private GameObject _emotionWheel;

    [Tooltip("Where the wheel goes when the bubble is held in the LEFT hand, so the right " +
             "hand can press it (Radial Menu Transform for Right Hand Use). Also used when no " +
             "bubble is held, as on the Create screen.")]
    [SerializeField] private Transform _rightHandUseAnchor;

    [Tooltip("Where the wheel goes when the bubble is held in the RIGHT hand, so the left " +
             "hand can press it (Radial Menu Transform for Left Hand Use). On the Create " +
             "screen, put the same anchor here as in Right Hand Use Anchor.")]
    [SerializeField] private Transform _leftHandUseAnchor;

    private void Awake()
    {
        // The button doesn't exist yet. Say so once instead of failing on every press.
        if (_openWheelButton == null)
            Debug.LogWarning($"{nameof(EmotionWheelOpener)}: no Open Wheel Button assigned, " +
                             "so the emotion wheel can't be opened yet.", this);
    }

    private void OnEnable()
    {
        if (_openWheelButton != null)
            _openWheelButton.WhenSelect.AddListener(OnOpenWheelPressed);
    }

    private void OnDisable()
    {
        if (_openWheelButton != null)
            _openWheelButton.WhenSelect.RemoveListener(OnOpenWheelPressed);

        // The wheel is its own object in the scene, not a child of the Bubble Menu, so it
        // has to be hidden here rather than going away with the menu. Keep it that way:
        // Unity refuses to SetActive a child while its parent is part-way through being
        // switched off, so this line would fail if the wheel were moved under the menu.
        if (_emotionWheel != null)
            _emotionWheel.SetActive(false);
    }

    private void OnOpenWheelPressed(PointerEvent evt)
    {
        if (_emotionWheel == null || _rightHandUseAnchor == null || _leftHandUseAnchor == null)
        {
            Debug.LogError($"{nameof(EmotionWheelOpener)}: assign Emotion Wheel and both anchors " +
                           "in the Inspector.", this);
            return;
        }

        Bubble bubble = ScenePropReference.Instance != null ? ScenePropReference.Instance.currentBubbleBeingGrabbed : null;
        BubbleHoldingHands holder = bubble != null ? bubble.GetComponent<BubbleHoldingHands>() : null;

        // The left hand is only the free one when the right hand alone is holding. Every
        // other case (left hand only, both hands, the hand couldn't be told, or no bubble
        // held at all, as on the Create screen) uses the right-hand side.
        bool heldInLeft = holder != null && holder.IsHeldBy(Handedness.Left);
        bool heldInRight = holder != null && holder.IsHeldBy(Handedness.Right);
        Transform anchor = heldInRight && !heldInLeft ? _leftHandUseAnchor : _rightHandUseAnchor;

        // Position comes from the anchor, a child of the Bubble Menu, so the wheel lands
        // beside the menu.
        //
        // Facing is aimed at the user's head instead of copied from the anchor. The anchor
        // faces the same way as the menu, so copying it would leave the wheel parallel to the
        // menu and turned slightly away from the user, because it sits off to one side.
        //
        // The direction runs from the head to the wheel: a world-space panel's forward (+Z)
        // points away from whoever is reading it, the same convention AppearInFrontOfUser
        // uses for the menu. Height is ignored so the wheel stays level, like the menu does.
        Quaternion facing = anchor.rotation;
        Camera head = Camera.main; // Meta's CenterEyeAnchor is tagged MainCamera
        if (head != null)
        {
            Vector3 headToWheel = anchor.position - head.transform.position;
            headToWheel.y = 0f;
            // Only near zero if the wheel is straight above or below the head; keep the
            // anchor's facing then rather than producing an undefined rotation.
            if (headToWheel.sqrMagnitude > 0.0001f)
                facing = Quaternion.LookRotation(headToWheel, Vector3.up);
        }

        _emotionWheel.transform.SetPositionAndRotation(anchor.position, facing);
        _emotionWheel.SetActive(true);
    }
}
