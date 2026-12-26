using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Utils
{
    public static class VolumeUtils
    {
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
