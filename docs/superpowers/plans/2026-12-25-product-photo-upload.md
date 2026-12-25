# Product Photo Upload Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task by task.

**Goal:** Staff upload one photo per product; the shop shows it in place of the drawing.

**Architecture:** A `ProductPhotos` table holds the bytes; `Products.PhotoUpdatedAt` says whether there is one and versions its address. The browser shrinks the picture and sends it as the request body.

**Tech Stack:** ASP.NET Core .NET 10, EF Core + PostgreSQL, React 19 + TypeScript, TanStack Query, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-25-product-photo-upload-design.md`. Read it with the task.

## Global Constraints

- One photo per product. Accepted: JPEG, PNG, WebP, decided from the first bytes. At most 1 MB (1,048,576 bytes).
- Public address: `/api/catalog/products/{id}/photo?v=<PhotoUpdatedAt ticks>`, served with `Cache-Control: public, max-age=31536000, immutable` and `X-Content-Type-Options: nosniff`.
- Upload and removal need `products` and write one audit entry each, without the image.
- No new NuGet or npm package.
- Branch `feature/product-image-upload`; one commit per task, trailer `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`. Never push or merge.
- TDD: failing test first.
- Run filtered tests while working. The full `dotnet test` can time out on this machine; run it once at the end with `-- xUnit.MaxParallelThreads=2`.

---

### Task 1: API and migration

**Files:**
- Create: `backend/src/MedicalDepot.Domain/Catalog/ProductPhoto.cs`; `backend/src/MedicalDepot.Application/Catalog/PhotoAddress.cs`, `PhotoFormat.cs`, `SetProductPhoto.cs`, `RemoveProductPhoto.cs`, `GetProductPhoto.cs`; a migration `AddProductPhotos`
- Modify: `Product.cs` (`DateTimeOffset? PhotoUpdatedAt`), `AppDbContext.cs`, `IAppDbContext.cs`, `DependencyInjection.cs`, `ProductRules.cs`, `UpdateProduct.cs`, `CatalogProductDto.cs`, `AdminProductDto.cs` (and any other projection of `ImageUrl`), `AdminCatalogEndpoints.cs`, `PublicCatalogEndpoints.cs`
- Test: `backend/tests/MedicalDepot.Api.Tests/ProductPhotoTests.cs`; update tests that pass `ImageUrl` in a `ProductRequest`, the route table in `RbacTests.cs`, and `AuditWriteRouteGuardTests.cs` if it lists routes

**Produces:** `PUT` / `DELETE /api/admin/products/{id}/photo` (both return `AdminProductDto`), `GET /api/catalog/products/{id}/photo`; `imageUrl` in every DTO as described below.

- [ ] **Step 1: Entity and mapping**

```csharp
namespace MedicalDepot.Domain.Catalog;

/// <summary>A product's photo, apart from the product so that lists never load it.</summary>
public class ProductPhoto
{
    public Guid ProductId { get; set; }
    public byte[] Content { get; set; } = [];
    public string ContentType { get; set; } = "";
}
```
In `AppDbContext`: `DbSet<ProductPhoto> ProductPhotos`; key `ProductId`; `ContentType` max length 20, required; one-to-one with `Product` with cascade delete and no navigation on `Product`. Add the set to `IAppDbContext`.

- [ ] **Step 2: Failing tests** in `ProductPhotoTests.cs` (small real byte headers are enough: JPEG `FF D8 FF`, PNG `89 50 4E 47 0D 0A 1A 0A`, WebP `RIFF....WEBP`):
  - Upload of each type answers 200 with `imageUrl` = `/api/catalog/products/{id}/photo?v=<digits>`; the public GET returns the same bytes, the detected content type (even when the request declared another) and both headers, anonymously.
  - Text bytes declared `image/jpeg`, an empty body and 1,048,577 bytes are each a 400 keyed `photo` and store nothing; exactly 1,048,576 bytes is accepted.
  - A second upload replaces the bytes and changes `v`.
  - DELETE clears the photo and an old `ImageUrl` (set straight in the database); `imageUrl` is null; GET is 404; deleting again is 200 and writes no second audit entry.
  - Unknown product id: 404 for PUT, DELETE and GET. Deleting a product row removes its photo row.
  - 401 anonymous and 403 without `products` for PUT and DELETE.
  - Public catalog list, public product and admin list return the photo address; a product with only an old link returns the link; with neither, null.
  - Editing a product leaves `PhotoUpdatedAt` and an old `ImageUrl` unchanged.
  - One audit entry each, area Products, actions `product.photo_uploaded` ("Added a photo to {name}", or "Replaced the photo of {name}") and `product.photo_removed` ("Removed the photo of {name}").

- [ ] **Step 3: Run** `dotnet test tests/MedicalDepot.Api.Tests --filter ProductPhotoTests` from `backend/`. Expected: FAIL.

- [ ] **Step 4: Implement**

```csharp
namespace MedicalDepot.Application.Catalog;

public static class PhotoAddress
{
    /// <summary>What a DTO's <c>imageUrl</c> is: the uploaded photo, else the old link, else nothing.</summary>
    public static string? For(Guid productId, DateTimeOffset? photoUpdatedAt, string? link) =>
        photoUpdatedAt is { } at ? $"/api/catalog/products/{productId}/photo?v={at.UtcTicks}" : link;
}

public static class PhotoFormat
{
    public const int MaxBytes = 1_048_576;

