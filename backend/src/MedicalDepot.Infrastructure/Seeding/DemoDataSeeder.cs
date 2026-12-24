using MedicalDepot.Domain.Catalog;
using MedicalDepot.Domain.Common;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Inventory;
using MedicalDepot.Domain.Purchasing;
using MedicalDepot.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MedicalDepot.Infrastructure.Seeding;

/// <summary>Fills an empty development database with a believable catalogue. Never run in production.</summary>
public static class DemoDataSeeder
{
    public static async Task SeedAsync(AppDbContext db, TimeProvider clock)
    {
        if (await db.Products.AnyAsync()) return;

        var now = clock.GetUtcNow();
        var categories = new[] { "Pain Relief", "Vitamins & Supplements", "First Aid", "Diagnostic Devices", "Mobility Aids" }
            .Select(name => new Category { Name = name, Slug = Slugger.From(name) })
            .ToDictionary(c => c.Name);
        db.Categories.AddRange(categories.Values);

        var catalogue = new List<(Product Product, int Stock)>();
        void Add(string sku, string name, string? generic, string? maker, string category, ProductType type,
            decimal price, decimal cost, bool rx, int reorder, int stock, string description, bool published = true)
        {
            catalogue.Add((new Product
            {
                Sku = sku,
                Name = name,
                Slug = Slugger.From(name), // names are unique in the demo set; the SKU never goes into a public URL
                GenericName = generic,
                Manufacturer = maker,
                Description = description,
                CategoryId = categories[category].Id,
                ProductType = type,
                Price = price,
                CostPrice = cost,
                IsPrescriptionOnly = rx,
                SeniorPwdDiscount = type == ProductType.Pharmacy,
                IsPublished = published,
                ReorderLevel = reorder,
                CreatedAt = now,
                UpdatedAt = now,
            }, stock));
        }

        const ProductType Medicine = ProductType.Pharmacy;
        const ProductType Device = ProductType.MedicalEquipment;
        Add("PCM500", "Paracetamol 500mg Tablet", "Paracetamol", "Generic Pharma", "Pain Relief", Medicine, 4.50m, 2.80m, false, 50, 400, "Relieves mild to moderate pain and reduces fever.");
        Add("IBU200", "Ibuprofen 200mg Tablet", "Ibuprofen", "Generic Pharma", "Pain Relief", Medicine, 6.00m, 3.50m, false, 50, 30, "Anti-inflammatory pain reliever.");
        Add("AMX500", "Amoxicillin 500mg Capsule", "Amoxicillin", "Generic Pharma", "Pain Relief", Medicine, 12.00m, 7.50m, true, 40, 120, "Antibiotic. Prescription required.");
        Add("VITC500", "Vitamin C 500mg Tablet", "Ascorbic acid", "Wellness Labs", "Vitamins & Supplements", Medicine, 5.00m, 3.00m, false, 100, 0, "Daily immune support.");
        Add("MULTI30", "Multivitamin Tablets (30s)", null, "Wellness Labs", "Vitamins & Supplements", Medicine, 350.00m, 240.00m, false, 10, 25, "Complete daily multivitamin.");
        Add("ALC500", "Isopropyl Alcohol 70% 500ml", "Isopropyl alcohol", "CleanCare", "First Aid", Medicine, 95.00m, 60.00m, false, 20, 80, "Antiseptic for skin and surfaces.");
        Add("BAND100", "Adhesive Bandages (100 pcs)", null, "CleanCare", "First Aid", Device, 120.00m, 75.00m, false, 15, 12, "Assorted sizes, breathable.");
        Add("BPM-D01", "Digital Blood Pressure Monitor", null, "MediTech", "Diagnostic Devices", Device, 1850.00m, 1300.00m, false, 5, 14, "Upper-arm automatic monitor with memory.");
        Add("THERM-IR", "Infrared Forehead Thermometer", null, "MediTech", "Diagnostic Devices", Device, 950.00m, 640.00m, false, 8, 22, "Non-contact reading in one second.");
        Add("OXI-F1", "Fingertip Pulse Oximeter", null, "MediTech", "Diagnostic Devices", Device, 1200.00m, 800.00m, false, 5, 3, "SpO2 and pulse rate display.");
        Add("WC-STD", "Standard Wheelchair", null, "CareMove", "Mobility Aids", Device, 7800.00m, 5600.00m, false, 2, 6, "Foldable steel frame with footrests.");
        Add("CRUTCH-AL", "Aluminum Crutches (pair)", null, "CareMove", "Mobility Aids", Device, 1450.00m, 980.00m, false, 4, 9, "Adjustable height. Not yet listed.", published: false);

        db.Products.AddRange(catalogue.Select(c => c.Product));

        // Pharmacy products that expire get batches: one already expired, one expiring soon, the rest comfortably ahead.
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(8)).DateTime);
        var batchPlan = new Dictionary<string, (string Lot, int Days, int Quantity)[]>
        {
            ["PCM500"] = [("PCM-2301", -20, 40), ("PCM-2402", 45, 160), ("PCM-2503", 300, 200)],
            ["IBU200"] = [("IBU-1108", 60, 30)],
            ["AMX500"] = [("AMX-0907", 20, 20), ("AMX-1204", 400, 100)],
            ["MULTI30"] = [("MV-5521", 500, 25)],
            ["ALC500"] = [("ALC-7710", 200, 80)],
            ["VITC500"] = [],
        };

        foreach (var (product, stock) in catalogue)
        {
            if (batchPlan.TryGetValue(product.Sku, out var lots))
            {
                if (lots.Sum(l => l.Quantity) != stock)
                    throw new InvalidOperationException($"Demo batches for {product.Sku} must add up to its stock ({stock}).");
                product.TracksExpiry = true;
                foreach (var (lot, days, quantity) in lots)
                {
                    var batch = new StockBatch
                    {
                        ProductId = product.Id, LotNumber = lot, LotKey = StockBatch.KeyOf(lot), ExpiryDate = today.AddDays(days), CreatedAt = now,
                    };
                    db.StockBatches.Add(batch);
                    db.StockMovements.Add(new StockMovement
                    {
                        ProductId = product.Id, QuantityChange = quantity, Reason = StockReason.Received, Note = "Demo opening stock",
                        CreatedBy = "Demo data", CreatedAt = now, BatchId = batch.Id,
                    });
                }
            }
            else if (stock > 0)
            {
                db.StockMovements.Add(new StockMovement
                {
                    ProductId = product.Id, QuantityChange = stock, Reason = StockReason.Received, Note = "Demo opening stock",
                    CreatedBy = "Demo data", CreatedAt = now,
                });
            }
        }

        Product Find(string sku) => catalogue.Single(c => c.Product.Sku == sku).Product;
        InquiryItem Line(string sku, int qty) => new()
        {
            ProductId = Find(sku).Id,
            ProductName = Find(sku).Name,
            Quantity = qty,
            IsPrescriptionOnly = Find(sku).IsPrescriptionOnly,
        };
        db.Inquiries.AddRange(
            new Inquiry
            {
                CustomerName = "Maria Santos", Phone = "0917 123 4567", Email = "maria@example.com",
                Message = "Is the monitor available for pickup today?", Status = InquiryStatus.New,
                CreatedAt = now.AddHours(-3), Items = [Line("BPM-D01", 1), Line("THERM-IR", 1)],
            },
            new Inquiry
            {
                CustomerName = "Juan Dela Cruz", Phone = "0998 765 4321",
                Message = "I have a prescription for this.", Status = InquiryStatus.Contacted,
                CreatedAt = now.AddDays(-1), Items = [Line("AMX500", 2)],
            });

        // Two suppliers, and an order on the way for the products that are low or out of stock.
        Supplier AddSupplier(string name, string contact, string phone, string email)
        {
            var supplier = new Supplier
            {
                Name = name, NameKey = name.ToUpperInvariant(), ContactPerson = contact, Phone = phone, Email = email, CreatedAt = now,
            };
            db.Suppliers.Add(supplier);
            return supplier;
        }
        PurchaseOrderLine OrderLine(string sku, int quantity, int position) => new()
        {
            ProductId = Find(sku).Id, Quantity = quantity, UnitCost = Find(sku).CostPrice, Position = position,
        };
        var pharma = AddSupplier("Metro Pharma Distributors", "Liza Ramos", "0917 555 0101", "orders@metropharma.example.com");
        AddSupplier("CareMove Medical Supply", "Ramon Cruz", "0917 555 0102", "sales@caremove.example.com");
        db.PurchaseOrders.Add(new PurchaseOrder
        {
            SupplierId = pharma.Id, Status = PurchaseOrderStatus.Ordered, ExpectedOn = today.AddDays(5), Notes = "Demo order",
            CreatedBy = "Demo data", CreatedAt = now.AddDays(-2), OrderedAt = now.AddDays(-2),
            Lines = [OrderLine("VITC500", 300, 0), OrderLine("IBU200", 200, 1)],
        });

        await db.SaveChangesAsync();
    }
}
