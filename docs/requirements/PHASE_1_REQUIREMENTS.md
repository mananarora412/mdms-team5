# MDMS — Project Brief - Phase 1

**PHASE 1**

Meter Data Management System

React + TypeScript + JSON Server

Phase 1: Foundation and Navigation

| PHASE 1 RELEASED   | CODE DEADLINE            | PRESENTATION    |
|--------------------|--------------------------|-----------------|
| Fri 20 Nov 2026    | Sun 29 Nov 2026          | Mon 30 Nov 2026 |
| Start this weekend | 11:59 PM, pushed to main | Phase 1 demo    |

## What is inside

- 1.  About the project and how the three user types fit together
- 2.  How the project is delivered in three phases
- 3.  Phase 1: everything you must build, page by page
- 4.  Data and JSON Server
- 5.  Working together on Git
- 6.  Layout references
- 7.  Suggested plan, 8. Presentation and evaluation
- 9.  Phase schedule and presentation dates

## 1. About the project

MDMS is a web application used by an electricity provider to manage smart meter data. Customers can see how much electricity they use and what they owe. The provider can manage meters and customers area by area. Management can monitor everything across all areas.

There are three types of users. Each type has its own sidebar, pages and responsibilities.

| User type  | Who they are                                                                              | What they do                                                                                               |
|------------|-------------------------------------------------------------------------------------------|------------------------------------------------------------------------------------------------------------|
| End-user   | A customer who consumes electricity (for example, one of the hundred customers in a zone) | Views consumption, bills and payments, meter readings and alerts. Manages own profile.                     |
| Zone admin | The person who handles one zone (for example Mangalore) and all customers in it           | Manages meters and customers of that zone. Views zone reports, alerts and settings.                        |
| Enterprise | The top-level admin who handles all zones (Mangalore, Udupi, Surathkal, Mulki and more)   | Manages zones. Views meters, users, alerts and audit logs across every zone. Sets organisation-wide rules. |

``` text
ENTERPRISE (manages all zones)
├── ZONE: Mangalore — Zone Admin
│   └── End users (each has 1 or more meters)
├── ZONE: Udupi — Zone Admin
│   └── End users (each has 1 or more meters)
├── ZONE: Surathkal — Zone Admin
│   └── End users (each has 1 or more meters)
└── ZONE: Mulki — Zone Admin
    └── End users (each has 1 or more meters)
```

*Enterprise \> Zones \> End users. Each level only sees what is below it.*

### Rules of the system

- There is no registration page. Accounts are created by the level above: the Enterprise creates a zone and assigns its admin, and the zone admin adds customers.

- A meter belongs to exactly one customer and exactly one zone. A customer can own more than one meter.

- A customer is shown only under the zone that their meter belongs to. The same meter never appears in two zones.

- Each level can only see its own area: an end-user sees only their data, a zone admin sees only their zone, the Enterprise sees everything.

## 2. How this project is delivered

This project is released in three phases. You will receive each phase only after the presentation of the previous one. Each phase covers all three user types and goes one level deeper than the last. You will not build the end-user part first, then the zone part, then the Enterprise part. Instead, you will touch all three in every phase.

| Phase                    | END-USER           | ZONE               | ENTERPRISE         |
|--------------------------|--------------------|--------------------|--------------------|
| PHASE 1 — Foundation     | Pages & navigation | Pages & navigation | Pages & navigation |
| PHASE 2 — to be released | not yet released   | not yet released   | not yet released   |
| PHASE 3 — to be released | not yet released   | not yet released   | not yet released   |

*Every phase touches all three roles. Phases go deeper; roles are not built one after another.*

This document contains Phase 1 only. The schedule for the later phases is at the end.

### Teamwork

Work as a team of three. By the end of the project, every member should have worked on all three user types. Rotate who owns which area from phase to phase.

## 3. Phase 1: Foundation and Navigation

Goal: a running front-end application in which anyone can open the app and move through every page of all three user types. The pages are built with reusable components and read their data from a JSON Server. The screens look and feel like a real product.

