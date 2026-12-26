using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Models
{
    public class AmpCommand
    {
        public AmpCommandAction Action { get; set; }
        public int Value { get; set; } = 0;
        public int ZoneNumber { get; set; }

        public AmpCommand(int zone, AmpCommandAction action, int value = 0)
        {
            ZoneNumber = zone;
            Action = action;
            Value = value;
        }

        public AmpCommand() { }
    }

    public enum AmpCommandAction
    {
        PowerOn,
        PowerOff,
        /// <summary>Set volume in percent. The service adds the zone's gain.</summary>
        Volumn,
        /// <summary>Exact amp volume (0-38), ignoring the zone's gain. Used by the gain wizard.</summary>
        OutputVolume,
        Source,
        Treble,
        Bass,
        Balance,
        Mute
    }
}
