namespace MedicalDepot.Domain.Sales;

/// <summary>Who claimed the statutory discount; a sale carries at most one.</summary>
public enum DiscountType { Senior = 1, Pwd = 2 }

/// <summary>One eligible line after the discount. All three are whole centavos.</summary>
public readonly record struct DiscountedAmount(decimal VatRemoved, decimal Discount, decimal Net);

/// <summary>
/// The senior citizen / PWD sum for one line: a VAT-registered store takes the 12% VAT out first, then 20% comes off what is left.
/// Each step is rounded to centavos, halves away from zero.
/// </summary>
public static class SeniorPwdDiscount
{
    private const decimal VatDivisor = 1.12m;
    private const decimal Rate = 0.20m;

    public static DiscountedAmount Apply(decimal gross, bool vatRegistered)
    {
        var taxBase = vatRegistered ? Round(gross / VatDivisor) : gross;
        var discount = Round(taxBase * Rate);
        return new DiscountedAmount(gross - taxBase, discount, taxBase - discount);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
