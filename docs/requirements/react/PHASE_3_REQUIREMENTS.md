**FINAL PHASE**

# MDMS

## Project Brief - Phase 3 (Final)

Meter Data Management System

Builds on your Phase 1 and Phase 2 application

Phase 3: Depth and Integration

| PHASE 3 RELEASED | CODE DEADLINE | FINAL PRESENTATION |
| --- | --- | --- |
| **Fri 4 Dec 2026** | **Thu 10 Dec 2026** | **Fri 11 Dec 2026** |
| After the Phase 2 demo | 11:59 PM, pushed to main | Phase 3 demo |

## What is inside

- 1. From Phase 2 to Phase 3
- 2. Goal, levels and what is not included
- 3. Requirements, area by area
- 4. The official tariff
- 5. Changes to your data and scripts
- 6. Layout references
- 7. Suggested plan
- 8. Final presentation and evaluation
- 9. Phase schedule

## 1. From Phase 2 to Phase 3

In Phase 2 your application learned to behave: people log in, each role sees its own area, data is saved under the rules, and emails are sent. In Phase 3 the application has to be real. Money must be calculated correctly and paid. Meter readings keep arriving. Alerts appear by themselves, without anyone clicking anything. And the whole project must be tested, fast and delivered properly.

|  | END-USER | ZONE | ENTERPRISE |
| --- | --- | --- | --- |
| **PHASE 1** — Foundation | Pages & navigation | Pages & navigation | Pages & navigation |
| **PHASE 2** — Behaviour and access | Access & behaviour | Access & behaviour | Access & behaviour |
| **PHASE 3** — Depth and integration | Depth & integration | Depth & integration | Depth & integration |

Every phase touches all three roles. Phases go deeper; roles are not built one after another.

|  | Phase 2 (done) | Phase 3 (now) |
| --- | --- | --- |
| Bills | Shown from stored values | Calculated from readings and a tariff, generated every month |
| Payment | Pay button only | Full payment flow, receipt and history |
| Readings | Stored in advance | New readings keep arriving; the screens update by themselves |
| Alerts | Seeded or created by actions | Created automatically when readings cross your thresholds |
| Audit and policies | Basic entries | Every important action recorded; Enterprise rules enforced |
| Quality | Works on your machine | Tested, responsive, fast, documented and deployed |

Work on top of your Phase 2 code. If something from Phase 2 is unfinished, fix it first: Phase 3 depends on login, saving data and calculated charts.

## 2. Goal, levels and what is not included

Goal: follow one customer's month from end to end, and have the application handle every step correctly: readings arrive, an alert is raised when needed, the bill is generated, the customer pays, and everything is recorded.

| Level | Meaning |
| --- | --- |
| Core | Required. The final presentation is judged on these. |
| Extra | Optional challenges for teams that finish Core. Only start them when Core works. |

**Remember**

This is the final phase, so there is no later phase to fix things in. Quality matters as much as features: a smaller application that is correct, tested and well explained will score better than a bigger one that breaks during the demo.

## 3. Requirements, area by area

### 3.1 Billing engine

| Requirement | Level |
| --- | --- |
| **Calculate bills.** Write one pure function, for example calculateBill(units, tariff), that applies the official tariff (Section 4). It returns the energy charge, fixed charge, tax and total. Use it everywhere a bill amount or a day cost appears. | Core |
| **Generate bills.** On the 1st of every month a bill is created for every active meter, from that month's readings, with a due date. Because you cannot wait for the 1st, provide an Enterprise action (and a script) that generates the bills for a chosen month, so it can be shown in the demo. Running it twice for the same month must not create duplicates. | Core |
| **Bill status.** Pending until paid. A bill that is not paid by its due date becomes Overdue and gets the late fee. Paid when payment succeeds. | Core |
| **Bill details.** The daily table (reading, consumption, cost) must add up to the bill total. Show the charge breakdown, including any late fee. | Core |
| **Dashboards use real numbers.** This month's bill, outstanding balance and last payment (End-user), and totals on the Zone and Enterprise dashboards, come from the bills and payments, not from fixed values. | Core |

### 3.2 Payments

| Requirement | Level |
| --- | --- |
| **Pay now.** From a bill, open a payment screen showing the amount (bill plus any late fee) and the payment methods (UPI, card, net banking). | Core |
| **Gateway.** Pay through a gateway in test mode (for example Razorpay or Stripe test keys) or through a mock payment service that you build (small delay, randomly succeeds or fails, returns a transaction ID). Never use real card details. | Core |
| **Result.** On success the bill becomes Paid, a payment record is saved (ID, bill, amount, method, status, time), the customer is notified, and an audit entry is written. On failure show a clear message and let the user retry; nothing is marked as paid. | Core |
| **Receipt and history.** Download a receipt as PDF. Show a payment history table to the customer. | Core |
| **No double payment.** A paid bill cannot be paid again, and pressing Pay twice quickly must not create two payments. | Core |

### 3.3 Live data

