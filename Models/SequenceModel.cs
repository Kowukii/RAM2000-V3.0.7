namespace RAM100_PRISM_2.Models
{
    public class SequenceModel
    {
        public long Id { get; set; }
        public string StartTime { get; set; }
        public string EndTime { get; set; }
        public string PresetName { get; set; }
        public double StartFrequency { get; set; }
        public double StartIntensity { get; set; }
        public int SaveInterval { get; set; }
        public string Mode { get; set; }
        public double MaxCh1 { get; set; }
        public double MaxCh2 { get; set; }
        public double MaxCh3 { get; set; }
        public double MaxCh4 { get; set; }
        public string RecipeContent { get; set; }
        public string DisplayName => $"[{Id}] {StartTime} - {PresetName} ({Mode})";
    }
}