**PHASE 2**

# MDMS

## Project Brief - Phase 2

Meter Data Management System

Builds on your Phase 1 application

Phase 2: Behaviour and Access

| PHASE 2 RELEASED | CODE DEADLINE | PRESENTATION |
| --- | --- | --- |
| Mon 30 Nov 2026 | Thu 3 Dec 2026 | Fri 4 Dec 2026 |
| Start today | 11:59 PM, pushed to main | Phase 2 demo |

## What is inside

- 1. From Phase 1 to Phase 2
- 2. Goal, levels and what is not included
- 3. Requirements, area by area
- 4. Changes to your data
- 5. Security basics and secrets
- 6. Layout references
- 7. Suggested plan
- 8. Presentation and evaluation
- 9. Phase schedule and presentation dates

## 1. From Phase 1 to Phase 2

In Phase 1 you built the structure: every page of the End-user, Zone and Enterprise areas, reading data from JSON Server. Anyone could open any page, and nothing was saved. In Phase 2, the application starts to behave like a real product. People log in, they see only what their role allows, data can be created and changed under the rules of the system, and users receive email.

|  | END-USER | ZONE | ENTERPRISE |
| --- | --- | --- | --- |
| PHASE 1 — Foundation | Pages & navigation | Pages & navigation | Pages & navigation |
| PHASE 2 — Behaviour and access | Access & behaviour | Access & behaviour | Access & behaviour |
| PHASE 3 — to be released | not yet released | not yet released | not yet released |

Every phase touches all three roles. Phases go deeper; roles are not built one after another.

|  | Phase 1 (done) | Phase 2 (now) |
| --- | --- | --- |
| Data | Read only | Create, update, activate and deactivate. Rules enforced |
| Users | Anyone, with a temporary role switcher | **Real login.** Each role sees only its own area |
| Email | None | Credentials and password-reset emails |
| Tables | Basic | Search, filter, sort and pagination through the API |
| Charts | Seeded series | Calculated from readings |
| Extras | None | Reports, CSV, map, notifications |

Work on top of your Phase 1 code. Do not start a new project. If parts of Phase 1 are incomplete, finish them first, because Phase 2 depends on them.

## 2. Goal, levels and what is not included

**Goal:** a working application where a logged-in user can do real work for their role, and nobody can reach another role's area.

| Level | Meaning |
| --- | --- |
| **Core** | Required. Your Phase 2 presentation is judged on these. |
| **Extra** | Optional challenges for teams that finish Core. Do not start them before Core is complete. |

| In Phase 2 | Not in Phase 2 (comes later) |
| --- | --- |
| Login, session and role guards | Calculating bills from a tariff |
| Credentials and reset emails | Payments |
| Saving, editing, activating and deactivating data | Automatic alerts from incoming readings |
| Business rules | Live, continuously arriving data |
| Server-side search, filter, sort, pagination | Tests and deployment |
| CSV import and export, reports, bill PDF | Anything not listed in this brief |
| Charts calculated from readings |  |
| Google Map on the Enterprise dashboard |  |
| Working notifications (basic) |  |

> **Be realistic**
>
> There are only four days between the release and the presentation. Finish Core first, make it work properly, and only then try Extra. A smaller feature that works and that you can explain is better than a bigger one that is half finished.

## 3. Requirements, area by area

### 3.1 Authentication and session

| Requirement | Level |
| --- | --- |
| **Real login.** Check the email and password against the stored users. Show clear errors for a wrong password, an unknown email, and a deactivated account. Remove the Phase 1 role switcher. | **Core** |
| **Session.** Keep the logged-in user in a React context (and in storage so a refresh does not log them out). Logout clears it. | **Core** |
| **Landing page by role.** After login, go to the user's own dashboard (End-user, Zone or Enterprise). If they tried to open a page before logging in, return them there afterwards. | **Core** |
| **Auto logout.** Log the user out after the number of minutes set in the Enterprise settings. Show a 'Session expired' page. | **Extra** |

### 3.2 Role guards

- Build a ProtectedRoute (must be logged in) and a role check (must have the right role). Core

- Not logged in: go to Login. Logged in but wrong role (for example a Zone admin opening an Enterprise address): show Access denied. Core

- A Zone admin must only ever receive data of their own zone. Filter by the zone from the session when you call the API, not only by hiding things in the screen. Core

### 3.3 Emails

| Requirement | Level |
| --- | --- |
| **Credentials email.** When a zone is created with an admin, or a zone admin adds a customer, an email goes to that person with their login email and a password. | **Core** |
| **Forgot password.** The user enters their email. If it exists, an email is sent with a link to /reset-password/:token. The link opens the Reset password page of your application. | **Core** |
| **Reset.** The token must be valid, not expired (for example 30 minutes) and usable only once. After saving the new password, go to Login. A used or expired link shows a clear message. | **Core** |
| Do not reveal whether an email exists. The 'Check your email' screen is shown either way. | **Core** |

