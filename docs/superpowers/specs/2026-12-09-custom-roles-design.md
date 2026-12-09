# Custom roles: design

> 2026-12-09 update: renaming roles was dropped; custom roles are created and deleted only. A future rename must change a display name only, never the role's key.

Date: 2026-12-09. Status: draft for review. Branch: `feature/custom-roles` (stacked on `feature/reports`, because the Roles tests and matrix already include the `reports` permission).

## 1. Goal

A SuperAdmin can create, rename and delete roles from the Roles screen, tick which modules each role can open, and give those roles to accounts, without a code change or a deploy. Today the role list is fixed in code (`Roles.All`: SuperAdmin, Owner, Staff, Investor); only the modules of the three non-SuperAdmin roles are editable.

## 2. Decisions (made with the owner)

| Question | Decision |
|---|---|
| Which role operations? | Create, rename and delete **custom** roles. The four built-in roles stay built-in. |
| Who can assign a role to an account? | Anyone with the Users module, **limited to roles within their own access**. A SuperAdmin is unrestricted. |
| Deleting a role that still has accounts? | **Refused** until it has none. No automatic reassignment. |
| New table for permissions? | **No.** Permissions are code (`Permissions.All`): a permission only means something because an endpoint checks it. Grants already live in their own table (`RolePermissions`). |
| New table for roles? | **No.** A custom role is an ordinary ASP.NET Identity role (`AspNetRoles`) that is not in the built-in list. **No migration.** |

