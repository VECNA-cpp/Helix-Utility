using System.Collections.Generic;

namespace KeyRemap.Models
{
    public class AppSettings
    {
        public List<RemapLayout> Layouts { get; set; } = new List<RemapLayout>();
        public string CurrentLayoutName { get; set; } = "Default";
        public bool IsMouseScrollEnabled { get; set; } = false;
        public int MouseHoldDelay { get; set; } = 200;
        public int MouseScrollInterval { get; set; } = 80;
    }
}