**How to send the emails.** A browser must never contain mail passwords. Choose one approach and write it in your README:

- A: a small Node server using Nodemailer with a test mail service (for example Ethereal) or a test SMTP account.

- B: your .NET API, if it is ready, sending through SMTP.

- C (fallback): a mail preview page in your app (for example /dev/mailbox) that lists every 'sent' email, stored in a mails collection in JSON Server. Clicking the link in a mail opens the real page of your app.

### 3.4 Saving data (create, update, activate, deactivate)

| Area | What must work | Level |
| --- | --- | --- |
| Zone admin: meters | Add meter, edit meter, activate or deactivate (one by one). | **Core** |
| Zone admin: customers | Add customer (this triggers the credentials email), edit, activate or deactivate. | **Core** |
| Enterprise: zones | Add zone and assign its admin (this creates the admin account and sends the credentials email), edit zone, activate or deactivate. | **Core** |
| Enterprise: meters and users | Edit and activate or deactivate. The Enterprise does not add customers. | **Core** |
| Settings | Save zone alert thresholds and Enterprise policies and localisation. | **Core** |
| Profile (all roles) | Save profile details, change password (verify the current password), save notification toggles. | **Core** |

Every form needs: validation messages, a disabled submit button while saving, a success or error toast, and updated tables afterwards without a manual refresh.

### 3.5 Rules your application must enforce

- A meter has exactly one owner and one zone. A customer may own several meters.

- A zone admin can create and change data only inside their own zone.

- Email addresses are unique. A deactivated user cannot log in, and a deactivated meter is not counted as active.

- Deactivating anything asks for confirmation. For a zone, show how many meters it affects.

- The Enterprise has no 'Add customer' option at all.

> **Note**
>
> JSON Server does not validate or authorise anything. Your rules in the front end exist for learning. A real backend would enforce them again on the server.

### 3.6 Tables: search, filter, sort, pagination

Core. Every table in all three areas (bills, meters, customers, zones, users, alerts, audit logs) must search, filter, sort and paginate through the API, using the query options of your JSON Server version. Do not load every record and filter in the browser. Keep the current page and filters in the address (query string) so a refresh keeps them.

### 3.7 Import, export and bulk actions

| Requirement | Level |
| --- | --- |
| **Import CSV (Zone):** choose a file, show a preview table, validate every row and list the errors per row, then import only after confirmation. Use it to add customers or meters. | **Core** |
| **Export CSV (Zone):** export the meter table with the current search and filters applied. | **Core** |
| **Bulk deactivate (Zone):** select rows with the checkboxes and deactivate them after a confirm dialog. One-by-one deactivation stays. | **Core** |
| **Audit logs export (Enterprise):** export the filtered logs as CSV and as PDF. | **Core** |

### 3.8 Reports and documents

- Generate report (Zone): create a CSV or PDF report from the chosen date range and meters. Core

- Download PDF and Print on the bill details page. Core

### 3.9 Charts calculated from readings

Core. In Phase 1 the chart data could be fixed series. Now it must be calculated from readings: Day (24 hourly values, midnight to midnight), Week (7 days), Month (week 1 to week 5) and Year (12 months). This applies to the End-user dashboard and Meter Data, the Zone dashboard and reports, and the Enterprise dashboard and reports. Write the grouping and summing as small, separate, pure functions (for example in a utils folder) so they are easy to test later.

### 3.10 Google Map on the Enterprise dashboard (Core)

- Show a map of the region (for example coastal Karnataka) with a red marker for every zone (Mangalore, Udupi, Surathkal, Mulki and the others in your data).

- Hover or click a marker to show that zone's number of users, this month's consumption and number of critical alerts.

- Zones need latitude and longitude in your data. Marker content comes from the API, not from fixed text.

- Use Google Maps. Your trainer will tell you how to get an API key. Keep the key in an environment variable (.env) and never commit it to GitHub. Add .env to .gitignore and commit a .env.example without the real key.

### 3.11 Notifications (basic)

| Requirement | Level |
| --- | --- |
| The bell in the header shows the real unread count. Its dropdown lists the latest notifications, with 'mark as read' and 'mark all as read'. Read state is saved. | **Core** |
| The Alerts pages filter by severity and status (Zone and Enterprise) or by read and unread (End-user). | **Core** |
| Saved notification preferences (email and SMS toggles) are loaded back correctly the next time. | **Core** |

Creating alerts automatically from incoming readings comes in the next phase. For now, notifications and alerts come from the seeded data and from actions such as 'bill generated'.

### 3.12 Users and roles

- Enterprise: activate or deactivate users from the User and Role Management page. Core