    /// <summary>The content type the first bytes say, or null for anything else.</summary>
    public static string? Detect(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "image/png"
        : bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8) ? "image/webp"
        : null;
}
```
Call `PhotoAddress.For` in the final `Select` of the public and admin projections (EF runs it in memory there; check no query sorts or filters on the projected `ImageUrl`).

The endpoint reads at most `MaxBytes + 1` bytes from `HttpRequest.Body` (refuse at once when `Content-Length` is larger) and hands the array to `SetProductPhoto`, which validates, upserts the row, sets `PhotoUpdatedAt` and `UpdatedAt` from `TimeProvider`, records the audit entry and returns `AdminProjection.LoadAsync`. Use `db.LockProductAsync` inside a transaction so two uploads at once cannot both insert. `RemoveProductPhoto` deletes the row and clears `PhotoUpdatedAt` and `ImageUrl`; with neither present it returns the product unchanged.

Remove `ImageUrl` from `ProductRequest`, its validation, `Apply`, and `UpdateProduct`'s `Fields` and `Diff`.

The public route sets the two headers and returns `Results.Bytes(content, contentType)`.

- [ ] **Step 5:** `dotnet ef migrations add AddProductPhotos` (project and startup-project as the earlier migrations; `dotnet tool restore` first if needed). Check it only adds the table and the column.
- [ ] **Step 6: Run** the filtered tests for ProductPhoto, AdminCatalog, AuditCatalog, Rbac, AuditWriteRoute, TracksExpiry, SaleBatch, BatchAudit, PublicCatalog, plus the Application and Architecture projects. Expected: PASS.
- [ ] **Step 7: Commit** `feat(api): product photo upload`.

---

### Task 2: The photo section

**Files:**
- Create in `frontend/src/features/products/`: `PhotoSection.tsx`, `shrinkPhoto.ts`, `PhotoSection.test.tsx`, `shrinkPhoto.test.ts`
- Modify: `frontend/src/shared/api/client.ts` (a `Blob` body is sent as it is, with its own type), `products/api.ts`, `products/types.ts` (drop `imageUrl` from `ProductInput` only), `ProductFormPage.tsx` (and its test), `catalog/index.ts` (export `ProductImage`), `eslint.config.js` (`products: ['catalog']` only if it makes no cycle; `catalog` -> `inquiry-cart`, so it does not), `global.css`, `docs/architecture/frontend.md`, `docs/architecture/backend.md`, `docs/testing/phase1-manual-test-plan.md`

**Consumes:** Task 1's routes.

**Produces:** `shrinkPhoto(file: File): Promise<Blob>`, throwing `UnreadablePhoto`; `productsApi.uploadPhoto(id, blob)`, `productsApi.removePhoto(id)`.

- [ ] **Step 1: Failing tests.**
  - `shrinkPhoto` (stub `createImageBitmap` and the canvas): 4000x3000 draws at 1200x900; 800x600 stays; fills white before drawing; asks `image/jpeg` at 0.85; while the result is over 1,048,576 bytes it retries at 0.75, 0.65, 0.55; a rejected `createImageBitmap` throws `UnreadablePhoto`.
  - `PhotoSection` (mock `./shrinkPhoto`): new product shows "Save the product before adding a photo."; without a photo the drawing and **Choose photo**, no **Remove**; with one, **Replace photo** and **Remove**; picking a file PUTs the shrunk blob and shows "Photo saved."; the buttons are disabled and read "Uploading…" meanwhile; unreadable file shows "This picture cannot be opened here. Use a JPEG or PNG." and sends nothing; **Remove** asks first, then DELETEs and shows "Photo removed."; a failed request shows an error message; picking the same file twice uploads twice.
  - The form has no Image URL box, sends no `imageUrl`, and typed unsaved fields survive an upload.

- [ ] **Step 2: Run** `npx vitest run src/features/products` from `frontend/`. Expected: FAIL.

- [ ] **Step 3: Implement.**

```ts
export class UnreadablePhoto extends Error {}

const MAX_SIDE = 1200
const MAX_BYTES = 1_048_576

/** The picture at most 1200px on its long side, on white, as a JPEG under 1 MB. Redrawing drops the file's metadata. */
export async function shrinkPhoto(file: File): Promise<Blob> {
  const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' }).catch(() => {
    throw new UnreadablePhoto()
  })
  const scale = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height))
  const canvas = document.createElement('canvas')
  canvas.width = Math.round(bitmap.width * scale)
  canvas.height = Math.round(bitmap.height * scale)
  const context = canvas.getContext('2d')
  if (!context) throw new UnreadablePhoto()
  context.fillStyle = '#fff'
  context.fillRect(0, 0, canvas.width, canvas.height)
  context.drawImage(bitmap, 0, 0, canvas.width, canvas.height)
  bitmap.close()
  for (const quality of [0.85, 0.75, 0.65, 0.55]) {
    const blob = await new Promise<Blob | null>((done) => canvas.toBlob(done, 'image/jpeg', quality))
    if (blob && blob.size <= MAX_BYTES) return blob
  }
  throw new UnreadablePhoto()
}
```
`PhotoSection` is a card headed `Photo` above the form's fields area (outside the `<form>`, so nothing submits it), showing `ProductImage` at about 12rem, a visually hidden `<input type="file" accept="image/*">` driven by the button (reset its value after each pick), and the app's usual confirm dialog for removal (`Modal`). It reads the current product from the page's query and, on success, invalidates `['admin']` and `['catalog']` without resetting the form's values. Messages use `notify`.

- [ ] **Step 4: Docs.** Architecture: the table, the three routes, the new files and any new slice edge. Manual test plan: upload from a computer and a phone, portrait photo upright, shop card and product page, replace, remove, a HEIC or text file, and that an old link still shows until replaced.
- [ ] **Step 5: Run** `npx vitest run --maxWorkers=3`, `npx tsc -b`, `npm run lint`, `npm run build`. Expected: pass (3 older lint warnings).
- [ ] **Step 6: Commit** `feat(admin): upload a product photo`.
