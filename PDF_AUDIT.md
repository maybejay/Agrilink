# Audit: Requirements PDF vs. AgriLink code

Checked each requirement, business rule, event, data table, role, and test case in the PDF against the source code.

## A. Fixed in the code (this round)
| PDF item | Problem found | Fix |
|---|---|---|
| FR-18, BR-09, TC-18, Table 12 | Warehouse users had Approve and Reject buttons on Purchase Requests. | Only the Procurement role gets the buttons, and `Decide` also refuses anyone else. Warehouse is view-only. |
| FR-16, TC-17 | Passwords of any length were accepted. | Passwords under 8 characters are rejected. Existing accounts are not affected. |
| FR-15, TC-16, Table 12 | No Quality Inspector account, and Management could not open reports. | Quality screen opens for the Quality role. Management can open Reports. A `qi01` Quality account is seeded. |

Seeded accounts only apply to a new database. For an existing `agrilink.db`, delete the file to reseed, or have an admin add `qi01` (role Quality) through Users > Add.

## B. Verified accurate
- Events EV-01, EV-02, EV-03, and their handlers (OnOrderSubmitted, OnReorderLevelReached, OnLeaveApproved) exist and do what Table 8 says.
- Available = on-hand − reserved (BR-01). Full reservation or Pending (BR-02, FR-06, FR-07).
- Reorder check and draft request quantity = target − available (BR-03, BR-04, FR-08).
- Cancel releases reservation; cancelled orders archive, not delete (BR-06, FR-09).
- Dispatch reduces on-hand and reserved (BR-07, FR-10).
- Technician blocked during approved leave or overlapping appointment (BR-05, FR-12).
- Leave approval flags Scheduled appointments For Reschedule and notifies the Manager (FR-13).
- Time-in once per day (FR-11).
- Passwords are salted PBKDF2 hashes (BR-08, FR-17). Deactivated accounts cannot log in (FR-20).
- Transactions are used for stock updates (NFR-04).
- Role-based menus and the dashboard notification list, with mark as read (FR-03, FR-19).

## C. Inaccurate in the PDF (correct the document; the system is right)
| Where | PDF says | System actually does |
|---|---|---|
| TC-01 step 3 | Login as deactivated temp01 shows "Account is inactive". | Shows "Invalid username or password". This is intentional so the message does not reveal whether an account exists. |
| TC-05 | "customer required; quantity must be greater than zero". | "All fields are required." and "Enter a positive whole number." |
| TC-01 | Role "Sales Representative". | Role is "Sales". |
| TC-01 steps 1-2 | sales01 is created in the test, and the test then expects a duplicate. | sales01 is already seeded by the system, so step 1 fails with "Username already exists." Remove sales01 from the seed, or from the PDF. |
| Table 23 accounts | admin01, wh01, proc01, mgr01, hr01, tech01, cs01, qi01 | admin, wh01, po01, bm01, hr01, tech01, tech02, cs01, sales01, qi01 (qi01 added this round). |
| TC-14, Table 23 | Technicians T-001, T-002, T-003 | Usernames tech01, tech02. There is no T-003. |
| TC-19 | User proc01 | User po01. |
| Table 23 product | PRD-001 "Sample Vegetable Seeds 1 kg", warehouse WH-01 | P-001 "Complete Fertilizer 50kg". No warehouse field. |
| Table 23 / TC-04 | Customer C-001 exists | Customers are free text. Nothing checks a customer record. |
| 1.12 and D-01 | "An approved request does not prevent a new Draft request." (Defect D-01 is Open.) | Wrong. The procurement handler skips creating a request when a Draft OR Approved request already exists for the product. Close D-01. Only "an approved request does not add stock" (D-02) is still true. |
| 1.6 BR-03 | "same product and warehouse" | Single warehouse, so the check is by product only. |
| Table 6 | Database: SQL Server Express | SQLite (Microsoft.Data.Sqlite). Say so in the report. |
| Table 10 | Tables Employees, Customers, Warehouses, separate Inventory and Notifications; fields such as UserID, FullName, IsActive, StartDate, EndDate | Actual tables: users, products, orders, requests, attendance, leaves, services, appts, notes. Names and fields differ. |
| 1.11 | Role names Sales Representative, Warehouse Personnel, Branch Manager, etc. | Internal role names are Sales, Warehouse, Manager, etc. Use the system names in the report or rename the system. |

## D. Gaps: the PDF requires it, the system does not fully do it
- **FR-14 warranty details:** only a receipt number is stored. There are no warranty status or coverage fields.
- **FR-11 attendance status update:** only "Present" is recorded. There is no path to change it.
- **Data model (Table 10):** customers, employees, and warehouses have no records. Stock is one location, so the PDF's Inventory (ProductID, WarehouseID) is not implemented. Each order is single-product from one place, as the constraints say, so this is a design simplification to state, not a bug.
- **NFR-01 Data Privacy Act 2012:** no evidence in the code. Claim only what you implement.
- **NFR-02 performance (3 seconds):** not measured.

## E. Test results (Part 3) cannot be submitted as written
Table 24 records all 19 tests as Pass with specific observed outputs. These results were not produced by running the system here, so I cannot confirm them. Several recorded outputs do not match the code: TC-01 inactive message, TC-05 wording, TC-01 role name, the TC-16 Quality Inspector step, TC-17 (abc12 would have been accepted before this round), and TC-18 (wh01 had approve buttons before this round). Rerun all 19 tests on the corrected build, record the actual output, and fill in the date and build version. Then Table 25 and D-01 need updating.
