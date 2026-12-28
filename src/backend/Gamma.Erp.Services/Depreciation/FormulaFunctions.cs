namespace Gamma.Erp.Services.Depreciation;

/// <summary>What a function of a formula takes: a code first or not, and how many amounts.</summary>
public sealed record FormulaTakes(bool Code, int Least, int Most);

/// <summary>The functions a formula may call, and who answers them. Trying: the formula is only checked, so a division by zero is let through.</summary>
public sealed record FormulaFunctions(IReadOnlyDictionary<string, FormulaTakes> Amounts, Func<string, string?, IReadOnlyList<decimal>, decimal> Call, bool Trying = false);
