using UnityEngine;
using ThoughtBubble;
using Newtonsoft.Json;

/// <summary>
/// Lives on the bubble prefab. Owns the bubble's persistent state via the nested
/// <see cref="Data"/> DTO (the only thing serialized to JSON) and bridges it to
/// the live components (transform, BubbleColor, BubbleOrbitMotion).
/// </summary>
public class Bubble : MonoBehaviour
{
    /// <summary>Plain, Unity-free snapshot written to / read from JSON.</summary>
    [System.Serializable]
    public class Data
    {
        public double currentX, currentY, currentZ;
        public int r, g, b, a;            // 0–255 per channel
        public string transcription;

        // Transcription is done in chunks and can span several sessions: a long
        // recording takes longer to transcribe than the user is likely to wear the
        // headset. These two fields are what let it resume instead of restarting.
        // 'transcription' above holds the text finished SO FAR — never a placeholder.
        public double transcribedSeconds;      // how much of the audio is already done
        public bool transcriptionComplete;     // true once the whole file has been read

        public bool isMovingClockwise;
        public bool isOrbiting;
        public string audioFilePath;      // relative to Application.persistentDataPath

        // The emotion picked on the emotion wheel: the pressed wedge's label, e.g. "Frustrated".
        // Null until one is picked, and for bubbles saved before this field existed.
        // Its colour isn't stored separately: picking an emotion recolours the bubble, and
        // r/g/b/a above already save the bubble's colour.
        public string emotion;

        public Data() { }                 // required for JSON deserialization

        /// <summary>True when this bubble has audio that still needs transcribing.</summary>
        [JsonIgnore] public bool NeedsTranscription =>
            !transcriptionComplete && !string.IsNullOrEmpty(audioFilePath);

        // Convenience accessors for code only. [JsonIgnore] keeps Newtonsoft from
        // serializing these (a Vector3/Color getter recurses via 'normalized' and
        // throws a self-referencing loop). The persisted data is the fields above.
        [JsonIgnore] public Vector3 Position => new Vector3((float)currentX, (float)currentY, (float)currentZ);
        [JsonIgnore] public Color Color => new Color(r / 255f, g / 255f, b / 255f, a / 255f);
    }

    [SerializeField] private Data data = new Data();
    public Data BubbleData => data; //THIS IS THE STRUCTURE THAT HOLDS THE BUBBLE'S DATA AND IS WHAT YOU CAN ACCESS THROUGH CODE

    private BubbleColor _color;
    private BubbleOrbitMotion _orbit;

    private void Awake()
    {
        _color = GetComponent<BubbleColor>();
        _orbit = GetComponent<BubbleOrbitMotion>();
    }

    /// <summary>Reads live world state into <see cref="data"/> and returns it (for saving).</summary>
    public Data CaptureSnapshot()
    {
        data.currentX = transform.position.x;
        data.currentY = transform.position.y;
        data.currentZ = transform.position.z;

        if (_color != null)
        {
            Color c = _color.Color;
            data.r = (int)(c.r * 255); data.g = (int)(c.g * 255);
            data.b = (int)(c.b * 255); data.a = (int)(c.a * 255);
        }
        if (_orbit != null)
        {
            data.isMovingClockwise = _orbit.clockwise;
            data.isOrbiting = _orbit.IsOrbiting;
        }
        return data;
    }

    /// <summary>Pushes loaded data onto this live bubble (call right after Instantiate).</summary>
    public void ApplyData(Data incomingData)
    {
        data = incomingData;
        transform.position = incomingData.Position;
        if (_color != null) _color.Color = incomingData.Color;
        if (incomingData.isOrbiting && _orbit != null)
            _orbit.ResumeOrbit(incomingData.isMovingClockwise);
    }

    /// <summary>
    /// Gives this bubble an emotion from the emotion wheel: recolours it and records both
    /// in <see cref="BubbleData"/>. This does not write the save file; the caller does.
    /// </summary>
    public void SetEmotion(string emotion, Color color)
    {
        data.emotion = emotion;

        // Keep the bubble's own transparency. The wheel's colours are solid because the
        // wheel is UI, not because the bubble should become solid.
        if (_color != null)
        {
            color.a = _color.Color.a;
            _color.Color = color;
        }

        // CaptureSnapshot copies the colour in again at save time. Writing it here as well
        // means BubbleData is right straight away, not only after the next save.
        data.r = (int)(color.r * 255); data.g = (int)(color.g * 255);
        data.b = (int)(color.b * 255); data.a = (int)(color.a * 255);
    }
}
