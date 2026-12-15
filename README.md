# Stadium Management System

ASP.NET Core MVC (.NET 8) + PostgreSQL. It uses the same backend structure as AQUA (Data folder initialisation, Services, permission filters, settings table), with the Stadium functional requirements.

## Run it in Visual Studio

1. Install **Visual Studio 2022** (17.8 or newer) with the *ASP.NET and web development* workload (.NET 8 SDK).
2. Make sure **PostgreSQL** is running on `localhost:5432` with:
   - database **`auca1`** (created automatically if it does not exist)
   - user `postgres`, password `p@ssword2025`
   
   You can change this in `Stadium/appsettings.json` → `ConnectionStrings:DefaultConnection`.
3. Open **`Stadium.sln`**. Visual Studio restores the NuGet packages automatically (`Npgsql.EntityFrameworkCore.PostgreSQL` 8.0.4).
4. Press **F5** (profile `https`, port 7080; or `http`, port 5080).

On first start the app creates its tables and fills them with demo data. Migrations are not needed.

### Shared database `auca1`

All Stadium tables live in their own PostgreSQL schema called **`stadium`** (`stadium."Events"`, `stadium."Bookings"`, …). Other projects in `auca1`, such as AQUA, are never touched. The app never drops the database.

In *Development*, when the Stadium table layout changes (`DbInitializer.SchemaVersion`), only the `stadium` schema is rebuilt. To reset the demo data yourself, run:

```sql
DROP SCHEMA stadium CASCADE;
```

and start the app again.

## Demo accounts (password `Pass@123`)

| Email | Role |
|---|---|
| admin@gmail.com | Administrator |
| staff@gmail.com | Staff (ticket office) |
| staff2@gmail.com | Staff, plus a granted *View reports* permission |
| former.staff@gmail.com | Staff, inactive (cannot sign in) |
| customer@gmail.com | Customer (has bookings) |
| diane@ / olivier@ / grace@ / kevin@gmail.com | Customers |

The demo data contains:
- 8 events: 3 completed, 3 upcoming and published, 1 draft and 1 cancelled.
- Ticket categories for each event.
- Paid, pending, cancelled and expired bookings.

## Structure

```
Stadium/
├─ Controllers/
│  ├─ Data/                AppDbContext.cs, DbInitializer.cs, uploads/ (event images)
│  ├─ AccountController    sign in, register, verify email, MFA, profile/password
│  ├─ HomeController       public home, admin dashboard, customer dashboard
│  ├─ EventsController     public catalogue + event page; admin events & ticket categories
│  ├─ BookingsController   customer booking flow, my bookings; staff bookings, payments
│  ├─ CustomersController  customer records (staff/admin)
│  ├─ StaffController      staff accounts, roles, permission overrides (admin)
│  ├─ ReportsController    sales/booking report, CSV export, audit log
│  ├─ NotificationsController
│  └─ AppManagementController  settings tabs
├─ Models/                 Event, TicketCategory, Booking, User, Notification, ActivityLog, Enums
│  └─ ViewModels/          AccountViewModels, AdminViewModels, EventViewModels
├─ Services/               ActivityLogger, AppHelpers, BookingRules, CurrentUser, EmailSender,
│                          FileStorage, Filters, SettingsService
├─ Views/                  Razor views (public layout for customers, sidebar layout for staff)
└─ wwwroot/                css/site.css, js/site.js, uploads/branding
```

## Roles

| | Administrator | Staff | Customer |
|---|:-:|:-:|:-:|
| Events and ticket categories (create, edit, publish, cancel) | ✓ | view | — |
| Bookings: create at the counter, record payment, cancel | ✓ | ✓ | own only |
| Customers | ✓ | ✓ | — |
| Staff accounts and permissions | ✓ | — | — |
| Reports and CSV export | ✓ | (grantable) | — |
| Settings and audit log | ✓ | — | — |
| Book tickets online | — | — | ✓ |

An administrator can grant or deny single permissions per staff member. Nobody can change their own role, status or permissions.

## Booking rules (assumptions — confirm with your lecturer)

- A new booking is **Pending Payment**. Staff or an administrator mark it **Paid** after receiving cash, mobile money, card or a bank transfer.
- A pending booking **expires after 48 hours**, or when the event starts. Its tickets go back on sale. Expiry is checked automatically at most once per minute while the app is in use.
- **Customers can cancel until 24 hours before the event.** After that, only staff can cancel, and staff must give a reason. Cancelled tickets are released, and the record is kept.
- **No overbooking.** The category row is locked inside a transaction while a booking is saved, so two people can never buy the last ticket.
- **Total = unit price × quantity.** The price is saved on the booking, so later price changes do not alter old bookings.
- **Tickets sold and revenue count Paid bookings only.** Pending bookings are reserved, not revenue.
- **Event rules:**
  - An event with bookings cannot be deleted; cancel it instead.
  - Cancelling an event cancels its bookings and notifies the customers.
  - Ticket quantities cannot go below the number already booked.
  - Allocations cannot exceed capacity.
  - A published event with bookings cannot go back to draft.
- **Demonstration payment.** There is no real payment gateway. Customers get a clearly labelled *Demo payment* button for class demonstrations. Turn it off in Settings → Booking rules.

All the numbers above can be changed in **Settings → Booking rules**.

## Email

Email is off by default. Notifications are still saved in the app (bell icon). In Development, verification and sign-in codes are shown on screen. To send real emails, fill in **Settings → Email** (SMTP, e.g. a Gmail app password) and use *Send test email*.

## Not included (outside the specification or the scope of a student project)

- Seat maps and reserved seat numbers. Tickets are sold by category.
- Real online payments and automatic refunds. Payments are recorded by staff, and refunds are handled at the ticket office.
- Scannable QR / barcode tickets. The pattern on the printed confirmation is decorative; the booking reference is the proof.
- Password reset by email link. Administrators can set a new password on a staff account. Customers change their own password in Account settings, and a customer registered at the ticket office gets a temporary password.
- Multi-language user interface. The language preference is saved but the UI is in English.
