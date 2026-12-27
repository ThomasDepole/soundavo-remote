namespace SoundavoRemote.Models
{
    /// <summary>A saved set of zones that can be controlled together.</summary>
    public class ZoneGroup
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public List<int> Zones { get; set; } = new();
    }
}