| Requirement | Level |
| --- | --- |
| **Reading simulator.** Write a script (for example in Node) that adds a new reading for meters every 10 to 30 seconds, with realistic daily patterns, small random variation, and occasional spikes and gaps so that alerts can trigger. Keep it in the repository and document how to run it. | Core |
| **Updating screens.** The 'last synced' time, the dashboards and the charts update by themselves (polling, for example every 10 seconds) without a page refresh. Stop polling when the user leaves the page. | Core |
| **Do not freeze the browser.** Fetch only what you need (latest readings, a time window), and limit chart points. | Core |
| Real-time push (WebSocket or SignalR) instead of polling. | Extra |

### 3.4 Alert engine

| Requirement | Level |
| --- | --- |
| **Automatic alerts.** When a new reading arrives, check the zone's thresholds (from the Zone Settings page): high consumption, low consumption, abnormal reading frequency and inactive meter (no reading for the set number of days). If a rule is broken, create an alert. | Core |
| **Where it runs.** Run the checks in your script or backend, not inside every user's browser, otherwise the same alert is created many times. Do not create the same open alert twice for the same meter and rule. | Core |
| **Alert lifecycle.** Open, Acknowledged, Resolved. The zone admin can acknowledge and resolve with a note. Changing a status is written to the audit log. | Core |
| **Roll-up.** Critical alerts appear on the Zone alerts page, are counted on the Zone and Enterprise dashboards, and on the Enterprise map (hover details). Resolved alerts stop being counted. | Core |
| **Notifications.** The customer is notified about their own meter's alerts, new bills, due dates and payments. The zone admin is notified of critical alerts. Respect the saved preferences: an email or SMS is only 'sent' if that channel is enabled. SMS can be simulated by writing to a log or a messages collection. | Core |

### 3.5 Audit trail and Enterprise policies

- **Audit trail.** Write an audit entry for every important action: login and logout, create, edit, activate, deactivate, import and export, bill generation, payment, alert status change. Each entry has who, what, which resource, when, and result. The Enterprise audit page shows real entries. Core

- **Retention.** Apply the Enterprise data-retention and audit-log retention settings: older records are hidden or removed by a script. Core

- **Auto logout.** The session timeout from the Enterprise settings really logs users out, with the Session expired page. Core (if you skipped it in Phase 2)

- **Localisation.** The currency, time zone and date formats follow the Enterprise settings (for example with Intl.NumberFormat and Intl.DateTimeFormat). Core

- **Permissions matrix.** An Enterprise page that lets roles be given or denied specific permissions, with the app respecting it. Extra

### 3.6 Quality

| Requirement | Level |
| --- | --- |
| **Tests.** Write automated tests (for example Vitest and React Testing Library). At least these: the bill calculation (including 0, 100, 101, 200 and 201 units), the chart grouping functions from Phase 2, the role guard, the DataTable, and one form with validation. A reasonable target is 10 or more meaningful tests, and they must pass with one command. | Core |
| **Error handling.** An error boundary, clear messages for failed requests, and loading and empty states on every page. | Core |
| **Accessibility basics.** Labels on form fields, usable with a keyboard, readable contrast, meaningful button text. | Core |
| **Performance.** Lazy-loaded routes, no unnecessary re-renders of heavy components (memoise where it helps), paginated data, limited chart points. | Core |
| **Responsive.** Usable on a tablet and a phone width: sidebar collapses, tables scroll or stack. | Core |
| **Code quality.** No dead code or console logs, ESLint clean, consistent naming, reusable components, no repeated billing or grouping logic. | Core |

### 3.7 Delivery

| Requirement | Level |
| --- | --- |
| **README.** What the project is, how to install and run everything (app, JSON Server, simulator, scripts), environment variables (with a .env.example), the folder structure, the tariff, test accounts for each role, known issues, and a few screenshots. | Core |
| Deployed front end (for example Vercel or Netlify), with the link in the README. | Core |
| **Deployed API and simulator on a free host, so the deployed app has data.** If not practical, the demo may run locally; say so in the README. | Extra |
| **.NET API and PostgreSQL.** Replace JSON Server with your own backend, keeping the same endpoints and data shapes so that mainly the base URL changes. | Extra |

## 4. The official tariff

Every team uses the same tariff, so that the same units always give the same bill. Keep these values in one place (for example a tariff collection or a config file), never scattered in the code.

| Item | Value |
| --- | --- |
| Slab 1 | First 100 units: Rs 3.50 per unit |
| Slab 2 | Next 100 units (101 to 200): Rs 4.80 per unit |
| Slab 3 | Above 200 units: Rs 6.00 per unit |
| Fixed charge | Rs 50 per month |
| Electricity tax | 5% of (energy charge + fixed charge) |
| Due date | The 12th of the month after the bill date |
| Late fee | Flat Rs 25 if unpaid after the due date |
| Rounding | Amounts to 2 decimals; the total is rounded once at the end |

