namespace Chronos.Algorithms.Infrastructure;

public sealed class InfrastructureOptimizationOptions
{
    public double BudgetCredits { get; }
    public double BudgetQuantumCredits { get; }
    public int MaxBudgetUnits { get; }
    public long MaxDynamicProgrammingTransitions { get; }
    public int MaxPathNodes { get; }

    public InfrastructureOptimizationOptions(double budgetCredits, double budgetQuantumCredits = 1,
        int maxBudgetUnits = 100_000, long maxDynamicProgrammingTransitions = 5_000_000,
        int maxPathNodes = 2_000_000)
    {
        BudgetCredits = Nonnegative(budgetCredits, nameof(budgetCredits));
        BudgetQuantumCredits = Nonnegative(budgetQuantumCredits, nameof(budgetQuantumCredits));
        if (budgetQuantumCredits == 0) throw new ArgumentOutOfRangeException(nameof(budgetQuantumCredits));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBudgetUnits);
        if (maxBudgetUnits > 1_000_000)
            throw new ArgumentOutOfRangeException(nameof(maxBudgetUnits), "The DP state array is limited to 1,000,001 budget entries.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDynamicProgrammingTransitions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPathNodes);
        MaxBudgetUnits = maxBudgetUnits;
        MaxDynamicProgrammingTransitions = maxDynamicProgrammingTransitions;
        MaxPathNodes = maxPathNodes;
    }

    private static double Nonnegative(double value, string name) => double.IsFinite(value) && value >= 0
        ? value : throw new ArgumentOutOfRangeException(name);
}
