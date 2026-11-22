using Chronos.Algorithms.Infrastructure;
using Chronos.Core.Domain;
using Chronos.Core.Graph;

namespace Chronos.Tests;

public sealed class InfrastructurePlannerTests
{
    [Fact]
    public void DynamicProgrammingBeatsBenefitPerCostGreedyOnSmallKnapsackCounterexample()
    {
        var graph = Graph();
        var options = new[]
        {
            Facility(1, cost: 3, strategic: 5),
            Facility(2, cost: 2, strategic: 3),
            Facility(3, cost: 2, strategic: 3)
        };
        var report = Plan(graph, options, budget: 4);
        Assert.Equal(new[] { 2, 3 }, report.DynamicProgramming.Selections.Select(item => item.Option.Id));
        Assert.Equal(6, report.DynamicProgramming.TotalBenefitPoints);
        Assert.Equal(new[] { 1 }, report.GreedyBaseline.Selections.Select(item => item.Option.Id));
        Assert.Equal(5, report.GreedyBaseline.TotalBenefitPoints);
        Assert.All(new[] { report.DynamicProgramming, report.GreedyBaseline }, plan =>
        {
            Assert.True(plan.ActualConstructionCostCredits <= 4);
            Assert.True(plan.ReservedBudgetCredits <= 4);
        });
    }

    [Fact]
    public void ZeroBudgetSelectsPositiveFreeOptionsAndExcludesPaidOptions()
    {
        var report = Plan(Graph(), [Facility(1, cost: 0, strategic: 2), Facility(2, cost: 0.1, strategic: 9)], budget: 0);
        Assert.Equal(new[] { 1 }, report.DynamicProgramming.Selections.Select(item => item.Option.Id));
        Assert.Equal(InfrastructureExclusionReason.CostExceedsBudget, Assert.Single(report.Excluded).Reason);
        Assert.Equal(0, report.DynamicProgramming.ActualConstructionCostCredits);
    }

    [Fact]
    public void QuantizationRoundsCostsUpAndBudgetDown()
    {
        var report = InfrastructurePlanner.Plan(Graph(),
            [Facility(1, cost: 6, strategic: 10), Facility(2, cost: 4, strategic: 9), Facility(3, cost: 10, strategic: 100)],
            new InfrastructureOptimizationOptions(10, budgetQuantumCredits: 3), Policy());
        Assert.Equal(3, report.BudgetUnits);
        Assert.Equal(new[] { 1 }, report.DynamicProgramming.Selections.Select(item => item.Option.Id));
        Assert.Equal(2, Assert.Single(report.DynamicProgramming.Selections).BudgetUnits);
        Assert.Equal(6, report.DynamicProgramming.ReservedBudgetCredits);
        Assert.Equal(6, report.DynamicProgramming.ActualConstructionCostCredits);
        Assert.Contains(report.Excluded, item => item.Option.Id == 3 && item.Reason == InfrastructureExclusionReason.CostExceedsBudget);
    }

    [Fact]
    public void EqualBenefitAndCostTiesAreStableByInfrastructureId()
    {
        var report = Plan(Graph(), [Facility(9, 1, 5), Facility(2, 1, 5)], budget: 1);
        Assert.Equal(new[] { 2 }, report.DynamicProgramming.Selections.Select(item => item.Option.Id));
        Assert.Equal(new[] { 2 }, report.GreedyBaseline.Selections.Select(item => item.Option.Id));
    }

    [Fact]
    public void BuildDelayLimitsEligibilityAndProductionBenefitsUseRemainingHorizon()
    {
        var policy = new InfrastructureBenefitPolicy(10,
            new Dictionary<ResourceType, double> { [ResourceType.Food] = 2 }, strategicValueWeight: 1);
        var report = InfrastructurePlanner.Plan(Graph(),
            [Facility(1, cost: 1, duration: 8, strategic: 3, production: 3),
             Facility(2, cost: 1, duration: 10, strategic: 1, production: 5),
             Facility(3, cost: 0, duration: 10.01, strategic: 100)],
            new InfrastructureOptimizationOptions(10), policy);
        Assert.Equal(15, report.DynamicProgramming.Selections.Single(item => item.Option.Id == 1).BenefitPoints);
        Assert.Equal(1, report.DynamicProgramming.Selections.Single(item => item.Option.Id == 2).BenefitPoints);
        Assert.Contains(report.Excluded, item => item.Option.Id == 3 && item.Reason == InfrastructureExclusionReason.ConstructionAfterHorizon);
        Assert.Equal(10, report.DynamicProgramming.Selections.Single(item => item.Option.Id == 2).CompletionHours);
    }

    [Fact]
    public void NegativeSignedEffectsCanMakeAnOptionUnattractive()
    {
        var policy = new InfrastructureBenefitPolicy(10,
            new Dictionary<ResourceType, double> { [ResourceType.Food] = 1 }, strategicValueWeight: 1);
        var report = InfrastructurePlanner.Plan(Graph(),
            [Facility(1, cost: 0, production: -2), Facility(2, cost: 0, strategic: 1)],
            new InfrastructureOptimizationOptions(0), policy);
        Assert.Equal(new[] { 2 }, report.DynamicProgramming.Selections.Select(item => item.Option.Id));
        Assert.Equal(1, report.DynamicProgramming.TotalBenefitPoints);
    }

