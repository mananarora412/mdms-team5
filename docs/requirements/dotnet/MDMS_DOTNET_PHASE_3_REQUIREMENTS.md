# MDMS | PHASE 3 PROJECT BRIEF

# DEPTH & INTEGRATION
Meter Data Management System ASP.NET Core MVC + Web API | PostgreSQL | EF Core | RabbitMQ | Docker

| PHASE 1 | PHASE 2 | PHASE 3 |
| --- | --- | --- |
| Foundation & navigation | Behaviour & access | Depth & integration |

### PROJECT PURPOSE

Extend the existing MDMS application with connected business workflows and asynchronous meter operations. Phase 3 builds on the Frontend/Backend separation, PostgreSQL data model and secured access established in Phases 1 and 2. The focus is a working bulk-command flow using RabbitMQ and a .NET Worker Service, with the complete application running through Docker Compose.

**Implementation window:** 3 days — Monday, 7 December to Wednesday, 9 December 2026  
**Presentation:** Thursday, 10 December 2026 — morning  
**Code freeze:** Wednesday, 9 December 2026 — end of day  
**Delivery approach:** Complete Required scope first; optional items are not expected.  

### WHAT THIS BRIEF CONTAINS

- Phase 3 goals, scope levels and exclusions
- Simplified billing, dummy payment and high-consumption alerts
- Bulk Meter Command Management capstone
- RabbitMQ messaging and .NET Worker Service
- Dockerfiles, Docker Compose, architecture, data and API contracts
- Security, testing, three-day schedule and presentation evaluation

Implementation baseline: Frontend/MDMS.Web (ASP.NET Core MVC + Razor) and Backend/ (ASP.NET Core Web API, Clean Architecture projects and PostgreSQL). The frontend communicates with the backend over HTTP; only backend services access PostgreSQL and RabbitMQ.

## 01 | PHASE 3 OVERVIEW

Goal, scope levels and system boundaries Phase 3 makes the existing application perform essential billing and operational workflows. It also introduces an asynchronous bulk-command path so administrators can submit work for many meters and observe processing results. The three-day scope is deliberately limited to a small, demonstrable MVP.

| Level | Meaning |
| --- | --- |
| Required | The minimum Phase 3 scope. Build and demonstrate these end-to-end before considering any enhancement. |
| Out of scope | Features explicitly removed from this phase to keep delivery achievable within three days. |

### Phase 3 scope

Area                  Required                                                                Removed from this phase

| Billing | Use existing readings; fixed per-unit tariff; calculate and save a bill; bill history; prevent duplicate bill for same meter and period. | Tariff slabs, effective dates, complex taxes, PDF bill generation. |
| --- | --- | --- |
| Payments | Mock payment service; simulated success/failure; save transaction; update bill status. | Real payment gateway, receipt PDF, advanced retry UX. |
| Alerts | One high-consumption threshold rule; save and display alerts. | Multiple alert types, email/SMS, advanced alert lifecycle. |
| Bulk commands | Bulk request, individual meter commands, two command types and status tracking. | Four command types, advanced replay and operational dashboards. |
| Messaging | RabbitMQ producer/consumer; separate Worker Service; basic bounded retry and idempotency. | Outbox, DLX, advanced Polly circuit breaker and deep observability. |
| Docker | Dockerfiles for Web/API/Worker and Compose for all five services. | Kubernetes and production deployment automation. |
| Delivery | README, basic tests and working end-to-end demo. | Extensive test suites and performance tuning. |

## 02 | BILLING MANAGEMENT

Simple fixed-tariff bill calculation Billing uses persisted meter readings. The calculation must live in the Backend as a testable application/domain service, not in Razor Views or JavaScript.

### Required functionality

- Use the existing meter readings for the selected billing period.
- Calculate consumption using closing reading minus opening reading.
- Apply one fixed per-kWh tariff value that can be configured in application settings or a simple tariff record.
- Calculate and save the bill amount in PostgreSQL.
- Show bill history, meter, billing period, consumption, amount and payment status.
- Prevent duplicate bills for the same meter and billing period.

### Illustrative calculation

Item                                                 Illustrative value

