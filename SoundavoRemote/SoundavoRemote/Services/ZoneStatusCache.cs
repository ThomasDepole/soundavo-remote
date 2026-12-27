using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public class ZoneStatusCache
    {
        private List<ZoneStatus>? _zoneStatuses;
        public List<ZoneStatus> ZoneStatuses => (_zoneStatuses == null) ? GetStatuses() : _zoneStatuses;

        public void SetStatuses(List<ZoneStatus> zoneStatuses)
        {
            //the amp doesn't always report its zones in order
            _zoneStatuses = zoneStatuses.OrderBy(z => z.ZoneNumber).ToList();
        }

        private  List<ZoneStatus> GetStatuses()
        {
            return _zoneStatuses = new List<ZoneStatus>
            {
                new ZoneStatus
                {
                    ZoneNumber = 1,
                    Name = "Zone1",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 10,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                },
                new ZoneStatus
                {
                    ZoneNumber = 2,
                    Name = "Zone2",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 5,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                },
                new ZoneStatus
                {
                    ZoneNumber = 3,
                    Name = "Zone3",
                    PowerOn = false,
                    KeypadConnected = true,
                    Volume = 30,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 3,
                },
                new ZoneStatus
                {
                    ZoneNumber = 4,
                    Name = "Zone4",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 15,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 3,
                },
                new ZoneStatus
                {
                    ZoneNumber = 5,
                    Name = "Zone5",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 5,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 5,
                },
                new ZoneStatus
                {
                    ZoneNumber = 6,
                    Name = "Zone6",
                    PowerOn = false,
                    KeypadConnected = true,
                    Volume = 1,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                }
            };
        }
    }
}