- The donut chart of active and deactivated users uses real data for the selected year (from each user's created and deactivated dates). Core

### 3.13 Extra challenges (only after Core is complete)

| **Extra** | Details |
| --- | --- |
| Auto logout and session expired | Driven by the Enterprise setting (see 3.1). |
| Internationalisation | Make the language switch in the header work: English plus one more language for navigation and common labels (for example with i18next). |
| Remember preferences | Theme and language remembered for each user. |
| Enterprise heat-map | A chart showing which zones consume the most this month or this year. |

## 4. Changes to your data

Update your seed script (keep it in the repository). Typical additions:

- users: password (see Section 5), createdAt, deactivatedAt (empty while active).

- zones: latitude and longitude.

- readings: hourly readings for several months for some customers, so the charts have something real to calculate. Aggregate them in your functions.

- passwordResetTokens: token, user, expiry, used. mails (only if you use the mail preview): to, subject, body, link, time.

- notifications and alerts: read state and who they belong to.

- auditLogs: in this phase, add an entry whenever a user is created, edited, activated or deactivated.

## 5. Security basics and secrets

- Never store plain-text passwords in a real project. Hash the passwords in your seed script (for example with bcryptjs) and compare hashes. For this training, a weaker setup is acceptable only if you explain the risk in the presentation.

- Never commit secrets: map keys, SMTP passwords or API tokens. Use .env files, add them to .gitignore, and commit a .env.example.

- Do not trust the screen alone: always filter data by the logged-in user's role and zone when you call the API.

## 6. Layout references

These sketches show roughly where things sit. They are for understanding only: your colours, spacing and components are your own design. Build what Section 3 asks for.

![Check your email: shown after 'Send reset link'. The email's link opens the reset page.](phase2-layout-references/page-7-1.png)

*Check your email: shown after 'Send reset link'. The email's link opens the reset page.*

![Access denied: shown when a role opens another role's address.](phase2-layout-references/page-7-2.png)

*Access denied: shown when a role opens another role's address.*

![Zone meters: import CSV dialog (upload, template link, confirm).](phase2-layout-references/page-8-1.png)

*Zone meters: import CSV dialog (upload, template link, confirm).*

![Zone user management: invite or add a customer. The zone is fixed for a zone admin.](phase2-layout-references/page-8-2.png)

*Zone user management: invite or add a customer. The zone is fixed for a zone admin.*

![Enterprise: add or edit a zone and assign its admin.](phase2-layout-references/page-9-1.png)

*Enterprise: add or edit a zone and assign its admin.*

![Enterprise audit logs: filters and export buttons.](phase2-layout-references/page-9-2.png)

*Enterprise audit logs: filters and export buttons.*

## 7. Suggested plan

| When | Focus |
| --- | --- |
| Mon 30 Nov (after the presentation) and Tue 1 Dec | Extend the data and the seed script. Login, session, role guards, Access denied. Remove the role switcher. |
| Wed 2 Dec | Saving data (CRUD) with validation and rules. Server-side tables. The email flow (credentials, forgot and reset). |
| Thu 3 Dec | CSV import and export, bulk deactivate, reports, calculated charts, map, notifications. Join everything on main, fix bugs, README. Final push by 11:59 PM. |
| Fri 4 Dec | Phase 2 presentation. |

Split the work across the three members, and take an area you did not lead in Phase 1. For example: one on login, guards and email; one on saving data, rules and tables; one on charts, map and notifications. Merge small and often, so that the last day is not a big merge.

## 8. Presentation and evaluation

Show a live, working application and be ready to explain how it works.

| What is checked | Looks like |
| --- | --- |
| Login and roles | Log in as each role. Show that another role's address gives Access denied, and that a deactivated user cannot log in. |
| Email flow | Add a customer and show the credentials email. Run forgot password and reset end to end. |
| Saving under the rules | Add, edit and deactivate. Show that a rule violation is prevented (for example a second owner for a meter, or a duplicate email). |
| Tables | Search, filter, sort and pagination work through the API. |
| Import, export and reports | Import with a preview and errors, export CSV, bulk deactivate, generate a report, download the bill PDF. |
| Charts and map | Charts calculated from readings. Map with working hover details. |
| Notifications | Unread count, mark as read, saved preferences. |
| Code and Git | Clean structure, reusable components, typed services, branches, pull requests and commits from all members. |
| Individual understanding | Any member can be asked to explain any part of the code, or to make a small change live. You must understand everything in your repository. |

## 9. Phase schedule

| Date |  |
| --- | --- |
| 30 Nov | Phase 2 released |
| 3 Dec | Phase 2 code deadline |
| 4 Dec | Presentation 2 |
| 11 Dec | Presentation 3 |

### Phase 1: Foundation and Navigation

Completed. Presented on Monday 30 November 2026.

Presentation: Monday 30 November 2026 (done)

### Phase 2: Behaviour and Access

Released: Monday 30 November 2026.

Code deadline: Thursday 3 December 2026, 11:59 PM. Details are in this document.

Presentation: Friday 4 December 2026

### Phase 3

This phase will be shared after the Phase 2 presentation.

Presentation: Friday 11 December 2026

> **Remember**
>
> Phase 3 builds on top of the application you finish now. Keep your repository clean, your README current, and your data script working.
