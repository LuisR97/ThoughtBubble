using Oculus.Interaction;
using UnityEngine;
using TMPro;
using UnityEngine.Events;
using System;
using Oculus.Interaction.Input;

public class BubbleMenu : MonoBehaviour
{
    private ScenePropReference scenePropReference; //TODO make sure this reference still works after being made private
    public PointableUnityEventWrapper playAudioButton, pauseAudioButton, rewindAudioButton, chooseColorButton;
    private PokeInteractableToggle playAudioButtonToggle, pauseAudioButtonToggle, rewindAudioButtonToggle, chooseColorButtonToggle;
    //The delete button is owned by BubbleDeleter (also on this menu object).
    //TODO add text scroll with audio transcription
    public TMP_Text audioLengthText, timeCounterText;
    [Tooltip("Optional for now: shows the grabbed bubble's transcription. Safe to leave " +
             "unassigned — the transcription still gets written to the bubble either way.")]
    public TMP_Text transcriptionText;
    [Tooltip("Appended after the text so far while a bubble is still being transcribed. " +
             "Display only — this is never written into the saved bubble data.")]
    public string pendingLabel = "…transcribing…";
    private bool isAudioPlaying;
    private bool isAudioFinishedPlaying = false;
    public UnityEvent onAudioFinishedPlaying;

    void Awake()
    {
        playAudioButtonToggle = playAudioButton.gameObject.GetComponent<PokeInteractableToggle>();
        pauseAudioButtonToggle = pauseAudioButton.gameObject.GetComponent<PokeInteractableToggle>();
        rewindAudioButtonToggle = rewindAudioButton.gameObject.GetComponent<PokeInteractableToggle>();
        chooseColorButtonToggle = chooseColorButton.gameObject.GetComponent<PokeInteractableToggle>();

        playAudioButton.WhenSelect.AddListener(PlayOrResumeAudio);
        pauseAudioButton.WhenSelect.AddListener(PauseAudio);
        rewindAudioButton.WhenSelect.AddListener(RewindAudio);

    }
    void Start()
    {
        scenePropReference = ScenePropReference.Instance;
    }

    void OnEnable()
    {
        playAudioButtonToggle.Enable();
        pauseAudioButtonToggle.Disable();
        rewindAudioButtonToggle.Disable();
        isAudioPlaying = false;
        isAudioFinishedPlaying = false;
        timeCounterText.text = "0:00";
        audioLengthText.text = "0:00";

        // Read Instance directly rather than the cached field: OnEnable runs before Start,
        // so on the menu's first (pre-hidden) activation the cached reference is still null.
        if (scenePropReference == null)
            scenePropReference = ScenePropReference.Instance;

        ShowTranscription();

        // Transcription is chunked and can span sessions, so text keeps arriving while
        // the menu is open. Listen to both: progress for each finished chunk, complete
        // for the last one, so the label fills in live instead of going stale.
        if (scenePropReference != null && scenePropReference.bubbleTranscriber != null)
        {
            scenePropReference.bubbleTranscriber.onTranscriptionProgress += OnTranscriptionUpdated;
            scenePropReference.bubbleTranscriber.onTranscriptionComplete += OnTranscriptionUpdated;
        }
    }

    void OnDisable()
    {
        if (scenePropReference != null && scenePropReference.bubbleTranscriber != null)
        {
            scenePropReference.bubbleTranscriber.onTranscriptionProgress -= OnTranscriptionUpdated;
            scenePropReference.bubbleTranscriber.onTranscriptionComplete -= OnTranscriptionUpdated;
        }
    }

    /// <summary>
    /// Fills the transcription label from whichever bubble is currently grabbed. An
    /// unfinished bubble shows the text so far followed by the pending marker, so the
    /// user can read what exists and still see that more is coming.
    /// </summary>
    private void ShowTranscription()
    {
        if (transcriptionText == null) return;   // label not built in the scene yet

        Bubble bubble = scenePropReference != null ? scenePropReference.currentBubbleBeingGrabbed : null;
        if (bubble == null)
        {
            transcriptionText.text = "";
            return;
        }

        Bubble.Data data = bubble.BubbleData;
        string text = string.IsNullOrEmpty(data.transcription) ? "" : data.transcription;

        if (!data.transcriptionComplete && !string.IsNullOrEmpty(data.audioFilePath))
            text = string.IsNullOrEmpty(text) ? pendingLabel : text + " " + pendingLabel;

        transcriptionText.text = text;
    }

