using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Ecology.Possession;

/// <summary>
/// The slider values of creature possession (sliders 990 - 1009 and 1050 - 1068), plus the legal body size range
/// (<see cref="SliderId.BioBodySize"/>), the inheritance growth sensitivity (<see cref="SliderId.BioGenerationalGrowthFactor"/>)
/// and the mutation standard deviation (<see cref="SliderId.BioMutationRate"/>).
/// </summary>
public readonly record struct CreaturePossessionSettings(
    float TrotFroudeNumber,
    float SprintFroudeNumber,
    float JumpHeightPerBodyHeight,
    float StepHeightPerBodyHeight,
    float BodyWidthPerHeight,
    float HungerPerSecond,
    float GrowthSecondsToAdult,
    float GrowthMaxHunger,
    float HatchlingSizeFraction,
    float PointsPerSurvivedMinute,
    float PointsPerMeal,
    float AdaptCostPoints,
    float AdaptGeneStep,
    float BiteReachPerBodyHeight,
    float MealSatiationPerMassRatio,
    float EatMinHunger,
    float OffspringStartHunger,
    float CameraDistancePerBodyHeight,
    float CameraHeightPerBodyHeight,
    float BodySizeMin,
    float BodySizeMax,
    float GenerationalGrowthFactor,
    float MutationSigma,
    float StarvationSeconds,
    float CameraMinDistancePerBodyHeight,
    float MinScreenHeightFraction,
    float FoodSearchRadiusMeters,
    float FoodSearchHeightMeters,
    float RouteStuckSeconds,
    float RouteMaxFailedPlans,
    float ClingAdhesionPascals,
    float ClimbSpeedPerGaitSpeed,
    float GripReachPerBodyHeight,
    float WingAdaptCostPoints,
    float WingSpanPerBodyHeight,
    float WingChordPerBodyHeight,
    float WingMaxLiftCoefficient,
    float WingLiftToDragRatio,
    float WingStrokeAirspeed,
    float WingStallLiftFraction,
    float FlightEnergyJoulesPerKg,
    float WingGripAreaFraction,
    float WingArealMassKgPerM2)
{
    public static CreaturePossessionSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static CreaturePossessionSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        ContinuousParameterBank.TryGetDefinition(SliderId.BioBodySize, out SliderDefinition bodySize);
        return new CreaturePossessionSettings(
            bank.GetSliderValue(SliderId.PossessionTrotFroudeNumber),
            bank.GetSliderValue(SliderId.PossessionSprintFroudeNumber),
            bank.GetSliderValue(SliderId.PossessionJumpHeightPerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionStepHeightPerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionBodyWidthPerHeight),
            bank.GetSliderValue(SliderId.PossessionHungerPerSecond),
            bank.GetSliderValue(SliderId.PossessionGrowthSecondsToAdult),
            bank.GetSliderValue(SliderId.PossessionGrowthMaxHunger),
            bank.GetSliderValue(SliderId.PossessionHatchlingSizeFraction),
            bank.GetSliderValue(SliderId.PossessionPointsPerSurvivedMinute),
            bank.GetSliderValue(SliderId.PossessionPointsPerMeal),
            bank.GetSliderValue(SliderId.PossessionAdaptCostPoints),
            bank.GetSliderValue(SliderId.PossessionAdaptGeneStep),
            bank.GetSliderValue(SliderId.PossessionBiteReachPerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionMealSatiationPerMassRatio),
            bank.GetSliderValue(SliderId.PossessionEatMinHunger),
            bank.GetSliderValue(SliderId.PossessionOffspringStartHunger),
            bank.GetSliderValue(SliderId.PossessionCameraDistancePerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionCameraHeightPerBodyHeight),
            bodySize.MinValue,
            bodySize.MaxValue,
            bank.GetSliderValue(SliderId.BioGenerationalGrowthFactor),
            bank.GetSliderValue(SliderId.BioMutationRate),
            bank.GetSliderValue(SliderId.PossessionStarvationSeconds),
            bank.GetSliderValue(SliderId.PossessionCameraMinDistancePerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionMinScreenHeightFraction),
            bank.GetSliderValue(SliderId.PossessionFoodSearchRadiusMeters),
            bank.GetSliderValue(SliderId.PossessionFoodSearchHeightMeters),
            bank.GetSliderValue(SliderId.PossessionRouteStuckSeconds),
            bank.GetSliderValue(SliderId.PossessionRouteMaxFailedPlans),
            bank.GetSliderValue(SliderId.PossessionClingAdhesionPascals),
            bank.GetSliderValue(SliderId.PossessionClimbSpeedPerGaitSpeed),
            bank.GetSliderValue(SliderId.PossessionGripReachPerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionWingAdaptCostPoints),
            bank.GetSliderValue(SliderId.PossessionWingSpanPerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionWingChordPerBodyHeight),
            bank.GetSliderValue(SliderId.PossessionWingMaxLiftCoefficient),
            bank.GetSliderValue(SliderId.PossessionWingLiftToDragRatio),
            bank.GetSliderValue(SliderId.PossessionWingStrokeAirspeed),
            bank.GetSliderValue(SliderId.PossessionWingStallLiftFraction),
            bank.GetSliderValue(SliderId.PossessionFlightEnergyJoulesPerKg),
            bank.GetSliderValue(SliderId.PossessionWingGripAreaFraction),
            bank.GetSliderValue(SliderId.PossessionWingArealMassKgPerM2));
    }
}