| In Phase 1                                                                      | Not in Phase 1 (comes later)              |
|---------------------------------------------------------------------------------|-------------------------------------------|
| Project setup, folder structure, routing                                        | Real login and password checking          |
| All pages of all three user types                                               | Blocking a user from another user's pages |
| Shared layout (header, sidebar) and reusable components                         | Emails of any kind                        |
| Light and dark theme                                                            | Saving, editing or deleting data          |
| Login, forgot password and reset password screens (screens and form validation) | Maps                                      |
| Utility pages (404, 500, maintenance, access denied, loader)                    | Payments                                  |
| Tables, cards and charts showing data read from JSON Server                     | Automatic alerts and live data            |
| Form screens with validation                                                    | File import and export                    |
| Git teamwork on one repository per team                                         | Language translation                      |
|                                                                                 | Anything not listed in this brief         |

### Important

Phase 1 is read-only: pages fetch data from JSON Server (GET). Forms must look right and validate input, but they do not need to save anything yet. Because there is no real login in this phase, add a small temporary role switcher (for example three links on the login page) to jump straight to the End-user, Zone or Enterprise area.

### 3.1 Project setup and architecture

- Create the project with Vite, React and TypeScript. Follow the MDMS Project Setup Guide and the MDMS GitHub Team Guide.

- Use the feature-based folder structure: auth, end-user, zone and enterprise features, each with components, pages, services and types. Shared code goes into shared (components, layout, routes, theme).

- All routes live in `src/app/routes.tsx` using a data router (`createBrowserRouter` and `RouterProvider`). Use nested layout routes, lazy-loaded pages and an error element.

- One shared Axios instance in `src/services/http.ts`. Every API call is a small typed function inside the right feature's services folder. No Axios calls inside components' JSX.

- TypeScript types for every data shape. Avoid any.

- Use a chart library of your choice (for example Recharts or Chart.js).

### 3.2 Shared layout

- AppLayout with a header and a sidebar, used by all three user types. The sidebar items are generated from a menu configuration for each role. Do not copy the same layout three times.

- Header: product name, notification bell with an unread count (static for now), theme switch (light or dark, must work and be remembered), language selector (screen only, no translation yet) and a profile menu with Profile and Settings and Logout.

- Sidebar: highlights the active page and works on smaller screens (collapsible).

- The Profile and Settings page is opened from the profile menu and is one shared page for all three user types.

| Role       | Sidebar items                                                                                                           |
|------------|-------------------------------------------------------------------------------------------------------------------------|
| End-user   | Dashboard, Bills & Payments, Meter Data, Alerts                                                                         |
| Zone admin | Dashboard, Meter Management, User Management, Reports & Analytics, Alerts, Settings                                     |
| Enterprise | Dashboard, Zone Management, Meter Management, User & Role Management, Reports & Analytics, Alerts, Audit Logs, Settings |

### 3.3 Reusable components

Build these once, type their props, and use them everywhere. Reviewers will check that your pages are built from them.

| Component                                               | Notes                                                                                                                               |
|---------------------------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------|
| StatCard                                                | Value, label, optional hint or link. Used on all dashboards.                                                                        |
| DataTable                                               | Generic: columns configuration, sorting, pagination, search box, loading and empty states, row-action menu, optional row selection. |
| StatusBadge                                             | Active, Deactivated, Pending, Paid, Overdue, Critical, Warning and so on.                                                           |
| ChartCard + TimeRangeToggle                             | Card with title, toggle (Day, Week, Month, Year) and a chart.                                                                       |
| PageHeader                                              | Title, subtitle and action buttons.                                                                                                 |
| Modal and ConfirmDialog                                 | Used for forms and confirmations.                                                                                                   |
| Form fields                                             | Input, Select, Toggle, password field with show and hide, with error messages.                                                      |
| Tabs, Pagination, EmptyState, Loader or Skeleton, Toast | Small building blocks used across pages.                                                                                            |

### 3.4 Authentication screens (screens only)