| Worked example: 256 units | Calculation |
| --- | --- |
| Energy charge | 100 x 3.50 = 350.00; 100 x 4.80 = 480.00; 56 x 6.00 = 336.00; total 1,166.00 |
| Plus fixed charge | 1,166.00 + 50.00 = 1,216.00 |
| Plus tax (5%) | 1,216.00 x 0.05 = 60.80 |
| Bill total | Rs 1,276.80 (Rs 1,301.80 if paid after the due date) |

Use this example as your first unit test.

## 5. Changes to your data and scripts

- **tariff: the values above.** bills: add line items (energy, fixed, tax, late fee), generated-at, due date and status.

- **payments: ID, bill, amount, method, status, transaction ID, time.** receipts can be generated from a payment, so you do not need to store them.

- **readings: now grows while the simulator runs.** Add an index or date window to your queries so the app stays fast.

- alerts: meter, zone, rule, severity, status (open, acknowledged, resolved), who changed it and when, plus a note.

- notifications and messages: who it is for, channel, content, read state, and whether it was 'sent'.

- Scripts in the repository, each with a short description in the README: seed, simulator and alert checks (these can be one program), bill generation, and retention clean-up.

## 6. Layout references

These sketches show roughly where things sit. They are for understanding only: your design is your own. The amounts in them are examples; your amounts come from the tariff.

![Payment screen: amount, method and a clear Pay button. Show a spinner while the payment is processed.](PHASE_3_REQUIREMENTS_assets/page-6-layout-1.png)

Payment screen: amount, method and a clear Pay button. Show a spinner while the payment is processed.

![Payment result: success with receipt, and a failure state with retry.](PHASE_3_REQUIREMENTS_assets/page-6-layout-2.png)

Payment result: success with receipt, and a failure state with retry.

![Zone alerts: severity and status, and a way to acknowledge or resolve (your lifecycle actions go in a row menu or detail panel).](PHASE_3_REQUIREMENTS_assets/page-7-layout-1.png)

Zone alerts: severity and status, and a way to acknowledge or resolve (your lifecycle actions go in a row menu or detail panel).

![Customer notifications: unread items stand out; the content comes from real events.](PHASE_3_REQUIREMENTS_assets/page-7-layout-2.png)

Customer notifications: unread items stand out; the content comes from real events.

## 7. Suggested plan

| When | Focus |
| --- | --- |
| Fri 4 Dec (after the Phase 2 demo) and Sat 5 Dec | Data model, tariff and the bill calculation function with its tests. Reading simulator running. Live updates on the dashboards. |
| Sun 6 and Mon 7 Dec | Alert engine, lifecycle and notifications. Bill generation. Dashboards on real numbers. |
| Tue 8 Dec | Payments: screen, gateway or mock, result, receipt, history. Audit trail and retention. |
| Wed 9 Dec | Tests, error and empty states, responsive pass, performance, deployment, README. |
| Thu 10 Dec | Join everything on main, final bug fixing, prepare the demo story. Final push by 11:59 PM. Work after this is not evaluated. |
| Fri 11 Dec | Final presentation. |

Split the work again, and take an area you have not led before. For example: one on billing, payments and receipts; one on the simulator, live data and the alert engine; one on audit, policies, tests and delivery. Merge small and often, and keep the tests passing.

## 8. Final presentation and evaluation

Tell the story of one customer's month on your live (or deployed) application, then answer questions. Rehearse it: the same story every time, with test accounts ready for each role.

| What is checked | Looks like |
| --- | --- |
| The story | A reading arrives, a threshold is crossed, an alert appears for the zone admin and on the Enterprise dashboard and map, bills are generated, the customer pays, the receipt downloads, and the audit log shows it all. |
| Billing correctness | The same units give the tariff's amount. The daily table adds up to the bill total. Overdue bills carry the late fee. |
| Payments | Success and failure both work. A bill cannot be paid twice. |
| Live data and alerts | Screens update by themselves. The same alert is not created twice. Status changes are saved. |
| Policies and audit | Retention, auto logout and localisation follow the Enterprise settings. Audit entries are real. |
| Quality | Tests pass with one command. Error, loading and empty states. Works on a smaller screen. Deployed link or a clean local setup. |
| Code and Git | Clean structure, no repeated logic, branches, pull requests and commits from all three members throughout the project. |
| Individual understanding | Any member can be asked to explain any part of the code, or to make a small change live (for example change a tariff value or a threshold). You must understand everything in your repository. |

## 9. Phase schedule

| 4 Dec | 10 Dec | 11 Dec |
| --- | --- | --- |
| Phase 3 released | Phase 3 code deadline | Final presentation |

**Phase 1: Foundation and Navigation**

Completed.

Presentation: Monday 30 November 2026 (done)

**Phase 2: Behaviour and Access**

Completed.

Presentation: Friday 4 December 2026 (done)

**Phase 3: Depth and Integration (final)**

Released: Friday 4 December 2026, after the Phase 2 presentation.

Code deadline: Thursday 10 December 2026, 11:59 PM. Details are in this document.

Presentation: Friday 11 December 2026

**Good luck**

This is the last phase. Keep your repository clean, keep the tests passing, and make sure everyone in your team can explain the whole project.
