using Oculus.Interaction;
using ThoughtBubble;
using UnityEngine;

public class BubbleInstantiator : MonoBehaviour
{
    [Tooltip("The bubble prefab to spawn.")]
    [SerializeField] private GameObject _bubblePrefab;
    [SerializeField] private GameObject dummyBubblePrefab;
    public GameObject currentDummyBubble;
    [Tooltip("Where new bubbles appear. Leave empty to spawn at this object's position.")]
    [SerializeField] private Transform _spawnPoint;
    [Tooltip("The emotion wheel (Bubble Emotion Wheel Menu). Hidden when the new bubble is " +
             "confirmed or cancelled. The Create screen stays open after both, so the " +
             "Emotion Wheel Opener on it doesn't hide the wheel then.")]
    [SerializeField] private GameObject _emotionWheel;

    // The emotion picked on the emotion wheel for the bubble being created, and its colour.
    // Kept here because the real bubble doesn't exist until Confirm; SpawnBubble hands both
    // over to it. Null when no emotion has been picked.
    private string _newBubbleEmotion;
    private Color _newBubbleColor;

    private PointableUnityEventWrapper buttonEventWrapper;
    private SavedBubbleData bubbleData;
    private MicrophoneRecorder microphoneRecorder;
    private BubbleTranscriber bubbleTranscriber;

    void Awake()
    {
        buttonEventWrapper = GetComponent<PointableUnityEventWrapper>();
        if (buttonEventWrapper == null)
        {
            Debug.LogError($"{nameof(BubbleInstantiator)}: no PointableUnityEventWrapper component found.", this);
            return;
        }
        buttonEventWrapper.WhenSelect.AddListener(ButtonPress);
    }

    void Start()
    {
        bubbleData = ScenePropReference.Instance.savedBubbles;
        microphoneRecorder = ScenePropReference.Instance.microphoneRecorder;
        bubbleTranscriber = ScenePropReference.Instance.bubbleTranscriber;
    }

    //Gets called from CONFIRM BUBBLE button in the Create Bubble menu 
    public void ButtonPress(PointerEvent evt)
    {
        Debug.Log("Button pressed.");
        SpawnBubble();
    }

    /// <summary>
    /// Instantiates a single instance of the bubble prefab at the spawn point
    /// (or this object's transform if no spawn point is set) and returns it.
    /// </summary>
    public GameObject SpawnBubble()
    {
        if (_bubblePrefab == null)
        {
            Debug.LogError($"{nameof(BubbleInstantiator)}: no bubble prefab assigned.", this);
            return null;
        }

        Transform origin = _spawnPoint != null ? _spawnPoint : transform;
        Destroy(currentDummyBubble);
        currentDummyBubble = null; 

        GameObject bubbleObject = Instantiate(_bubblePrefab, origin.position, origin.rotation);
        Bubble bubble = bubbleObject.GetComponent<Bubble>();
        // Hand over the emotion picked while the dummy stood in for this bubble. SetEmotion
        // recolours it too, keeping the real bubble's own transparency.
        if (_newBubbleEmotion != null)
            bubble.SetEmotion(_newBubbleEmotion, _newBubbleColor);
        EndEmotionChoice();
        // Finalize any in-progress recording and close the mic before saving it.
        if (microphoneRecorder != null) microphoneRecorder.CoolMic();
        bubble.BubbleData.audioFilePath = microphoneRecorder.SaveLastRecordingToFile();
        // Kick off transcription. This returns immediately — the text lands on the bubble
        // seconds later, so bubble creation never waits on the model. The Bubble Menu reads
        // the result when the user grabs the bubble, by which point it has usually finished.
        if (bubbleTranscriber != null)
            bubbleTranscriber.Enqueue(bubble);
        else
            Debug.LogWarning($"{nameof(BubbleInstantiator)}: no BubbleTranscriber on ScenePropReference; bubble will have no transcription.", this);
        // Track the live bubble so it's included in saves. It keeps the prefab's default
        // color unless an emotion was picked above; its state, emotion included, is
        // snapshotted from the live components at save time.
        bubbleData.Register(bubble);
        return bubbleObject;
    }

    /// <summary>
    /// True while a new bubble is being made: from Create until Confirm or Cancel, while the
    /// dummy bubble stands in for it.
    /// </summary>
    public bool IsCreatingBubble => currentDummyBubble != null;

    /// <summary>
    /// Records the emotion picked on the emotion wheel for the bubble being created, and tints
    /// the dummy bubble to preview it. The real bubble gets both when it is confirmed.
    /// </summary>
    public void SetNewBubbleEmotion(string emotion, Color color)
    {
        _newBubbleEmotion = emotion;
        _newBubbleColor = color;

        BubbleColor dummyColor = currentDummyBubble != null ? currentDummyBubble.GetComponent<BubbleColor>() : null;
        if (dummyColor != null)
        {
            // Keep the dummy's own transparency, the same way Bubble.SetEmotion keeps a real
            // bubble's.
            color.a = dummyColor.Color.a;
            dummyColor.Color = color;
        }
    }

    // Forgets the picked emotion and hides the wheel once the bubble is confirmed or
    // cancelled, so one bubble's choice never carries over to the next.
    private void EndEmotionChoice()
    {
        _newBubbleEmotion = null;
        if (_emotionWheel != null)
            _emotionWheel.SetActive(false);
    }

    public void SpawnDummyBubble(PointerEvent evt)
    {
        if (dummyBubblePrefab == null)
        {
            Debug.LogError($"{nameof(BubbleInstantiator)}: no dummy bubble prefab assigned.", this);
            return;
        }

        Transform origin = _spawnPoint != null ? _spawnPoint : transform;
        GameObject bubbleObject = Instantiate(dummyBubblePrefab, origin.position, origin.rotation);
        currentDummyBubble = bubbleObject;

        // Fresh create flow: start with no emotion picked. Return to Main Menu doesn't end the
        // flow through Confirm or Cancel, so a choice from before it could still be here.
        _newBubbleEmotion = null;

        if (microphoneRecorder != null)
        {
            // Fresh create flow: drop any leftover recording so confirming without
            // recording produces no audio, not the previous bubble's.
            microphoneRecorder.DiscardLastRecording();

            // Desktop/Link has a ~1s WASAPI device-open freeze, so warm the mic now
            // (at Create Bubble) to hide it. Quest opens the mic in ~27ms with no
            // freeze, so there it just starts the device at record-press instead —
            // keeping the mic closed until the user actually records.
#if !UNITY_ANDROID
            microphoneRecorder.WarmMic();
#endif
        }
    }

    public void DestroyDummyBubble()
    {
        if (currentDummyBubble != null)
        {
            Destroy(currentDummyBubble);
            currentDummyBubble = null;
        }
        EndEmotionChoice();

        // Cancelled the create flow — close the mic (any recording is discarded).
        if (microphoneRecorder != null) microphoneRecorder.CoolMic();
    }
}
