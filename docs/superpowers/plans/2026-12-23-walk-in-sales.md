# Walk-in sales implementation plan

**Spec (binding):** docs/superpowers/specs/2026-12-23-walk-in-sales-design.md

## Global Constraints

- TDD. Follow existing patterns (purchasing is the newest slice). Commit per task with trailer
  `Co-Authored-By: Claude Sonnet 5.6 <noreply@anthropic.com>`. Never push or merge.
- Writes are audited in the same SaveChanges; field errors 400, state conflicts 409 with a full sentence.

## Task 1: back end

Spec sections Data and API, with the permission, migration (`AddWalkInSales`), RBAC route table and API/application tests.
The existing front end must keep working against the new DTO.

## Task 2: front end and docs

Spec sections Screens and Docs: `features/sales` pages (the slice may import only `auth` and shared), routes, menu item
`Sales` after Inquiries (no group), permission key `record_sales` and test role defaults, README, architecture and manual
test docs.