Revision of an earlier suggestion: linking `RolePermissions` to a role id was dropped. Roles are looked up by name everywhere (the login token's `role` claim, the permission cache, the grants table), so rename and delete update both tables in one transaction instead.

## 3. Built-in and custom roles

- **Built-in** (in code, `Roles`): SuperAdmin, Owner, Staff, Investor. They cannot be renamed or deleted. SuperAdmin stays locked (always every permission, never stored). Owner, Staff and Investor keep today's editable modules and today's special rules (see section 6).
- **Custom**: any other row in `AspNetRoles`. Starts with no modules. Can never hold the SuperAdmin-only modules (`system_config`, `roles`), exactly as for every non-SuperAdmin role today.
- `IdentitySeeder` still creates the missing built-in roles at startup and never touches custom ones. Custom roles and their grants survive restarts.
- Ordering everywhere (matrix, dropdowns): built-ins in code order, then custom roles by name (case-insensitive).

### Role names

- Trimmed. 2 to 40 characters. Letters, digits, spaces and hyphens only.
- Unique ignoring case, across built-in and custom roles (so "staff" and "OWNER" are refused).
- Errors are field errors keyed `name` (HTTP 400): required, length, characters, "A role with this name already exists."

## 4. API

All under `/api/admin/roles`, guarded by `RequirePermission(Permissions.Roles)` (SuperAdmin only, as today).

| Method and path | Body | Result |
|---|---|---|
| `GET /api/admin/roles` | none | Existing matrix response. `RoleDto` gains `builtIn: bool`. Lists built-in then custom roles. |
| `POST /api/admin/roles` | `{ "name": "Cashier" }` | Creates the role with no modules. Returns the matrix (200). 400 on name errors. |
| `PUT /api/admin/roles/{name}` | `{ "name": "Pharmacist" }` | Renames a custom role. Returns the matrix. 404 unknown role. 400 for a built-in role (message "Built-in roles cannot be renamed.") or a bad or duplicate new name. Renaming to the same name is a no-op success. |
| `DELETE /api/admin/roles/{name}` | none | Deletes a custom role and its grants. Returns the matrix. 404 unknown. 400 for a built-in role. **409** when accounts hold it: "N accounts still have this role. Move them first." |
| `PUT /api/admin/roles` | unchanged | Saves modules for one or more roles, all or none. **Change:** the role must exist in the database (built-in or custom) instead of being in `Roles.All`. SuperAdmin remains unchangeable. |
| `GET /api/admin/users/roles` | none | New. Guarded by the Users module. The role names the caller may assign, in display order. |

Rules shared by the write endpoints:

- Each write that changes grants refreshes the permission cache with `IPermissionStore.RefreshAfterWriteAsync`, like the matrix save does.
- Lost races (two administrators creating the same name, or renaming and deleting the same role) return 409 with a "reload and try again" message, like the matrix save does (`DbErrors.IsLostRace`).
- **Rename** moves the role's `AspNetRoles` name and its `RolePermissions.RoleName` rows together: both change or neither does. It then changes the security stamp of every account holding the role, so those people are signed out once. This is required: the login token carries the role **name**, and a token with the old name would silently lose all access.
- **Delete** removes the grants and the role together, only when no account holds it.

## 5. Assigning roles (escalation limit)

Definitions. The caller's *modules* are the permissions their roles hold now (permission cache). A custom role is *within the caller's access* when every module it holds is one of the caller's modules (an empty role always qualifies). A SuperAdmin caller is unrestricted.

- **Assignable roles for a caller** (`GET /api/admin/users/roles`, and the check on create and edit): Staff, Investor, and every custom role within the caller's access. Owner and SuperAdmin are never assignable through the API (as today). The dropdowns in the Add and Edit user dialogs use this list.
- **Creating an account** with a role outside that list is a 400 on field `role`, with the message "That role is not available to you." (an unknown role gets the same message).
- **Managing an account** (edit, deactivate, reset password, unlock): in addition to today's rules (not your own account; SuperAdmin accounts never; Owner accounts only by a SuperAdmin), an account on a **custom** role can be managed only when that role is within the caller's access. Otherwise `canManage` is false and a direct call gets the existing 403 with the reason "That account has more access than you." Without this, someone could reset the password of an account with more access and sign in as it. The account stays visible in the list.
- Staff and Investor accounts stay manageable and assignable by anyone with the Users module, exactly as today. The limit applies to custom roles only, so existing behaviour does not change.
- The check happens when the action is made. Editing a role's modules later does not change existing accounts.

## 6. Unchanged

- SuperAdmin is hidden from non-SuperAdmins and cannot be changed through the API.
- Owner accounts are managed by a SuperAdmin only; the Owner role cannot be given or removed through the Users screen.
- The login token, security-stamp check, permission cache, lockout and every endpoint guard.
- One role per account (the Users screens already work that way).
- A custom role with no modules is allowed: the person signs in and sees nothing.

## 7. Front end

**Roles page** (`features/roles`)

- Toolbar: **Add role** button, opening a dialog with one Name field (errors shown under the field).
- Each **custom** role's column header (and card legend on narrow screens) gets **Rename** and **Delete**. Built-in roles have neither. A "Built-in" badge sits beside the existing "Locked" one.
- **Rename** opens a dialog with the new name and a warning: "Everyone with this role (N accounts) will be signed out once."
- **Delete** opens a confirmation dialog. For a role with accounts it says "N accounts still have this role. Move them first." and the confirm button is disabled; the 409 from the server is shown as well if the count was stale.
- Add, Rename and Delete are disabled while the matrix has unsaved ticks ("Save or discard your changes first."). They apply immediately and drafts are keyed by role name, so mixing them would be confusing.
- After a rename or delete that affects the signed-in user's own role, `refreshUser()` runs, as the matrix save does.
- The matrix already scrolls sideways and becomes cards under 720px, so more roles need no layout work.

**Users page** (`features/users`)

- `Role` (in `features/auth`) and `CreateUserInput.role` become plain strings instead of the fixed four names.
- The Add and Edit dialogs fill the Role dropdown from `GET /api/admin/users/roles` instead of hardcoded Staff and Investor. An account whose current role is not in the list shows it as a fixed label (as the Owner case does today).

## 8. Back end structure

Follow the existing Clean Architecture slices.

- `Application/Rbac`: `CreateRole`, `RenameRole`, `DeleteRole` use cases (same shape as `UpdateRoleMatrix`: validate first, `Result<RolesResponse>`); `GetRoleMatrix` and `UpdateRoleMatrix` read roles from the store instead of `Roles.All`.
- `Application/Abstractions/IIdentityService`: add role operations the use cases need (list role names, create, rename, delete, count users in a role, change the stamp of a role's members). `IdentityService` implements them with `RoleManager` and `UserManager`.
- `Application/Users/UserPolicy`: `AssignableRoles` stops being a constant. It becomes a computation that takes the caller and the role grants. `CanManage` gains the custom-role limit. A single place computes "within the caller's access" so the list, the create check and the manage check agree.
- `Api/Endpoints/RoleEndpoints.cs` gets the three new routes; `UserEndpoints.cs` gets `GET /api/admin/users/roles`.
- `Domain/Auth/Roles`: `All` becomes `BuiltIn` (the same four), plus `IsBuiltIn(name)`. Every caller of `Roles.All` is reviewed.
- No change to `AppDbContext` or migrations.

## 9. Testing

Back end (xUnit with the real-database `ApiFactory`, as for the existing role tests):

- Create: success starts with no modules; blank, short, long, bad characters, duplicate ignoring case, equal to a built-in name; requires the Roles module (Owner gets 403).
- Rename: grants move with the role; accounts on it are signed out (their old token is rejected, a fresh login works with the same modules); built-in, unknown, duplicate and same-name cases; the permission cache reflects the new name at once.
- Delete: success removes the role and grants; 409 with the account count; built-in and unknown cases; cache refreshed.
- Matrix save accepts a custom role; unchanged rules (SuperAdmin immutable, no reserved modules for any other role).
- Assigning: the assignable list per caller (Owner, a Users-holding Staff, SuperAdmin); create and edit refuse a role beyond the caller's modules; an empty role is always assignable; a role at exactly the caller's modules is assignable.
- Managing: `canManage` false and 403 for an account on a role beyond the caller's modules; unchanged for Staff, Investor, Owner and SuperAdmin accounts.
- Existing assertions about the role count, the order and the "no create or delete" statement are updated.

Front end (Vitest, `mockApi`):

- Roles page: Add dialog (success, name error), Rename, Delete (confirmation, disabled with accounts, 409 message), disabled while the matrix is dirty, built-in roles show no actions, narrow-screen cards.
- Users dialogs: the dropdown follows the API list, including a custom role.

Manual: new cases appended to the manual test plan (CR1 to CR8: create, edit modules, assign, sign in as the custom role, rename with a live session, delete refused, delete succeeds, the escalation limit).

## 10. Docs

README (Roles section: custom roles, the escalation limit, the rename sign-out), the manual test plan, and `docs/architecture/backend.md` and `frontend.md`.

## 11. Out of scope

- Splitting a module into view and manage permissions.
- Several roles per account.
- Role descriptions or colours (this is the point where a dedicated `Role` table would start to pay off).
- Reassigning accounts when deleting a role.
- Renaming or deleting Owner, Staff or Investor.

## 12. Risks and open items

- **Rename sign-out is a visible side effect.** People on the renamed role are signed out once. The rename dialog warns about it.
- **Cache and token coupling.** Everything keys on the role name, so rename and delete must keep the grants table, the Identity role and the cache in step; the tests above cover each.
- **Many roles.** The matrix gets wider with each role. Acceptable for a shop with a handful of roles; a different layout would be needed at dozens.
