# Senior/PWD Discount and Sales Slip Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Give the statutory senior/PWD discount on any sale, keep the claimant's record, and print a sales slip.

**Architecture:** Amounts are computed server-side by one pure function and stored per sale line, so history never changes.
The client shows the same sum as a preview. Two tasks: the API, then the screens and docs.

**Tech Stack:** ASP.NET Core .NET 10 (Domain/Application/Infrastructure/Api), EF Core + PostgreSQL, React 19 + TypeScript + Vite, xUnit, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-24-senior-pwd-discount-design.md` — binding. It holds every field name, limit,
message and screen sentence; use them verbatim.

## Global Constraints

- `base = VAT-registered ? gross/1.12 : gross`; `discount = base x 0.20`; each rounded to 2 decimals, away from zero, per line.
- `store_vat_registered`: 0 = unanswered (discount rejected), 1 = VAT-registered, 2 = not.
- The ID number never enters the audit log, the sales list response or search.
- Sale recording logic is shared (`SaleWriter`), not copied between `RecordSale` and `RecordWalkInSale`.
- Follow existing patterns: vertical slices and `eslint.config.js` edges, `notify` for toasts, `FilterBar`/`SortableHeader`,
  44px targets, no sideways scroll at 375px. Keep `docs/architecture/*`, README and `docs/testing` current.
- Commit at the end of each task. Trailer: `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`. Never push or merge.
- The dev API may be running and lock `backend` build output: build and test a copy of `backend/` outside the repo
  (keep `MedicalDepot.slnx` above the output), with `-- xUnit.ParallelizeTestCollections=false`. Never stop a server you did not start.

---

### Task 1: Back end

**Files:**
- Create: `backend/src/MedicalDepot.Domain/Sales/SeniorPwdDiscount.cs`, one EF migration `AddSeniorPwdDiscount`, a store-info query in `Application/Sales`, `backend/tests/MedicalDepot.Api.Tests/SeniorPwdDiscountTests.cs`, unit tests for the sum in `MedicalDepot.Application.Tests`
- Modify: `Product.cs` and product create/edit/read/audit, `Sale.cs`, `SettingDefinitions.cs` (+ `SettingKind.Text`, seeder, update/create rules), `SaleWriter.cs`, `RecordSale.cs`, `RecordWalkInSale.cs`, `SaleDto.cs`, `GetSaleDraft.cs`, `ListSaleProductOptions.cs`, `ListSales.cs`, `GetSalesSummary.cs`, sales and inquiry endpoints, demo seeder if it creates products

**Interfaces (Produces — Task 2 relies on these JSON names):**
- Request, on `POST /api/admin/sales` and `POST /api/admin/inquiries/{id}/sale`: `discount?: { type: "Senior"|"Pwd", name, idNumber }`, `invoiceNumber?`
- `GET /api/admin/sales/store-info` → `{ storeName, storeAddress, storeTin, vatRegistered: boolean|null }`
- Product options and draft items: `discountEligible`; draft items also `currentPrice` if `unitPrice` is not already the current price
- Sale DTO: `discountType`, `discountName`, `discountIdNumber`, `invoiceNumber`, `vatRemoved`, `discountAmount`; lines: `vatRemoved`, `discountAmount`, `lineTotal` (net); `total` (net)
- `GET /api/admin/sales?discount=senior|pwd|any`; items gain `discountType`
- Products: `seniorPwdDiscount`

- [ ] **Step 1: Write failing unit tests for the sum**

```csharp
[Theory]
[InlineData(1, 112.00, true, 12.00, 20.00, 80.00)]
[InlineData(1, 112.00, false, 0.00, 22.40, 89.60)]
[InlineData(3, 9.99, true, 3.21, 5.35, 21.41)]
[InlineData(1, 0.00, true, 0.00, 0.00, 0.00)]
public void Line(int quantity, double unitPrice, bool vat, double vatRemoved, double discount, double net)
{
    var result = SeniorPwdDiscount.Apply(quantity * (decimal)unitPrice, vat);
    Assert.Equal((decimal)vatRemoved, result.VatRemoved);
    Assert.Equal((decimal)discount, result.Discount);
    Assert.Equal((decimal)net, result.Net);
}
```

- [ ] **Step 2: Run them; expect a compile failure.**
- [ ] **Step 3: Implement**

```csharp
namespace MedicalDepot.Domain.Sales;

public enum DiscountType { Senior = 1, Pwd = 2 }

public readonly record struct DiscountedAmount(decimal VatRemoved, decimal Discount, decimal Net);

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
```

- [ ] **Step 4: Run; expect pass.**
- [ ] **Step 5: API tests first, then the rest.** Cover every bullet of the spec's "Docs and tests" API list, plus: each
  discount error key, `invoiceNumber` length, name and ID length, list filter values, today-only visibility unchanged,
  `store-info` permissions, `Text` setting accepts empty and rejects over 200 characters. Implement until they pass. The
  migration sets `SeniorPwdDiscount = true` where the product type is `Pharmacy` and adds the all-or-none check constraint.
- [ ] **Step 6: Run the whole back-end suite, then commit** `feat(api): senior/PWD discount on sales and store details`.

---

### Task 2: Screens and docs

**Files:**
- Create: in `frontend/src/features/sales/`: the discount fields (select, name, ID) and preview-sum module shared by `NewSalePage` and `MarkSoldModal`, the slip component and its print styles, tests beside each
- Modify: `features/sales` pages, modals, `api.ts`, `types.ts`; `features/products` form and types; `features/settings` if `Text` values need a different input; test fixtures; docs

**Interfaces:**
- Consumes: the JSON names in Task 1.
- Preview sum (same results as the server, computed in centavos to avoid float drift):

```ts
export function applyDiscount(gross: number, vatRegistered: boolean) {
  const grossC = Math.round(gross * 100)
  const baseC = vatRegistered ? Math.round((grossC * 100) / 112) : grossC
  const discountC = Math.round((baseC * 20) / 100)
  return { vatRemoved: (grossC - baseC) / 100, discount: discountC / 100, net: (baseC - discountC) / 100 }
}
```

- [ ] **Step 1: Failing tests** for `applyDiscount` (the four cases of Task 1), then implement.
- [ ] **Step 2: Failing tests, then code, per screen in the spec's "Screens" section:** product checkbox (default follows type on a new product); New sale; Mark as sold; sale details; sales list filter and badge; slip. A resend of a discounted sale must still be recognised as the same sale by `NewSalePage`'s success check. The slip is printed with `window.print()` and `@media print` rules that hide everything else.
- [ ] **Step 3: Docs:** README, `docs/architecture`, manual test cases (including: set the VAT answer first).
- [ ] **Step 4:** `npx vitest run`, `npx tsc -b`, `npm run lint`, `npm run build`; commit `feat(admin): senior/PWD discount and sales slip`.
