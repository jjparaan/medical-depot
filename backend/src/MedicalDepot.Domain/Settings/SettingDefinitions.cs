using System.Globalization;

namespace MedicalDepot.Domain.Settings;

/// <summary>Names of the built-in settings (the ones the code actually reads).</summary>
public static class SettingNames
{
    public const string InquiryMaxQuantityPerLine = "inquiry_max_quantity_per_line";
    public const string InquiryMaxPerMinutePerVisitor = "inquiry_max_per_minute_per_visitor";
    public const string DashboardLowStockListSize = "dashboard_low_stock_list_size";
    public const string ShopPageSize = "shop_page_size";
    public const string AdminProductsPageSize = "admin_products_page_size";
    public const string StockHistoryRows = "stock_history_rows";
    public const string ProductMaxRetailPrice = "product_max_retail_price";
    public const string ReportRangeDays = "report_range_days";
    public const string ExpiryAlertDays = "expiry_alert_days";
    public const string DashboardExpiryListSize = "dashboard_expiry_list_size";
    public const string NotificationReadRetentionHours = "notification_read_retention_hours";
    public const string StoreVatRegistered = "store_vat_registered";
    public const string StoreName = "store_name";
    public const string StoreAddress = "store_address";
    public const string StoreTin = "store_tin";
    public const string CashCountStartingCash = "cash_count_starting_cash";
}

public enum SettingKind
{
    Integer,
    Decimal,

    /// <summary>A comma-separated list of whole numbers (the Reports page's day ranges).</summary>
    IntegerList,

    /// <summary>Free text that may be empty; <see cref="SettingDefinition.Max"/> is the most characters allowed.</summary>
    Text,
}

/// <summary>A built-in setting: its default, its type, the range a value must fall in and the remarks it is seeded with.</summary>
public sealed record SettingDefinition(
    string Name, string DefaultValue, SettingKind Kind, decimal Min, decimal Max, string Remarks)
{
    /// <summary>The most distinct numbers an <see cref="SettingKind.IntegerList"/> value may hold.</summary>
    public const int MaxListItems = 6;

    /// <summary>The message shown when a value is not a number in range, e.g. "Enter a whole number from 1 to 999."</summary>
    public string RangeMessage => Kind == SettingKind.IntegerList
        ? $"Enter 1 to {MaxListItems} whole numbers of days from {Format(Min)} to {Format(Max)}, separated by commas."
        : Kind == SettingKind.Text
        ? $"Value must be {Format(Max)} characters or fewer."
        : $"Enter {(Kind == SettingKind.Integer ? "a whole number" : "a number")} from {Format(Min)} to {Format(Max)}.";

    /// <summary>
    /// The distinct numbers of an <see cref="SettingKind.IntegerList"/> value, ascending, or null when the text is not
    /// 1 to <see cref="MaxListItems"/> whole numbers (digits only, spaces around each allowed) that each fall in range.
    /// </summary>
    public IReadOnlyList<int>? ParseList(string value)
    {
        var numbers = new SortedSet<int>();
        foreach (var part in value.Split(','))
        {
            if (!int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number < Min || number > Max)
                return null;
            numbers.Add(number);
        }
        return numbers.Count is >= 1 and <= MaxListItems ? numbers.ToList() : null;
    }

    /// <summary>
    /// Parses <paramref name="value"/> in the invariant culture and checks the range. On success returns the canonical
    /// text to store (e.g. "010" becomes "10"); otherwise <paramref name="error"/> says what is wrong.
    /// </summary>
    public bool TryNormalize(string value, out string canonical, out string? error)
    {
        canonical = value;
        error = null;
        if (Kind == SettingKind.Text)
        {
            canonical = value.Trim();
            if (canonical.Length <= Max) return true;
            error = RangeMessage;
            return false;
        }

        if (Kind == SettingKind.IntegerList)
        {
            if (ParseList(value) is { } list)
            {
                canonical = string.Join(',', list.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                return true;
            }
            error = RangeMessage;
            return false;
        }

        if (Kind == SettingKind.Integer)
        {
            if (int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole)
                && whole >= Min && whole <= Max)
            {
                canonical = whole.ToString(CultureInfo.InvariantCulture);
                return true;
            }
        }
        else if (decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                 && number >= Min && number <= Max)
        {
            canonical = number.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        error = RangeMessage;
        return false;
    }

    private static string Format(decimal value) => value.ToString("N0", CultureInfo.InvariantCulture);
}

/// <summary>The built-in settings registry. The infrastructure seeder inserts any that are missing at startup.</summary>
public static class SettingDefinitions
{
    public static readonly IReadOnlyList<SettingDefinition> All =
    [
        new(SettingNames.InquiryMaxQuantityPerLine, "999", SettingKind.Integer, 1, 999,
            "Most units of one product allowed on a single inquiry."),
        new(SettingNames.InquiryMaxPerMinutePerVisitor, "10", SettingKind.Integer, 1, 1000,
            "Inquiries one visitor (IP address) may send per minute. Applies to new visitors and after a quiet minute."),
        new(SettingNames.DashboardLowStockListSize, "10", SettingKind.Integer, 1, 100,
            "How many low-stock products the dashboard lists."),
        new(SettingNames.ShopPageSize, "12", SettingKind.Integer, 1, 48,
            "Products per page in the public shop (the shop shows at most 48)."),
        new(SettingNames.AdminProductsPageSize, "20", SettingKind.Integer, 1, 100,
            "Products per page in the admin Products list."),
        new(SettingNames.StockHistoryRows, "200", SettingKind.Integer, 1, 1000,
            "How many recent stock movements the stock panel shows per product."),
        new(SettingNames.ProductMaxRetailPrice, "10000000", SettingKind.Decimal, 1, 1_000_000_000,
            "Highest retail/cost price (PHP) accepted when saving a product."),
        new(SettingNames.ReportRangeDays, "7,30,90", SettingKind.IntegerList, 1, 3650,
            "Day ranges offered on the Reports page, separated by commas. All time is always offered."),
        new(SettingNames.ExpiryAlertDays, "90", SettingKind.Integer, 1, 730,
            "Batches expiring within this many days are flagged as expiring soon."),
        new(SettingNames.DashboardExpiryListSize, "10", SettingKind.Integer, 1, 100,
            "How many expiring or expired batches the dashboard lists."),
        new(SettingNames.NotificationReadRetentionHours, "48", SettingKind.Integer, 1, 720,
            "How many hours a notification you have read stays in the bell before it is removed."),
        new(SettingNames.StoreVatRegistered, "0", SettingKind.Integer, 0, 2,
            "0 = not answered (senior/PWD discount is off), 1 = VAT-registered, 2 = not VAT-registered."),
        new(SettingNames.StoreName, "", SettingKind.Text, 0, 200, "Printed on the sales slip."),
        new(SettingNames.StoreAddress, "", SettingKind.Text, 0, 200, "Printed on the sales slip."),
        new(SettingNames.StoreTin, "", SettingKind.Text, 0, 200, "Printed on the sales slip."),
        new(SettingNames.CashCountStartingCash, "0", SettingKind.Decimal, 0, 1_000_000,
            "Cash in the drawer at the start of the day. Prefills the cash count."),
    ];

    private static readonly Dictionary<string, SettingDefinition> ByName =
        All.ToDictionary(d => SystemSetting.Normalize(d.Name));

    /// <summary>Finds a built-in by name, ignoring case.</summary>
    public static SettingDefinition? Find(string name) => ByName.GetValueOrDefault(SystemSetting.Normalize(name));
}
