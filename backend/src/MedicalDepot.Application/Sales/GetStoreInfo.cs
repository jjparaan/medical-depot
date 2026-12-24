using MedicalDepot.Application.Abstractions;
using MedicalDepot.Application.Common;
using MedicalDepot.Domain.Settings;

namespace MedicalDepot.Application.Sales;

/// <summary><c>VatRegistered</c> is null while System Config has no answer, which also keeps the discount off.</summary>
public record StoreInfoDto(string StoreName, string StoreAddress, string StoreTin, bool? VatRegistered);

/// <summary>The store details a sale form and the sales slip need, without opening System Config.</summary>
public sealed class GetStoreInfo(ISystemSettings settings)
{
    public Task<Result<StoreInfoDto>> ExecuteAsync() => Task.FromResult<Result<StoreInfoDto>>(new StoreInfoDto(
        settings.GetText(SettingNames.StoreName), settings.GetText(SettingNames.StoreAddress),
        settings.GetText(SettingNames.StoreTin), SaleDiscount.VatRegistered(settings)));
}