| Screen          | Route                    | What to build                                                                                                           |
|-----------------|--------------------------|-------------------------------------------------------------------------------------------------------------------------|
| Login           | `/login`                 | Email and password with show and hide, remember-me, link to Forgot password, validation messages. No registration link. |
| Forgot password | `/forgot-password`       | Email field with validation. After 'Send reset link', show a 'Check your email' screen with Resend and Back to Login.   |
| Reset password  | `/reset-password/:token` | New password and confirm password with rules and a match check. Then a 'Password updated' screen that leads to Login.   |

The screens must connect to each other in the order of the real flow. Sending real emails and checking the token comes later.

### 3.5 Utility pages

| Page               | When it appears                                                                         |
|--------------------|-----------------------------------------------------------------------------------------|
| 404 Not found      | Any unknown address (catch-all route).                                                  |
| 500 Server error   | Shown by the router's error element when something breaks.                              |
| Maintenance        | A page you can open at `/maintenance`.                                                  |
| Access denied      | A page you can open at `/access-denied`.                                                |
| Loader (component) | A loader and skeleton shown while pages and data load. This is a component, not a page. |

### 3.6 End-user pages

| Page                        | Route                 | What to build                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                              |
|-----------------------------|-----------------------|----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Dashboard                   | `/user/dashboard`     | Welcome banner: user name, today's date, zone name; on the right the 'last synced' time and the data source (meter number). Four StatCards: current consumption (kWh), this month's bill with due date, outstanding balance, last payment with paid-on date. Consumption overview chart with Day (midnight to midnight, per hour), Week (per day), Month (week 1 to week 5) and Year (per month). Quick actions: Pay bill, View bill history, View detailed usage, Manage notifications. Each navigates to the right page. |
| Bills & Payments            | `/user/bills`         | Heading 'My bills'. Table with month, amount, due date, status (Pending, Paid, Overdue) and an action button (View or Pay). Full history since joining, latest first, paginated. Filter by status. A note: 'All bills are generated on the 1st of every month.'                                                                                                                                                                                                                                                            |
| Bill details                | `/user/bills/:billId` | Summary at the top: billing month, total amount, due date, status. A table of every day of that month: date, reading, consumption, cost. Buttons: Download PDF, Print, Pay now. Print must work; the other two can be visible but inactive.                                                                                                                                                                                                                                                                                |
| Meter Data                  | `/user/meter-data`    | Date range, Day, Week or Month selector. A line chart with two lines, previous and current, and a legend. A table below: date, reading, difference and notes. Decide clearly what belongs here (detailed analysis) and what stays on the dashboard (quick overview).                                                                                                                                                                                                                                                       |
| Alerts & Notifications      | `/user/alerts`        | List of notifications (bill generated, payment due soon, payment received, high consumption, maintenance). Unread items stand out. Filter All or Unread. Empty state.                                                                                                                                                                                                                                                                                                                                                      |
| Profile & Settings (shared) | `/profile`            | Three tabs. Profile: name, email, phone. Security: current, new and confirm password. Notifications: toggles for email and SMS.                                                                                                                                                                                                                                                                                                                                                                                            |

### 3.7 Zone admin pages

| Page                | Route                   | What to build                                                                                                                                                                                                                                   |
|---------------------|-------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Dashboard           | `/zone/dashboard`       | Three StatCards: active meters, average usage (how this month compares with the average), pending alerts. A zone consumption chart with Week and Month. Buttons: Add meter and Generate report (they open the right screens).                   |
| Meter Management    | `/zone/meters`          | Table: meter ID, owner, status, last reading, and a row-action menu (View details, Edit, Activate or Deactivate). Search, status filter, pagination. 'Add meter' opens a form (validation only). No zone column: this admin sees one zone only. |
| Meter details       | `/zone/meters/:meterId` | Meter information (ID, owner, address, status, installed date, tariff category, last reading), a usage chart and a table of recent readings.                                                                                                    |
| User Management     | `/zone/users`           | Table of customers in this zone: ID, name, email, phone, number of meters, status, row actions. Search. 'View' shows the customer and their meters. This page is about the person; Meter Management is about the device. Do not duplicate.      |
| Reports & Analytics | `/zone/reports`         | Trend of energy usage over time (line chart) with a date range and meter filter, and a summary table. A 'Generate report' button.                                                                                                               |
| Alerts              | `/zone/alerts`          | Table of alerts with severity and status filters.                                                                                                                                                                                               |
| Settings            | `/zone/settings`        | Alert-threshold form: high consumption, low consumption, abnormal reading frequency, inactive-meter duration. Notification channel toggles. Loaded from JSON Server.                                                                            |