| Opening reading | 1,250 kWh |
| --- | --- |
| Closing reading | 1,400 kWh |
| Consumption | 150 kWh |
| Fixed tariff | INR 5 per kWh |
| Bill amount | 150 x INR 5 = INR 750 |

The tariff and readings above are sample values for development and demonstration. Students may use a simple fixed tariff; a configurable slab-based tariff engine is not required.

### Suggested backend operations

- Calculate a bill for a selected meter and billing period.
- Generate and persist the bill with duplicate-generation protection.
- Retrieve bill history and bill details using the signed-in user's permitted data scope.

### Acceptance criteria

- The same readings and tariff produce the same bill amount.
- A bill cannot be generated twice for the same meter and billing period.
- End Users can view only bills belonging to their own account/meters.

## 03 | DUMMY PAYMENT MANAGEMENT

Simulated payment flow — no real gateway

Required implementation boundary: Use an internal MockPaymentService or DummyPaymentGateway. Do not integrate Razorpay, Stripe, bank APIs or any provider that moves real money.

### Required functionality

- Provide a Pay Now action for an eligible unpaid bill.
- Use a simple simulated payment method label such as UPI, Card or Net Banking.
- Send the payment request to the Backend mock service and return a simulated success or failure result.
- Persist a payment transaction with reference number, amount, method label, status and timestamp.
- On simulated success, mark the bill as Paid; on failure, keep the bill Unpaid.
- Show the payment result and basic payment history.
- Prevent a second successful payment against the same bill.

### Out of scope

- No real payment provider SDK, merchant account, API keys or webhook integration.
- No actual money transfer, card data collection or storage of sensitive payment credentials.
- No receipt PDF or advanced payment retry interface.

### Suggested payment states

State                        Meaning

| Succeeded | Mock service returned success; bill is marked Paid. |
| --- | --- |
| Failed | Mock service returned failure; bill remains Unpaid. |

### Acceptance criteria

- A successful dummy payment creates a successful transaction and updates the bill.
- A failed dummy payment does not mark the bill Paid.
- The user can view the transaction result after the attempt.
- Only the owner of the bill can initiate or view its payment.

## 04 | HIGH-CONSUMPTION ALERTS

One simple operational rule Alerts must be connected to actual meter consumption data. Reuse the existing Phase 2 notification and access structures only where already available; do not build a separate notification platform for this phase.

### Required alerts

- Use one configured consumption threshold.
- When a meter's consumption for the selected period exceeds the threshold, create and save a high-consumption alert.
- Associate the alert with the affected meter and customer/zone where applicable.
- Display a basic alert list with meter, consumption, threshold, date and status.
- Respect existing role and zone permissions when displaying alerts.

### Example rule

Meter                        Consumption                    Threshold                   Result

| MTR-1001 | 260 kWh | 200 kWh | Create high-consumption alert |
| --- | --- | --- | --- |
| MTR-1002 | 145 kWh | 200 kWh | No alert |

### Not required in Phase 3

- Low-consumption, abnormal-frequency and offline meter alerts.
- Advanced alert lifecycle such as Open, Acknowledged and Resolved.
- Email/SMS notifications or delivery tracking.
- Advanced audit retention and enterprise-wide policy settings.

### Acceptance criteria

- A consumption value above the configured threshold creates a persisted alert.
- A value below or equal to the threshold does not create a high-consumption alert.
- Users can view only alerts within their permitted account/zone scope.

Keep this module small. One working threshold rule and a saved alert list are sufficient.

## 05 | ADVANCED CAPSTONE

Bulk Meter Command Management Authorised administrators submit one request targeting multiple meters. The Backend persists the request and individual commands, publishes work to RabbitMQ, and a background Worker processes each command using a simulator. The system records outcomes for review.

### Command types

Command                                    Purpose

| Ping Meter | Check whether a meter or its simulated gateway is reachable. |
| --- | --- |
| Request Latest Reading | Retrieve the latest stored reading for the selected meter. |

### Required end-to-end workflow

1. Admin selects multiple meters and chooses one of the two command types.
2. Backend validates the request and persists a BulkCommandRequest plus one MeterCommand per selected meter.
3. Backend publishes a message for each meter command to RabbitMQ.
4. MDMS.Worker consumes each message and executes the simulated command handler.

