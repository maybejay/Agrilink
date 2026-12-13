# AgriLink UI redesign: notes

## What changed (UI only)
- Theme.cs (new): one palette (brand green, neutral surfaces, status-only colors), one type scale (Segoe UI),
  and factories for buttons, inputs, cards, notices, grids and status badges.
- MainForm.cs (rewritten UI layer): collapsible sidebar grouped by area with the active item highlighted;
  top bar with breadcrumb, page title, signed-in user and Log out; per-page toolbar with search, primary /
  secondary / danger buttons; styled grids with sortable headers, right-aligned numbers and status badges;
  empty states; a notification strip for success and error messages; confirmation before destructive actions;
  dashboard summary cards that show only the modules the signed-in role can use.
- Program.cs: login and data-entry dialog restyled, with inline validation and a Cancel button.

## Unchanged
- Db.cs and Services.cs are byte-identical to the originals. Schema, transactions, events, role rules and
  every business check are unchanged. All 28 original SQL statements are still present.

## Behavior changes (intentional)
- Edit on Sales Orders with no row selected used to create a new order. It now asks you to select an order.
- Schedule's "Assign technician" button is hidden for Technicians. It used to appear and then always fail.
- Sales Orders search is now a live search box across all columns, replacing the Search and Show all buttons.
- Errors appear in the notification strip instead of pop-up boxes.
- Users show Active / Inactive, and notifications show Read / Unread, instead of 1 and 0.

## Not done
- No mobile or tablet layout: this is a Windows desktop app, as the RDR specifies.
- No pagination: sample data is small. Sorting and search are in place.
- No icon font: Segoe MDL2 glyph mapping was not verified, so buttons are text-only.

## Manual test checklist (Windows, Visual Studio 2022)
1. Log in as each role (admin, sales01, wh01, po01, bm01, hr01, tech01, cs01). Each sees only its own sidebar items.
2. Sales Orders: Create, Edit (with and without a selection), Submit, Cancel order, Archive. Search filters live.
3. Submit P-001 for 150+ units: the order should stay Pending with nothing reserved.
4. Inventory should show Reorder when available stock is at or below the reorder level, and a Draft purchase request should appear.
5. Dispatch: Confirm dispatch reduces on-hand and reserved stock. Cancel an order and confirm the reservation is released.
6. Leave: File and Approve. Approving should flag affected appointments For Reschedule.
7. Schedule: a manager can assign a technician. Overlapping or leave-blocked assignments should show an error.
8. Log out and back in. Deactivate should block that user from signing in.

## Prototype modules (F-008 to F-011), interactive
- Quality: record an inspection (Pass/Fail per check, expiry date). Accepted only if all checks pass and the item is not expired.
- Maintenance: schedule a Preventive or Corrective task for an asset. Tasks past due show Overdue. Mark completed.
- Transfers: create a request between locations, then Release and Confirm receipt, in that order.
- Reports: live counts from the database plus counts from the prototype data.
- Scope: as the EIS classifies F-008 to F-011, these use sample data only. They do not change stock or write to agrilink.db,
  and their records reset when the app closes. Making them persist, or making a transfer change stock, is a scope change.

## Requirements fixes (PDF audit)
- Purchase Requests: only Procurement can approve or reject (FR-18, BR-09). Warehouse is view-only.
- Passwords must be at least 8 characters (FR-16).
- Quality screen opens for the Quality role (seeded qi01). Reports opens for Management (FR-15, TC-16).
- See PDF_AUDIT.md for the full comparison, including PDF text that needs correcting.