### 3.8 Enterprise pages

| Page                     | Route                       | What to build                                                                                                                                                                                                             |
|--------------------------|-----------------------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Dashboard                | `/enterprise/dashboard`     | StatCards: total zones, total meters (across all zones), critical alerts. Bar chart: average consumption per zone. A short list of recent critical alerts with a link to Alerts.                                          |
| Zone Management          | `/enterprise/zones`         | Table: zone ID, zone name, assigned admin, total meters, status, row actions (View, Edit, Activate or Deactivate). 'Add zone' opens a form: name, admin, location, pincode, description.                                  |
| Zone details             | `/enterprise/zones/:zoneId` | Zone summary with cards, and tabs for its meters and its users.                                                                                                                                                           |
| Meter Management         | `/enterprise/meters`        | The same table component as the zone's meter page, with an extra zone column and a zone filter. Plus a chart of consumption by zone.                                                                                      |
| User & Role Management   | `/enterprise/users`         | Tabs for Admins and Consumers: ID, name, email, role, zone, status, row actions. A donut chart of active and deactivated users with a year selector. The Enterprise only views users; adding users is done at zone level. |
| Reports & Analytics      | `/enterprise/reports`       | Compare consumption between zones (grouped bar chart) with a period filter.                                                                                                                                               |
| Alerts                   | `/enterprise/alerts`        | Alerts from all zones, with a zone column and filters.                                                                                                                                                                    |
| Audit Logs               | `/enterprise/audit-logs`    | Table: log ID, timestamp, user, action, resource, status. Filters for user, status and date.                                                                                                                              |
| Settings & Configuration | `/enterprise/settings`      | Sections: data retention period, policies and rules (auto-logout timer, audit-log retention), localisation (time zone, default language, currency such as INR), notification defaults. Loaded from JSON Server.           |

## 4. Data and JSON Server

There is no real backend yet, so all data comes from JSON Server (see the Setup Guide). The data must be realistic and consistent. Plan your `db.json` as a team before you build pages, because every page depends on it.

| Collection               | What it holds (you decide the exact fields)                                                                        |
|--------------------------|--------------------------------------------------------------------------------------------------------------------|
| zones                    | Zone ID, name, location, pincode, description, admin, status.                                                      |
| users                    | Enterprise admins, zone admins and customers: role, zone, name, email, phone, status.                              |
| meters                   | Meter ID, owner (user), zone, status, last reading, installed date, tariff category.                               |
| bills and billDays       | Monthly bills per customer (amount, due date, status) and the daily readings and costs inside each bill.           |
| Chart series             | Consumption data for the Day, Week, Month and Year views, for a customer, for a zone and for the whole Enterprise. |
| alerts and notifications | Alerts for zones, and notifications for customers, with severity or type, status, time and read or unread.         |
| auditLogs                | Who did what, to which resource, when, with what result.                                                           |
| settings                 | Zone alert thresholds, and Enterprise policies and localisation.                                                   |

### Minimum amount of data

- At least 4 zones, each with an admin and at least 12 customers. Some customers own more than one meter.

- At least 12 months of bills per customer, with a mix of Paid, Pending and Overdue.

- Daily readings for every month of at least one customer, and hourly readings for at least one day.

- At least 20 alerts, 15 notifications and 30 audit-log entries.

- Writing all of this by hand is not realistic. Generate it with a small script (for example a Node script with a fake-data library) and keep that script in the repository.

### Data rules

Respect the rules from Section 1: one meter has exactly one owner and one zone, a customer can own several meters, and a meter never appears under two zones. Reviewers will check your data for this.

Use the filter, sort and pagination query options supported by the version of JSON Server you installed (check its documentation). Do not load every record into the browser and filter there.

## 5. Working together on Git

- One repository per team (see the GitHub Team Guide). Everyone is a collaborator.

