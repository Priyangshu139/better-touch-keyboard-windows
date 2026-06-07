using System;

namespace GhostBoard
{
    public class AppSettings
    {
        public double Left { get; set; } = -1;
        public double Top { get; set; } = -1;
        public double Width { get; set; } = 970;
        public double Height { get; set; } = 310;
        public string CurrentLayout { get; set; } = "TKL";
        public double OpacityValue { get; set; } = 0.85;
        public double SplitGapWidth { get; set; } = 60;
        public bool IsSettingsVisible { get; set; } = true;
    }

    public class MultiSlotSettings
    {
        public AppSettings Slot1 { get; set; } = new AppSettings();
        public AppSettings Slot2 { get; set; } = new AppSettings();
        public AppSettings Slot3 { get; set; } = new AppSettings();
        public int LastUsedSlot { get; set; } = 1;
        public AppSettings AutoSave { get; set; } = new AppSettings();

        // Global color configuration properties
        public string BgColor { get; set; } = "#F9101015";
        public string BorderColor { get; set; } = "#FF00E5FF";
        public string KeyBgColor { get; set; } = "#22FFFFFF";
        public string KeyTextColor { get; set; } = "#FFFFFF";
        public string AccentColor { get; set; } = "#FF00E5FF";
    }
}
