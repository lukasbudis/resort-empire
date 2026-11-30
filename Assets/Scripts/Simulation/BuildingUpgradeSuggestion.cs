namespace ResortEmpire
{
    public sealed class BuildingUpgradeSuggestion
    {
        public string BuildingId { get; }
        public int CurrentLevel { get; }
        public int TargetLevel { get; }
        public int CurrentCapacity { get; }
        public int TargetCapacity { get; }

        internal BuildingUpgradeSuggestion(string buildingId, int currentLevel, int targetLevel,
            int currentCapacity, int targetCapacity)
        {
            BuildingId = buildingId;
            CurrentLevel = currentLevel;
            TargetLevel = targetLevel;
            CurrentCapacity = currentCapacity;
            TargetCapacity = targetCapacity;
        }
    }
}