5. Worker persists the result and updates the command status in PostgreSQL.

6. Frontend displays the request summary and individual command results using a refreshable status page.

### Command lifecycle

Status                       Meaning

| Pending | Saved and waiting to be published or processed. |
| --- | --- |
| Queued | Published to RabbitMQ and awaiting a Worker. |
| Processing | Worker has started execution. |
| Succeeded | Command completed successfully. |
| Failed | Command could not be completed after the allowed attempt(s). |

No physical meters or IoT hardware are required. Use a simulated command handler and existing seeded meter data.

## 06 | MESSAGING & BACKGROUND PROCESSING

RabbitMQ and .NET Worker Service RabbitMQ is used for asynchronous bulk-command processing. PostgreSQL remains the source of truth for command requests, statuses and results; the queue transports work and is not the system of record.

### Required RabbitMQ behaviour

- Configure an exchange, queue and routing key for meter commands.
- Publish a message for each persisted meter command.
- Consume messages in the Worker Service.
- Acknowledge a message only after the result/status has been safely saved.
- Handle basic processing errors without crashing the Worker.
- Use a small, bounded retry count for transient processing failures.

### Required Worker Service behaviour

- Create a separate .NET Worker project under Backend/MDMS.Worker.
- Connect to RabbitMQ and PostgreSQL using configuration/environment variables.
- Consume commands, call the simulated handler and update command status/result in PostgreSQL.
- Use dependency injection, logging, cancellation tokens and graceful shutdown.
- Make command processing safe against duplicate message delivery (idempotent handling).

### Not required in this phase

- Transactional Outbox pattern.
- Dead Letter Exchange/queue and administrative replay flow.
- Advanced Polly circuit breaker, complex backoff and jitter configuration.
- Advanced observability dashboards or distributed tracing setup.

### Acceptance criteria

- API successfully publishes bulk command messages to RabbitMQ.
- Worker receives and processes queued messages.
- Command results and final statuses are persisted in PostgreSQL.
- A processing failure is handled without terminating the Worker.
- Duplicate message delivery does not create duplicate command results.

## 07 | CONTAINERIZATION & DOCKER

Docker and Docker Compose are mandatory Students must containerize the application and its dependencies. The full Phase 3 system must be startable through Docker Compose, with services communicating over a shared Docker network.

### Required containers

Container                        Responsibility

| MDMS.Web | ASP.NET Core MVC + Razor frontend. |
| --- | --- |
| MDMS.API | Backend Web API and business workflows. |
| MDMS.Worker | Consumes RabbitMQ messages and processes meter commands. |
| PostgreSQL | Persists application and command data. |
| RabbitMQ | Queues asynchronous meter command messages. |

### Docker deliverables

- Dockerfile for MDMS.Web.
- Dockerfile for MDMS.API.
- Dockerfile for MDMS.Worker.
- docker-compose.yml defining all five services.
- A shared Docker network so services can communicate using service names.
- Environment variables for connection strings and RabbitMQ configuration.
- A named volume for PostgreSQL data persistence.
- README instructions to build, start and stop the application.

### Expected run command

```bash
docker compose up --build
```

### Expected verification

- All five containers start successfully.
- Web can call the API using the configured service/network address.
- API and Worker can connect to PostgreSQL and RabbitMQ.
- A bulk command submitted from the application is consumed by the Worker and its result is visible in the UI.

Docker is not optional. A local-only run without Docker Compose does not satisfy the Phase 3 containerization requirement.

## 08 | ARCHITECTURE, DATA & API

### Application boundaries

Component                            Responsibility

| Frontend/MDMS.Web | ASP.NET Core MVC + Razor pages; calls Backend APIs through HTTP; renders forms and status views. |
| --- | --- |
| Backend/MDMS.API | JWT-protected endpoints, role/zone authorisation, validation and use-case orchestration. |
| MDMS.Domain | Business entities, enums, domain rules and abstractions. |
| MDMS.Application | Billing/payment/alert/command use cases, DTOs, validation and interfaces. |
| MDMS.Infrastructure | EF Core/PostgreSQL persistence and RabbitMQ publisher implementation. |
| MDMS.Worker | Background RabbitMQ consumer and simulated meter command execution. |
| PostgreSQL / RabbitMQ | PostgreSQL stores application truth; RabbitMQ transports asynchronous command messages. |

