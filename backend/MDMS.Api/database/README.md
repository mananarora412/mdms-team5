# MDMS SQL Server database setup

These scripts define and seed the SQL Server database used by `MDMS.Api`.
Run them in SQL Server Management Studio (SSMS) or another tool that supports
the `GO` batch separator.

## First-time setup

1. Connect to the same SQL Server instance that the API will use.
2. Create a database named `MDMS_DB` (for example, in SSMS: **Databases > New Database**).
3. Open `MDMS_DB.sql` and execute the full script while connected to that instance.
4. Open `seed_data.sql` and execute it after the schema script succeeds.
5. Review the row-count and per-zone checks returned at the end of the seed script.

`MDMS_DB.sql` starts with `USE MDMS_DB`, so the database must exist before you
run it. The seed script also checks that the active database is `MDMS_DB`.

## Sample data

The seed script creates four zones, one enterprise admin, one zone admin and 12 customers per zone,
meters, 12 monthly bills per customer, daily bill rows, hourly meter readings,
alerts, notifications, audit logs, and settings. It uses a transaction and
skips seeding when it finds an existing `mdms.demo.*@example.com` user.

## API connection

The API reads a connection string named `DefaultConnection`. Configure it for
your local SQL Server with .NET user secrets or an environment variable; do not
commit a machine-specific connection string or password to source control.