    /// <summary>Only refresh if the updated bubble is the one the menu is showing.</summary>
    private void OnTranscriptionUpdated(Bubble bubble, string text)
    {
        if (scenePropReference == null || bubble != scenePropReference.currentBubbleBeingGrabbed)
            return;
        ShowTranscription();
    }

    void OnDestroy()
    {
        playAudioButton.WhenSelect.RemoveListener(PlayOrResumeAudio);
        pauseAudioButton.WhenSelect.RemoveListener(PauseAudio);
        rewindAudioButton.WhenSelect.RemoveListener(RewindAudio);
    }

    void Update()
    {
        AudioSource source = scenePropReference.audioSource;

        // Nothing loaded yet — a streamed recording may still be loading from disk,
        // or the bubble was released (which clears the clip). Wait for it.
        if (source == null || source.clip == null)
            return;

        // Length is known as soon as the clip is loaded, whether or not it's playing yet.
        audioLengthText.text = FormatTime(source.clip.length);

        if (source.isPlaying)
        {
            isAudioPlaying = true;
            isAudioFinishedPlaying = false;
            timeCounterText.text = FormatTime(source.time);
        }
        else if (isAudioPlaying && !isAudioFinishedPlaying)
        {
            // Was playing and has now stopped on its own → finished. (A user pause goes
            // through PauseAudio, which clears isAudioPlaying, so we don't land here for pauses.)
            isAudioPlaying = false;
            isAudioFinishedPlaying = true;
            timeCounterText.text = FormatTime(source.clip.length);
            onAudioFinishedPlaying?.Invoke();
        }
    }

    public void PlayOrResumeAudio(PointerEvent evt)
    {
        // If no bubble is currently grabbed
        if (scenePropReference.currentBubbleBeingGrabbed == null)
        {
            Debug.LogWarning("No bubble is currently being grabbed.");
            return;
        }

        //for whatever reason if there is no audio file path for the current bubble
        string audioFilePath = scenePropReference.currentBubbleBeingGrabbed.BubbleData.audioFilePath;
        if (string.IsNullOrEmpty(audioFilePath))
        {
            Debug.LogWarning("No audio file path found for the current bubble.");
            return;
        }

        AudioSource source = scenePropReference.audioSource;

        //Audio is already playing so dont do anything
        if (source.isPlaying)
        {
            return;
        }

        // A clip is loaded but not playing → it was paused, so resume from that point.
        // (Release clears the clip, so a non-null clip always belongs to this bubble.)
        if (source.clip != null)
        {
            source.UnPause();
            isAudioPlaying = true;
            if (source.isPlaying)
            {
                return;
            }
        }

        // Nothing loaded (fresh grab) → load this bubble's recording and play from the start.
        scenePropReference.microphoneRecorder.PlayRecording(audioFilePath);
        isAudioPlaying = true;
        isAudioFinishedPlaying = false;
    }

    public void PauseAudio(PointerEvent evt)
    {
        scenePropReference.audioSource.Pause();
        isAudioPlaying = false;
    }

    public void RewindAudio(PointerEvent evt)
    {
        scenePropReference.audioSource.time = 0f;
        timeCounterText.text = "0:00";
        PauseAudio(evt);
        isAudioPlaying = false;
        isAudioFinishedPlaying = false;
    }

    private string FormatTime(float seconds)
    {
        int minutes = Mathf.FloorToInt(seconds / 60f);
        int secs = Mathf.FloorToInt(seconds % 60f);
        return string.Format("{0}:{1:00}", minutes, secs);
    }

    //TODO add a method for resetting all the buttons


    
}