    [Fact]
    public void LargeConfiguredBudgetStillReturnsAnAuditableFeasiblePlan()
    {
        var report = InfrastructurePlanner.Plan(Graph(),
            [Facility(1, cost: 99_999, strategic: 5), Facility(2, cost: 100_001, strategic: 6)],
            new InfrastructureOptimizationOptions(100_000, maxBudgetUnits: 100_000,
                maxDynamicProgrammingTransitions: 1_000_000), Policy());
        Assert.Equal(new[] { 1 }, report.DynamicProgramming.Selections.Select(item => item.Option.Id));
        Assert.True(report.DynamicProgramming.ActualConstructionCostCredits <= 100_000);
        Assert.Equal(100_000, report.BudgetUnits);
    }

    [Theory]
    [InlineData(104729)]
    [InlineData(1729)]
    [InlineData(42)]
    public void MatchesIndependentExhaustiveSubsetOracle(int seed)
    {
        var random = new Random(seed);
        for (var scenario = 0; scenario < 30; scenario++)
        {
            var budget = random.Next(13);
            var options = Enumerable.Range(0, 7)
                .Select(index => Facility(index, random.Next(9), strategic: random.Next(13))).ToArray();
            var report = Plan(Graph(), options, budget);
            var expected = 0d;
            for (var mask = 0; mask < (1 << options.Length); mask++)
            {
                var cost = 0;
                var benefit = 0;
                for (var index = 0; index < options.Length; index++)
                {
                    if ((mask & (1 << index)) == 0) continue;
                    cost += (int)options[index].ConstructionCost;
                    benefit += (int)options[index].StrategicValue;
                }
                if (cost <= budget) expected = Math.Max(expected, benefit);
            }
            Assert.Equal(expected, report.DynamicProgramming.TotalBenefitPoints);
            Assert.True(report.DynamicProgramming.ActualConstructionCostCredits <= budget);
            Assert.True(report.DynamicProgramming.UsedBudgetUnits <= report.BudgetUnits);
        }
    }

    [Fact]
    public void EnforcesTransitionPathNodeAndBudgetStateLimitsExplicitly()
    {
        var graph = Graph();
        var options = new[] { Facility(1, 1, 2), Facility(2, 1, 3) };
        Assert.Throws<InvalidOperationException>(() => InfrastructurePlanner.Plan(graph, options,
            new InfrastructureOptimizationOptions(2, maxDynamicProgrammingTransitions: 5), Policy()));
        Assert.Throws<InvalidOperationException>(() => InfrastructurePlanner.Plan(graph, [Facility(1, 1, 1)],
            new InfrastructureOptimizationOptions(2, maxPathNodes: 1), Policy()));
        Assert.Throws<InvalidOperationException>(() => InfrastructurePlanner.Plan(graph, [],
            new InfrastructureOptimizationOptions(10, maxBudgetUnits: 5), Policy()));
    }

    [Fact]
    public void RejectsInvalidOptionsDuplicatesAndUnknownLocations()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureOptimizationOptions(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureOptimizationOptions(1, budgetQuantumCredits: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureOptimizationOptions(1, maxBudgetUnits: 1_000_001));
        Assert.Throws<ArgumentException>(() => new InfrastructureBenefitPolicy(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureBenefitPolicy(-1, strategicValueWeight: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureBenefitPolicy(1,
            new Dictionary<ResourceType, double> { [ResourceType.Food] = double.NaN }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureBenefitPolicy(1,
            new Dictionary<ResourceType, double> { [(ResourceType)99] = 1 }));
        var graph = Graph();
        Assert.Throws<ArgumentException>(() => InfrastructurePlanner.Plan(graph,
            [Facility(1, 0, 1), Facility(1, 0, 2)], new InfrastructureOptimizationOptions(1), Policy()));
        Assert.Throws<KeyNotFoundException>(() => InfrastructurePlanner.Plan(graph,
            [Facility(1, 0, 1, locationId: 99)], new InfrastructureOptimizationOptions(1), Policy()));
        Assert.Throws<ArgumentNullException>(() => InfrastructurePlanner.Plan(null!, [], new(1), Policy()));
    }

    [Fact]
    public void InputsAreNotMutatedAndResultsAreReadOnly()
    {
        var graph = Graph();
        var option = Facility(1, cost: 5, strategic: 10);
        var revision = graph.Revision;
        var report = Plan(graph, [option], budget: 5);
        Assert.Equal(revision, graph.Revision);
        Assert.Same(option, Assert.Single(report.DynamicProgramming.Selections).Option);
        Assert.Throws<NotSupportedException>(() => ((IList<InfrastructureSelection>)report.DynamicProgramming.Selections).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<ExcludedInfrastructure>)report.Excluded).Clear());
    }

    private static GalaxyGraph Graph()
    {
        var graph = new GalaxyGraph();
        graph.AddLocation(new(10, "Colony", LocationKind.Colony, default, 10, 1, 1, 1, []));
        return graph;
    }

    private static Infrastructure Facility(int id, double cost = 0, double strategic = 0,
        double duration = 0, double production = 0, int locationId = 10) =>
        new(id, $"Option {id}", locationId, InfrastructureKind.Farm, cost, duration,
            populationImpact: 0, technologyImpact: 0, strategicValue: strategic,
            productionChangePerHour: new Dictionary<ResourceType, double> { [ResourceType.Food] = production });

    private static InfrastructureBenefitPolicy Policy() =>
        new(100, strategicValueWeight: 1);

    private static InfrastructurePlanningReport Plan(GalaxyGraph graph, Infrastructure[] options,
        double budget) => InfrastructurePlanner.Plan(graph, options,
        new InfrastructureOptimizationOptions(budget), Policy());
}
