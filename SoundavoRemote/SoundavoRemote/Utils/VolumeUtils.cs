using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Utils
{
    public static class VolumeUtils
    {
        public const int MaxVolume = 38;
        public const int MaxGain = 10;

        /// <summary>The volume to send to the amp for the volume the user set. Zero stays silent.</summary>
        public static int ApplyGain(int setVolume, int gain)
        {
            return setVolume <= 0 ? 0 : Math.Min(MaxVolume, setVolume + gain);
        }

        /// <summary>The set volume that best explains what the amp reports, e.g. after a keypad change.</summary>
        public static int RemoveGain(int output, int gain)
        {
            //below the gain there is no exact match; 1 keeps the zone audible if it is sent again
            return output <= 0 ? 0 : Math.Max(1, output - gain);
        }

        public static int PercentToVolume(int percent)
        {
            var vol = ((double)percent / 100) * 38;
            var volInt = int.Parse(Math.Round(vol, 0).ToString());
            return volInt;
        }

        public static int VolumeToPercent(int volumn)
        {
            var percent = ((double)volumn / 38) * 100;
            var percentInt = int.Parse(Math.Round(percent, 0).ToString());
            return percentInt;
        }
    }
}