- Never work directly on main. Create a branch for each task, for example feature/zone-meter-table.

- Open a pull request for every branch. At least one teammate must review it before it is merged.

- Commit small and often with clear messages. Your commit history will be looked at: all three members must have commits.

- Pull from main before you start work each day. Resolve conflicts carefully and ask for help early.

## 6. Layout references

These sketches show roughly where things sit on a few pages. They are for understanding only. Your colours, spacing and components are your own design. Build only what Section 3 asks for in Phase 1: buttons or menu items you see here that are not mentioned in this brief belong to later phases.

![login](phase-1-assets/login.png)

*Login: simple centred form with validation, forgot-password link and (temporary) role links.*

![end user dashboard](phase-1-assets/end-user-dashboard.png)

End-user dashboard: welcome banner, four cards, chart with time-range toggle, quick actions.

![end user bills](phase-1-assets/end-user-bills.png)

*End-user bills: table with status badges and View / Pay actions.*

![zone dashboard](phase-1-assets/zone-dashboard.png)

*Zone dashboard: three cards, zone chart, two action buttons.*

![zone meter management](phase-1-assets/zone-meter-management.png)

Zone meter management: table, status badges and row-action menu.

![enterprise dashboard](phase-1-assets/enterprise-dashboard.png)

*Enterprise dashboard: summary cards, average consumption per zone, recent alerts.*

## 7. Suggested plan for Phase 1

| When                  | Focus                                                                                                                                                 |
|-----------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------|
| Sat 21 and Sun 22 Nov | Repository and project setup, folder structure, router skeleton, JSON Server and the data script, AppLayout (header and sidebar) for all three roles. |
| Mon 23 to Wed 25 Nov  | Reusable components (DataTable, StatCard, ChartCard, forms, dialogs), theme switch, authentication screens, utility pages.                            |
| Thu 26 to Sat 28 Nov  | Pages of all three user types using your shared components. Each member leads one user type but helps the others.                                     |
| Sun 29 Nov            | Joining everything on main, bug fixing, responsive check, README with run instructions, rehearse the demo. Final push by 11:59 PM.                    |
| Mon 30 Nov            | Phase 1 presentation.                                                                                                                                 |

Plan around your Cyber Security sessions in the coming week.

## 8. Presentation and evaluation

Each team will demonstrate the running application and answer questions. Plan for a short live demo that walks through login, all three user types and the shared features (theme, navigation, tables and charts). The exact time slot will be announced.

| What is checked             | Looks like                                                                                                       |
|-----------------------------|------------------------------------------------------------------------------------------------------------------|
| Navigation and completeness | Every page of every user type opens, is reachable from the sidebar or a button, and loads data from JSON Server. |
| Code structure              | Feature-based folders, routes in one place, typed services and types, no repeated layout code.                   |
| Reusable components         | Pages are built from shared components such as DataTable and StatCard.                                           |
| Look and feel               | Consistent design, working light and dark theme, sensible loading and empty states, works on smaller screens.    |
| Data quality                | Realistic and consistent data that follows the system rules.                                                     |
| Teamwork on Git             | Branches, pull requests, reviews and commits from all three members.                                             |
| Individual understanding    | Any team member can be asked to explain any part of the code. You must understand everything in your repository. |

## 9. Phase schedule

| Date   | Milestone             |
|--------|-----------------------|
| 20 Nov | Phase 1 released      |
| 29 Nov | Phase 1 code deadline |
| 30 Nov | Presentation 1        |
| 4 Dec  | Presentation 2        |
| 11 Dec | Presentation 3        |

### Phase 1: Foundation and Navigation

Released: Friday 20 November 2026. Work covers the weekend of 21 to 22 November and the whole of the

following week. Details are in this document.

Code deadline: Sunday 29 November 2026, 11:59 PM.

Presentation: Monday 30 November 2026

### Phase 2

This phase will be shared after the Phase 1 presentation.

Presentation: Friday 4 December 2026

### Phase 3

This phase will be shared after the Phase 2 presentation.

Presentation: Friday 11 December 2026

### Remember

Keep your repository clean and well organised. Phase 2 and Phase 3 build directly on top of what you create now.
