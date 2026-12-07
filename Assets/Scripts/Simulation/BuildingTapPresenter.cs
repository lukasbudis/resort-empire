namespace ResortEmpire
{
    // What a tap on a building on the S1 map opens.
    public enum BuildingTapAction
    {
        None,
        OpenActionMenu,
        OpenWorkerAllocation
    }

    // SCRUM-167 (FR-24, FR-26): before the wave a tap offers the upgrade and moving a Worker.
    // At the highest level there is nothing to choose, so S3 opens directly.
    // During the wave the map does not react; S3 is opened from S2 as before (FR-37).
    public static class BuildingTapPresenter
    {
        // buildingAvailable = the building is purchased and in the simulation,
        // canOfferUpgrade = SimulationRunner.CanOfferUpgrade, overlayOpen = S3, S5 or the menu is already shown.
        public static BuildingTapAction Resolve(GameState state, bool buildingAvailable, bool canOfferUpgrade,
            bool overlayOpen)
        {
            if (overlayOpen || !buildingAvailable || state != GameState.AwaitingWave)
                return BuildingTapAction.None;

            return canOfferUpgrade
                ? BuildingTapAction.OpenActionMenu
                : BuildingTapAction.OpenWorkerAllocation;
        }
    }
}