### Suggested data entities

Area                                 Entities / records

| Billing | Bills (and a simple tariff value/configuration if needed). |
| --- | --- |
| Payments | PaymentTransactions with mock reference, method label, status and timestamp. |
| Operations | Alerts; reuse existing Phase 2 notification structures only if already available. |
| Meter data | Existing Meters and MeterReadings. |
| Command capstone | BulkCommandRequests and MeterCommands; command result/status fields. |

### Suggested API endpoints

Method + endpoint                                                                 Purpose

| POST /api/billing/generate | Generate a bill for a meter and billing period. |
| --- | --- |
| GET /api/bills | List bills available to the signed-in user. |
| POST /api/bills/{id}/payments/mock | Attempt a simulated payment. |
| GET /api/alerts | List permitted high-consumption alerts. |
| POST /api/meter-commands/bulk | Create and queue a bulk command request. |
| GET /api/meter-commands/{requestId} | Get request summary and aggregate status. |
| GET /api/meter-commands/{requestId}/commands | List individual meter command results. |

## 09 | SECURITY, TESTING & DELIVERY

### Security and access rules

- Reuse Phase 2 JWT authentication and role/zone authorisation; do not rebuild authentication.
- Protect all Phase 3 API endpoints using the existing security approach.
- Derive the user's role and Zone Admin scope from the authenticated identity, not client-supplied zone IDs.
- End Users may access only their own bills, payment transactions and alerts.
- Zone Admins may operate only on meters in their assigned zone.
- The MVC frontend must not connect directly to PostgreSQL or RabbitMQ.

### Required basic tests

- Fixed-rate bill calculation and duplicate bill-generation prevention.
- Mock payment success/failure and correct bill status update.
- High-consumption threshold alert creation.
- Bulk command validation and command record creation.
- RabbitMQ message consumption and Worker status/result persistence.
- Docker Compose service startup and application connectivity.

## 10 | SUGGESTED PLAN & COMPLETION STANDARD

Schedule to the presentation date

**Implementation window:** Monday, 7 December to Wednesday, 9 December 2026  
**Presentation:** Thursday, 10 December 2026 — morning  
**Code freeze:** Wednesday, 9 December 2026 — end of day  

| Date | Focus | Expected outcome |
| --- | --- | --- |
| Mon 7 Dec Day 1 | Business MVP and command API | Fixed-rate bill generation, dummy payment, threshold alert; bulk command request and database records; RabbitMQ exchange/queue and API publisher. |
| Tue 8 Dec Day 2 | RabbitMQ consumer and Worker | Separate Worker consumes messages, runs simulated Ping/Latest Reading handlers and persists command results/status; basic failure handling. |
| Wed 9 Dec Day 3 | Docker, integration and rehearsal | Dockerfiles and Docker Compose for five services; end-to-end testing; README, sample data, bug fixes and presentation rehearsal. |
| Thu 10 Dec | Phase 3 presentation | Demonstrate required workflows, RabbitMQ-to-Worker processing, PostgreSQL updates and Docker Compose. |

### Recommended priority order

1. Get the bulk command flow working end-to-end: API     → PostgreSQL → RabbitMQ → Worker → PostgreSQL → UI.
2. Complete Dockerfiles and Docker Compose early enough to test service-to-service networking.

3. Complete the simplified billing, dummy payment and alert workflows.

4. Run the complete demo, fix blockers and prepare each team member to explain their contribution.

### Phase 3 completion checklist

- Required business features work with persisted PostgreSQL data.
- RabbitMQ messages are consumed by the separate Worker and command outcomes are saved.
- Docker Compose starts Web, API, Worker, PostgreSQL and RabbitMQ.
- Phase 2 JWT/role/zone permissions remain enforced.
- Basic tests pass; README and environment configuration instructions are usable.
- The team can explain the request-to-database/queue/worker/UI flow.

