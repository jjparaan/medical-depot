using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Tests.Domain;

public class SeniorPwdDiscountTests
{
    [Theory]
    [InlineData(1, 112.00, true, 12.00, 20.00, 80.00)]
    [InlineData(1, 112.00, false, 0.00, 22.40, 89.60)]
    [InlineData(3, 9.99, true, 3.21, 5.35, 21.41)]
    [InlineData(1, 0.00, true, 0.00, 0.00, 0.00)]
    [InlineData(1, 0.14, true, 0.01, 0.03, 0.10)] // 0.14 / 1.12 is exactly half a centavo over 0.12
    public void Line(int quantity, double unitPrice, bool vat, double vatRemoved, double discount, double net)
    {
        var result = SeniorPwdDiscount.Apply(quantity * (decimal)unitPrice, vat);
        Assert.Equal((decimal)vatRemoved, result.VatRemoved);
        Assert.Equal((decimal)discount, result.Discount);
        Assert.Equal((decimal)net, result.Net);
    }
}
