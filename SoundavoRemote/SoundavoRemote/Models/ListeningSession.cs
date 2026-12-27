namespace SoundavoRemote.Models
{
    /// <summary>A temporary set of zones that play the same source at the same set volume.</summary>
    public class ListeningSession
    {
        public List<int> Zones { get; set; } = new();
        /// <summary>The volume the zones should be set to (0-38), before gain.</summary>
        public int Volume { get; set; }
        public int Source { get; set; } = 1;
        /// <summary>A zone that is on has a different volume or source, e.g. from a keypad.</summary>
        public bool OutOfSync { get; set; }
    }
}
