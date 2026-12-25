# Product photo upload: design

Date: 2026-12-25. Status: awaiting review. Roadmap phase 2.

## Goal

Let staff give a product a real photo from a phone or computer, shown in the shop in place of the placeholder drawing.

## Decisions

| # | Decision |
|---|----------|
| 1 | Photos are stored in PostgreSQL, in their own table, so product lists never load image data. |
| 2 | One photo per product. |
| 3 | Upload replaces the **Image URL** box. An existing link keeps showing until a photo is uploaded over it or the photo is removed. |
| 4 | The browser shrinks the picture before uploading. The server does not resize and needs no image library. |

## Data

- New table `ProductPhotos`: `ProductId` (primary key and foreign key, deleted with the product), `Content` (bytes),
  `ContentType`.
- `Products` gets `PhotoUpdatedAt` (nullable time), set on upload and cleared on removal. It says whether there is a photo
  without reading the other table, and versions the address.
- One migration. `Products.ImageUrl` stays for existing links.

Every place that returns `imageUrl` today (public catalog and admin product) returns:

1. `/api/catalog/products/{id}/photo?v=<PhotoUpdatedAt as ticks>` when there is a photo;
2. otherwise the stored `ImageUrl`;
3. otherwise null, and the drawing shows as now.

The front end's `ProductImage` needs no change: it already shows `imageUrl` and falls back to the drawing if it fails.

## API

| Route | Access | Behaviour |
|---|---|---|
| `PUT /api/admin/products/{id}/photo` | `products` | The request body is the image itself. Stores or replaces the photo and returns the product. |
| `DELETE /api/admin/products/{id}/photo` | `products` | Removes the photo **and** any old link, and returns the product. |
| `GET /api/catalog/products/{id}/photo` | anyone | The stored bytes with their type. 404 when there is none. |

- **Accepted:** JPEG, PNG or WebP, decided from the file's first bytes, never from its name or declared type. Anything
  else is a 400 on `photo`.
- **Size:** at most 1 MB. A larger body is refused without being read into memory.
- **Caching:** the versioned address is served with `Cache-Control: public, max-age=31536000, immutable` (without `?v=`, `no-cache`), plus
  `X-Content-Type-Options: nosniff`.
- The public route is not covered by the inquiry or sign-in rate limits.
- Upload and removal each write one audit entry, without the image.
- Saving the product form no longer takes or changes `imageUrl`.

## Screens

The product edit page gets a **Photo** section: a preview (the photo, or the drawing), **Choose photo** (**Replace photo**
once there is one) and **Remove**.

- The photo saves as soon as it is picked, separately from the form's **Save**. Unsaved form fields are left as they are.
- Choosing uses the normal file picker (`accept="image/*"`), which on a phone also offers the camera.
- **Remove** asks first.
- A new product shows "Save the product before adding a photo."
- While uploading the buttons are disabled and say so. Success and failure show as messages, as elsewhere.
- The **Image URL** box is removed.

## Shrinking in the browser

The picture is drawn to a canvas at its own shape, at most 1,200 pixels on the long side (never enlarged), on a white
background, and saved as JPEG at quality 0.85. If the result is still over 1 MB, quality drops until it fits.

Redrawing also removes the file's metadata, including where it was taken. The camera's rotation is applied first, so
portrait photos stay upright.

A file the browser cannot open (for example HEIC outside Safari) shows: "This picture cannot be opened here. Use a JPEG or
PNG." Nothing is uploaded.

## Limits

- Anyone with a photo's address can view it, including a hidden product's. The address contains the product's random id.
  Do not upload anything private.
- Photos make the database and its backups larger: up to 1 MB per product, usually far less.

## Testing

- **API:** each accepted type; a text file named `.jpg` refused; empty and oversized bodies; replace changes the version;
  remove clears photo and link; deleting the product removes the photo; 401 and 403; the public route's bytes, type,
  headers and 404; editing a product leaves its photo and old link alone; audit entries.
- **Front end:** the section's states; the file is shrunk before sending (canvas faked in tests); unreadable file
  message; remove confirmation; no Image URL box.
- **By hand:** a large portrait phone photo stays upright and is small; the shop card and product page show it; a phone
  offers the camera.

## Not included

Several photos, cropping or rotating in the app, thumbnails, category pictures, server-side resizing, cloud storage.
